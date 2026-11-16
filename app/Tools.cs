using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OptiWin.Core;
using OptiWin.Ui;

namespace OptiWin
{
    /// <summary>
    /// Checks the engine against the real Windows registry: every setting is turned on, verified,
    /// undone, and the registry compared with how it started. Used by the build pipeline
    /// (OptiWin.exe --selftest report.txt); it leaves the machine as it found it.
    /// </summary>
    internal static class SelfTest
    {
        public static int Run(string reportPath)
        {
            var log = new StringBuilder();
            int failures = 0, passed = 0, skipped = 0;
            Action<string> fail = message => { failures++; log.AppendLine("FAIL  " + message); };

            try
            {
                var platform = new WindowsPlatform { StateDirectory = Path.Combine(Path.GetTempPath(), "OptiWinSelfTest-" + Guid.NewGuid().ToString("N")) };
                Catalog catalog = Catalog.LoadEmbedded(Assembly.GetExecutingAssembly());
                var engine = new Engine(platform, catalog);
                log.AppendLine("Windows build " + platform.Build + ", administrator: " + platform.IsAdmin);
                log.AppendLine();

                foreach (TweakDef t in catalog.Tweaks)
                {
                    TweakStatus status = engine.GetStatus(t, true);
                    if (status.State == TweakState.Error) { fail(t.Id + ": status check failed: " + status.Reason); continue; }
                    if (status.State == TweakState.NotApplicable) { skipped++; log.AppendLine("skip  " + t.Id + " (" + status.Reason + ")"); continue; }
                    if (t.Admin && !platform.IsAdmin) { skipped++; log.AppendLine("skip  " + t.Id + " (needs administrator)"); continue; }

                    if (t.Kind == TweakKind.Registry || t.Handler == "powershell-profile" || t.Handler == "git-long-paths")
                    {
                        string before = Fingerprint(platform, t);
                        ChangeResult applied = engine.Apply(new[] { t })[0];
                        if (!applied.Ok) { fail(t.Id + ": apply failed: " + applied.Error); continue; }
                        bool on = engine.GetStatus(t).State == TweakState.On;
                        ChangeResult undone = engine.Undo(new[] { t.Id }).FirstOrDefault();
                        string after = Fingerprint(platform, t);
                        if (!on) fail(t.Id + ": applied but does not read as on");
                        else if (undone == null || !undone.Ok) fail(t.Id + ": undo failed: " + (undone == null ? "no record" : undone.Error));
                        else if (before != after) fail(t.Id + ": not restored.\n      before: " + before + "\n      after:  " + after);
                        else { passed++; log.AppendLine("ok    " + t.Id + (status.State == TweakState.On ? " (was already on)" : "")); }
                    }
                    else if (t.Kind == TweakKind.Appx)
                    {
                        // Cross-check the registry-based detection with what PowerShell reports.
                        ProcessResult ps = platform.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"if (Get-AppxPackage -Name '" + t.PackageName + "') { 'yes' } else { 'no' }\"", 120000);
                        bool reported = ps.Output.Trim().EndsWith("yes", StringComparison.Ordinal);
                        bool detected = engine.AppxInstalled(t.PackageName);
                        if (ps.ExitCode != 0) { skipped++; log.AppendLine("skip  " + t.Id + " (PowerShell could not list apps)"); }
                        else if (reported != detected) fail(t.Id + ": registry says installed=" + detected + " but PowerShell says " + reported);
                        else { passed++; log.AppendLine("ok    " + t.Id + " (installed: " + detected + ")"); }
                    }
                    else
                    {
                        skipped++;
                        log.AppendLine("skip  " + t.Id + " (" + (t.Kind == TweakKind.Winget ? "would install software" : "cannot be undone") + ")");
                    }
                }

                // The path used when elevation happens under another account: HKCU addressed through HKEY_USERS.
                string sid;
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent()) sid = identity.User.Value;
                const string probe = @"HKCU\Software\OptiWinSelfTest";
                var mapped = new WindowsPlatform { TargetSid = sid };
                mapped.RegSet(probe, "probe", RegKind.DWord, 42);
                RegValue seen = platform.RegGet(probe, "probe");
                mapped.RegDeleteKey(probe);
                if (seen == null || Convert.ToInt64(seen.Value) != 42 || platform.RegKeyExists(probe)) fail("HKCU through HKEY_USERS\\<SID> does not reach the same hive");
                else { passed++; log.AppendLine("ok    registry redirection for elevated runs"); }

                // The same path the interface uses, end to end.
                var ops = new Operations(engine, new WindowsElevator(platform));
                string[] sample = { "explorer.show-extensions", "quiet.tips", "desktop.fast-menus" };
                string sampleBefore = string.Join("#", sample.Select(id => Fingerprint(platform, catalog.Find(id))));
                Outcome turnedOn = ops.TurnOn(sample);
                Outcome turnedOff = ops.Undo(sample);
                string sampleAfter = string.Join("#", sample.Select(id => Fingerprint(platform, catalog.Find(id))));
                if (!turnedOn.Results.All(r => r.Ok) || !turnedOff.Results.All(r => r.Ok) || sampleBefore != sampleAfter || ops.ReadAll(true).Applied.Count != 0)
                    fail("operations round trip left a trace");
                else { passed++; log.AppendLine("ok    operations round trip"); }

                try { Directory.Delete(platform.StateDirectory, true); } catch (Exception) { }
            }
            catch (Exception error)
            {
                fail("unexpected error: " + error);
            }

