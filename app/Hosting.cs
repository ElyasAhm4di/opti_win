using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using OptiWin.Core;

namespace OptiWin
{
    /// <summary>
    /// Runs the settings that need administrator rights by starting OptiWin again, elevated, with
    /// just that job. Windows shows its permission prompt once for the whole batch.
    /// </summary>
    internal sealed class WindowsElevator : IElevator
    {
        private readonly IPlatform _platform;

        public WindowsElevator(IPlatform platform) { _platform = platform; }

        public string Run(string action, IList<string> ids)
        {
            string sid;
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent()) sid = identity.User.Value;
            var info = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location)
            {
                Arguments = "--elevated " + action + " " + string.Join(",", ids) + " --sid " + sid + " --state \"" + _platform.StateDirectory + "\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            try
            {
                using (Process process = Process.Start(info))
                {
                    if (process == null) return "Windows could not start the administrator step.";
                    process.WaitForExit();
                    return process.ExitCode == 0 ? null : "The administrator step did not finish.";
                }
            }
            catch (Win32Exception error)
            {
                // 1223: the person answered No to the Windows prompt.
                return error.NativeErrorCode == 1223 ? "Administrator permission was declined." : error.Message;
            }
        }

        /// <summary>The elevated side: apply or undo the given settings in the original person's registry.</summary>
        public static int RunElevated(string[] args)
        {
            try
            {
                string action = args[1];
                string[] ids = args[2].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                var platform = new WindowsPlatform();
                for (int i = 3; i + 1 < args.Length; i += 2)
                {
                    if (args[i] == "--sid") platform.TargetSid = args[i + 1];
                    if (args[i] == "--state") platform.StateDirectory = args[i + 1];
                }
                if (platform.TargetSid != null && !System.Text.RegularExpressions.Regex.IsMatch(platform.TargetSid, "^S-1-[0-9-]+$")) return 2;

                Catalog catalog = Catalog.LoadEmbedded(Assembly.GetExecutingAssembly());
                Startup.AddTo(catalog, platform);
                var engine = new Engine(platform, catalog);
                // Only what needs the rights: registry settings, and startup apps registered for everyone.
                List<ChangeResult> results = action == "apply"
                    ? engine.Apply(ids.Select(id => engine.Catalog.Find(id)).Where(t => t != null &&
                        (t.Kind == TweakKind.Registry || t.Handler == "startup-entry")))
                    : engine.Undo(ids);
                return results.All(r => r.Ok) ? 0 : 1;
            }
            catch (Exception)
            {
                return 1;
            }
        }
    }

    /// <summary>
    /// A pretend PC for the demo mode (OptiWin.exe --demo) and for screenshots: everything works,
    /// nothing real is touched.
    /// </summary>
    internal static class Demo
    {
        public static Operations Create(bool instant)
        {
            var p = new MemoryPlatform { BuildNumber = 26100 };
            p.OnPath.Add("winget.exe");
            p.OnPath.Add("wt.exe");

            Catalog catalog = Catalog.LoadEmbedded(Assembly.GetExecutingAssembly());

            // A PC where a few things are already the way OptiWin recommends.
            foreach (string id in new[] { "explorer.hidden-files", "desktop.clipboard-history", "desktop.start-no-promotions",
                                          "quiet.advertising-id", "quiet.tips", "quiet.welcome-after-updates" })
                foreach (RegistryEntry e in catalog.Find(id).Registry) p.RegSet(e.Path, e.Name, e.Kind, e.Value);

            // Apps that start with Windows, as on a typical PC (only names: no program is run).
            const string run = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
            const string runAll = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
            string[][] startupApps =
            {
                new[] { run, "Discord", @"C:\Users\demo\AppData\Local\Discord\Update.exe --processStart Discord.exe", "Discord", "Discord Inc." },
                new[] { run, "Spotify", @"C:\Users\demo\AppData\Roaming\Spotify\Spotify.exe /minimized", "Spotify", "Spotify Ltd" },
                new[] { run, "Steam", "\"C:\\Program Files (x86)\\Steam\\steam.exe\" -silent", "Steam", "Valve Corporation" },
                new[] { run, "Greenshot", "\"C:\\Program Files\\Greenshot\\Greenshot.exe\"", "Greenshot", "Greenshot" },
                new[] { run, "OneDrive", "\"C:\\Program Files\\Microsoft OneDrive\\OneDrive.exe\" /background", "Microsoft OneDrive", "Microsoft Corporation" },
                new[] { run, "MicrosoftEdgeAutoLaunch", "\"C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe\" --no-startup-window", "Microsoft Edge", "Microsoft Corporation" },
                new[] { runAll, "RtkAudUService", "\"C:\\Program Files\\Realtek\\Audio\\RtkAudUService64.exe\" -background", "Realtek HD Audio Universal Service", "Realtek Semiconductor" },
                new[] { runAll, "SecurityHealth", @"%windir%\system32\SecurityHealthSystray.exe", "Windows Security notification icon", "Microsoft Corporation" },
                new[] { runAll, "AdobeGCInvoker-1.0", "\"C:\\Program Files (x86)\\Common Files\\Adobe\\AdobeGCClient\\AGCInvokerUtility.exe\"", "Adobe GC Invoker Utility", "Adobe Inc." },
            };
            foreach (string[] app in startupApps)
            {
                p.RegSet(app[0], app[1], RegKind.String, app[2]);
                p.Identities[p.Expand(Startup.ProgramOf(app[2]))] = new AppIdentity { Description = app[3], Company = app[4] };
            }
            p.RegSet(Startup.StoreTasks + @"\MSTeams_8wekyb3d8bbwe\TeamsTfwStartupTask", "State", RegKind.DWord, 2);
            Startup.AddTo(catalog, p);

            // Two antivirus programs at once, a common cause of slowness.
            p.Antivirus = new[] { "AVG Antivirus", "McAfee LiveSafe" };

            // Wallpapers already drawn, so the demo never writes a file.
            foreach (string design in new[] { "dusk", "aurora", "pastel" })
                p.Files[System.IO.Path.Combine(p.StateDirectory, "Wallpapers", design + "-1920x1080.png")] = "";

            // Windows Terminal set up, and Git for Windows: the Linux-style terminal can be offered.
            p.Files[System.IO.Path.Combine(p.LocalAppData, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState", "settings.json")] =
                "{\n    \"defaultProfile\": \"{61c54bbd-c2c6-5271-96e7-009a87ff44bf}\",\n    \"profiles\": { \"list\": [] }\n}\n";
            p.Files[@"C:\Program Files\Git\bin\bash.exe"] = "";

            // Every preinstalled app is there, except Cortana.
            var apps = new HashSet<string>(catalog.Tweaks.Where(t => t.Kind == TweakKind.Appx && t.Id != "apps.cortana").Select(t => t.PackageName));

            var installed = new HashSet<string> { "Microsoft.WindowsTerminal" };
            p.Runner = (exe, arguments) =>
            {
                if (!instant) System.Threading.Thread.Sleep(exe == "winget.exe" && arguments.StartsWith("install", StringComparison.Ordinal) ? 1800 : 500);
                if (exe == "winget.exe")
                {
                    string package = arguments.Split(' ').SkipWhile(a => a != "--id").Skip(1).FirstOrDefault() ?? "";
                    if (arguments.StartsWith("list", StringComparison.Ordinal)) return new ProcessResult { Started = true, ExitCode = installed.Contains(package) ? 0 : 1 };
                    if (arguments.StartsWith("install", StringComparison.Ordinal)) installed.Add(package); else installed.Remove(package);
                    return new ProcessResult { Started = true };
                }
                if (exe == "powershell.exe")
                {
                    if (arguments.Contains(Engine.ListAppsCommand)) return new ProcessResult { Started = true, Output = string.Join("\n", apps) };
                    TweakDef app = catalog.Tweaks.FirstOrDefault(t => t.Kind == TweakKind.Appx && arguments.Contains("'" + t.PackageName + "'"));
                    if (app != null) apps.Remove(app.PackageName);
                }
                return new ProcessResult { Started = true };
            };

            var engine = new Engine(p, catalog);
            return new Operations(engine, new DemoElevator(engine, instant));
        }

        private sealed class DemoElevator : IElevator
        {
            private readonly Engine _engine;
            private readonly bool _instant;

            public DemoElevator(Engine engine, bool instant) { _engine = engine; _instant = instant; }

            public string Run(string action, IList<string> ids)
            {
                if (!_instant) System.Threading.Thread.Sleep(700); // the time it takes to answer the Windows prompt
                if (action == "apply") _engine.Apply(ids.Select(id => _engine.Catalog.Find(id)));
                else _engine.Undo(ids);
                return null;
            }
        }
    }
}
