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

                var engine = new Engine(platform, Catalog.LoadEmbedded(Assembly.GetExecutingAssembly()));
                List<ChangeResult> results = action == "apply"
                    ? engine.Apply(ids.Select(id => engine.Catalog.Find(id)).Where(t => t != null && t.Kind == TweakKind.Registry))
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

            // Every preinstalled app is there, except Cortana.
            foreach (TweakDef t in catalog.Tweaks.Where(t => t.Kind == TweakKind.Appx && t.Id != "apps.cortana"))
                p.RegSet(Engine.AppxRepository + "\\" + t.PackageName + "_1.0.0.0_x64__8wekyb3d8bbwe", "PackageID", RegKind.String, t.PackageName);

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
                    TweakDef app = catalog.Tweaks.FirstOrDefault(t => t.Kind == TweakKind.Appx && arguments.Contains("'" + t.PackageName + "'"));
                    if (app != null) p.RegDeleteKey(Engine.AppxRepository + "\\" + app.PackageName + "_1.0.0.0_x64__8wekyb3d8bbwe");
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