            log.AppendLine();
            log.AppendLine(passed + " passed, " + skipped + " skipped, " + failures + " failed.");
            File.WriteAllText(reportPath, log.ToString());
            return failures == 0 ? 0 : 1;
        }

        private static string Fingerprint(IPlatform p, TweakDef t)
        {
            if (t.Handler == "powershell-profile")
            {
                string a = Path.Combine(p.Documents, "WindowsPowerShell", "profile.ps1");
                string b = Path.Combine(p.Documents, "PowerShell", "profile.ps1");
                return "A:" + (p.ReadFile(a) ?? "<none>") + "|B:" + (p.ReadFile(b) ?? "<none>");
            }
            if (t.Handler == "git-long-paths") return p.Run("git.exe", "config --global --get core.longpaths", 15000).Output.Trim();
            return string.Join(";", t.Registry.Select(e =>
            {
                RegValue v = p.RegGet(e.Path, e.Name);
                return e.Path + "|" + e.Name + "=" + (v == null ? "<none>" : v.Kind + ":" + v.Value) + "|key=" + p.RegKeyExists(e.Path);
            }));
        }
    }

    /// <summary>
    /// Renders the interface to PNG files without showing a window (OptiWin.exe --screenshots dir).
    /// The pictures come from the demo PC; with --real, the pages are also rendered from the
    /// machine's true state, which proves the real engine feeds the interface without error.
    /// </summary>
    internal static class Screenshots
    {
        private const int Width = 1120, Height = 780;
        private static string _dir;
        private static Border _host;

        public static int Run(string dir, bool real)
        {
            _dir = dir;
            Directory.CreateDirectory(dir);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Kit.InstallStyles(app.Resources);
            Kit.Motion = false;

            foreach (bool dark in new[] { false, true })
            {
                Theme.Apply(app.Resources, dark, null);
                var state = new AppState(Demo.Create(true)) { Inline = true };
                state.Load();
                Shell shell = Mount(new Shell(state));
                Catalog catalog = state.Catalog;
                string tone = dark ? "dark" : "light";

                Shot("01-home-" + tone);

                shell.Navigate(new Route { Page = "module", Key = "Explorer" });
                Settle();
                shell.Row("explorer.classic-context-menu").SetOpen(true, false);
                shell.Toggle(catalog.Find("explorer.show-extensions"), true);
                Shot("02-explorer-" + tone);

                if (dark) continue;

                shell.Navigate(new Route { Page = "module", Key = "Desktop" });
                Shot("03-desktop");

                shell.Navigate(new Route { Page = "module", Key = "Search" });
                Settle();
                shell.Row("search.no-web").SetOpen(true, false);
                Shot("04-search-section");

                shell.Navigate(new Route { Page = "module", Key = "Developer" });
                Settle();
                shell.OpenFolds();
                Shot("05-developer");

                shell.Navigate(new Route { Page = "module", Key = "Apps" });
                Shot("06-apps");
                shell.Uninstall(catalog.Find("apps.clipchamp"));
                Shot("07-confirm-uninstall");
                shell.CloseDialog();

                shell.Navigate(new Route());
                shell.Review(state.RecommendedEverywhere().Where(t => !state.ShownOn(t)).Select(t => t.Id).ToList());
                Shot("08-review");
                shell.CloseDialog();

                shell.TurnOnMany(state.RecommendedEverywhere().Where(t => !state.ShownOn(t)).Select(t => t.Id).ToList());
                Shot("09-all-on");

                shell.Navigate(new Route { Page = "history" });
                Shot("10-history");

                shell.SearchFor("ads");
                Shot("11-search");
                shell.SearchFor("zzzz");
                Shot("12-search-empty");
            }

            if (real)
            {
                Theme.Apply(app.Resources, false, null);
                var platform = new WindowsPlatform();
                var engine = new Engine(platform, Catalog.LoadEmbedded(Assembly.GetExecutingAssembly()));
                var state = new AppState(new Operations(engine, new WindowsElevator(platform))) { Inline = true };
                state.Load();
                Shell shell = Mount(new Shell(state));
                Shot("real-01-home");
                int n = 2;
                foreach (ModuleDef m in state.Catalog.Modules)
                {
                    shell.Navigate(new Route { Page = "module", Key = m.Key });
                    Settle();
                    shell.OpenFolds();
                    Shot("real-" + (n++).ToString("00") + "-" + m.Key.ToLowerInvariant());
                }
                shell.Navigate(new Route { Page = "history" });
                Shot("real-" + n.ToString("00") + "-history");
            }
            return 0;
        }

        private static Shell Mount(Shell shell)
        {
            _host = new Border { Width = Width, Height = Height, Child = shell };
            _host.SetResourceReference(Border.BackgroundProperty, "Bg");
            return shell;
        }

        /// <summary>Lets layout and queued work finish, as it would before a real frame is drawn.</summary>
        private static void Settle()
        {
            for (int i = 0; i < 3; i++)
            {
                _host.Measure(new Size(Width, Height));
                _host.Arrange(new Rect(0, 0, Width, Height));
                _host.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ContextIdle, new Action(() => { }));
            }
        }

        private static void Shot(string name)
        {
            Settle();
            var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(_host);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (FileStream file = File.Create(Path.Combine(_dir, name + ".png"))) encoder.Save(file);
        }
    }
}
