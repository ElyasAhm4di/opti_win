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

                    if (t.Kind == TweakKind.Registry || t.Handler == "powershell-profile" || t.Handler == "git-long-paths" || t.Handler == "desktop-icons")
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
                        TweakStatus full = engine.GetStatus(t);
                        if (full.State == TweakState.Error) fail(t.Id + ": could not ask Windows: " + full.Reason);
                        else { passed++; log.AppendLine("ok    " + t.Id + " (installed: " + (full.State == TweakState.Off) + ")"); }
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

                // The helper that runs with administrator rights, exactly as the interface starts it
                // (minus the Windows prompt): a second process, HKCU reached through the SID.
                TweakDef viaHelper = catalog.Find("desktop.fast-menus");
                string helperBefore = Fingerprint(platform, viaHelper);
                string exe = Assembly.GetExecutingAssembly().Location;
                string tail = " " + viaHelper.Id + " --sid " + sid + " --state \"" + platform.StateDirectory + "\"";
                ProcessResult applied2 = platform.Run(exe, "--elevated apply" + tail, 60000);
                bool helperOn = engine.GetStatus(viaHelper).State == TweakState.On && engine.LoadState().ContainsKey(viaHelper.Id);
                ProcessResult undone2 = platform.Run(exe, "--elevated undo" + tail, 60000);
                if (applied2.ExitCode != 0 || undone2.ExitCode != 0 || !helperOn || helperBefore != Fingerprint(platform, viaHelper) || engine.LoadState().Count != 0)
                    fail("elevated helper: apply exit " + applied2.ExitCode + ", on=" + helperOn + ", undo exit " + undone2.ExitCode);
                else { passed++; log.AppendLine("ok    elevated helper applies and undoes in a second process"); }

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

        /// <summary>Restarts File Explorer for real and checks that the desktop comes back.</summary>
        public static int RestartExplorer(string reportPath)
        {
            var log = new StringBuilder();
            int result = 1;
            try
            {
                int before = System.Diagnostics.Process.GetProcessesByName("explorer").Length;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                new WindowsPlatform().RestartExplorer();
                int after = 0;
                for (int i = 0; i < 100 && after == 0; i++)
                {
                    System.Threading.Thread.Sleep(100);
                    after = System.Diagnostics.Process.GetProcessesByName("explorer").Length;
                }
                log.AppendLine("File Explorer processes before: " + before + ", after: " + after + ", back after " + watch.ElapsedMilliseconds + " ms");
                if (before == 0) { log.AppendLine("skip  no desktop shell is running on this machine"); result = 0; }
                else if (after > 0) { log.AppendLine("ok    File Explorer restarted and came back"); result = 0; }
                else log.AppendLine("FAIL  File Explorer did not come back");
            }
            catch (Exception error) { log.AppendLine("FAIL  " + error); }
            File.WriteAllText(reportPath, log.ToString());
            return result;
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
            if (t.Handler == "desktop-icons") return "icons visible: " + p.DesktopIconsVisible();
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
                foreach (string key in Xaml.ThemeKeys)
                    if (!app.Resources.Contains(key)) throw new InvalidOperationException("The theme does not define the colour " + key + ".");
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

    /// <summary>
    /// Proves what the visible settings really do on screen. On a real desktop it photographs the
    /// screen, turns settings on for real, restarts File Explorer, photographs again, then undoes
    /// everything. Used by the build pipeline (OptiWin.exe --selftest-visual folder).
    /// </summary>
    internal static class VisualTest
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        public static int Run(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int failures = 0;
            try
            {
                var platform = new WindowsPlatform { StateDirectory = Path.Combine(Path.GetTempPath(), "OptiWinVisual-" + Guid.NewGuid().ToString("N")) };
                Catalog catalog = Catalog.LoadEmbedded(Assembly.GetExecutingAssembly());
                var engine = new Engine(platform, catalog);
                log.AppendLine("Windows build " + platform.Build + ", screen " + GetSystemMetrics(0) + "x" + GetSystemMetrics(1));

                var shots = new Dictionary<string, System.Drawing.Bitmap>();
                // Windows in front of the desktop would hide what is being compared, so they are put away first.
                Action<string> shot = name => { ShowDesktop(); shots[name] = Capture(Path.Combine(dir, name + ".png")); };
                Action<string[], bool> change = (ids, on) =>
                {
                    List<ChangeResult> results = on ? engine.Apply(ids.Select(id => catalog.Find(id))) : engine.Undo(ids);
                    foreach (ChangeResult r in results) { log.AppendLine((r.Ok ? "ok    " : "FAIL  ") + (on ? "on  " : "off ") + r.Id + (r.Ok ? "" : " " + r.Error)); if (!r.Ok) failures++; }
                    platform.RestartExplorer();
                    System.Threading.Thread.Sleep(7000);
                };

                // A setting that is "on" in the registry but changes nothing on screen is the worst kind of
                // bug, so each effect is checked on the pixels, and the build fails if one stops showing.
                Action<bool, string> expect = (ok, what) => { log.AppendLine((ok ? "ok    visible: " : "FAIL  not visible: ") + what); if (!ok) failures++; };

                shot("v1-before");
                int w = shots["v1-before"].Width, h = shots["v1-before"].Height;

                string[] taskbar = { "desktop.taskbar-left", "desktop.search-icon", "desktop.task-view-button", "desktop.copilot-button", "desktop.widgets" };
                change(taskbar, true);
                shot("v2-taskbar");
                expect(Differs(shots["v1-before"], shots["v2-taskbar"], 0, h - 48, 140, 48) > 400, "icons moved to the left of the taskbar");
                expect(Differs(shots["v1-before"], shots["v2-taskbar"], w / 2 - 260, h - 48, 520, 48) > 800, "the middle of the taskbar changed (search box and Task view gone)");

                change(new[] { "look.clean-desktop" }, true);
                shot("v3-clean-desktop");
                expect(Differs(shots["v2-taskbar"], shots["v3-clean-desktop"], 0, 0, 100, 120) > 400, "desktop icons are hidden");

                change(new[] { "look.dark-mode", "look.solid-surfaces" }, true);
                shot("v4-dark");
                expect(Brightness(shots["v3-clean-desktop"], w - 400, h - 12) - Brightness(shots["v4-dark"], w - 400, h - 12) > 40, "the taskbar turned dark");

                change(taskbar.Concat(new[] { "look.clean-desktop", "look.dark-mode", "look.solid-surfaces" }).ToArray(), false);
                shot("v5-restored");
                expect(Differs(shots["v1-before"], shots["v5-restored"], 0, h - 48, w - 260, 48) < 60, "the taskbar is exactly as it was after undoing");
                expect(Differs(shots["v1-before"], shots["v5-restored"], 0, 0, 100, 120) < 60, "the desktop icons are back after undoing");

                int left = engine.LoadState().Count;
                log.AppendLine(left == 0 ? "ok    everything is back as it was" : "FAIL  " + left + " settings still recorded");
                if (left != 0) failures++;
                try { Directory.Delete(platform.StateDirectory, true); } catch (Exception) { }
            }
            catch (Exception error)
            {
                failures++;
                log.AppendLine("FAIL  " + error);
            }
            File.WriteAllText(Path.Combine(dir, "visual.txt"), log.ToString());
            return failures == 0 ? 0 : 1;
        }

        private static void ShowDesktop()
        {
            try
            {
                Type type = Type.GetTypeFromProgID("Shell.Application");
                object shell = Activator.CreateInstance(type);
                type.InvokeMember("MinimizeAll", System.Reflection.BindingFlags.InvokeMethod, null, shell, null);
            }
            catch (Exception) { }
            System.Threading.Thread.Sleep(1500);
        }

        private static System.Drawing.Bitmap Capture(string path)
        {
            int width = GetSystemMetrics(0), height = GetSystemMetrics(1);
            var bitmap = new System.Drawing.Bitmap(width, height);
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
                g.CopyFromScreen(0, 0, 0, 0, bitmap.Size);
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            return bitmap;
        }

        /// <summary>How many pixels of a rectangle are noticeably different between two pictures.</summary>
        private static int Differs(System.Drawing.Bitmap a, System.Drawing.Bitmap b, int x, int y, int width, int height)
        {
            int count = 0;
            for (int j = Math.Max(0, y); j < Math.Min(a.Height, y + height); j++)
                for (int i = Math.Max(0, x); i < Math.Min(a.Width, x + width); i++)
                {
                    System.Drawing.Color p = a.GetPixel(i, j), q = b.GetPixel(i, j);
                    if (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 45) count++;
                }
            return count;
        }

        private static int Brightness(System.Drawing.Bitmap a, int x, int y)
        {
            System.Drawing.Color p = a.GetPixel(Math.Min(x, a.Width - 1), Math.Min(y, a.Height - 1));
            return (p.R + p.G + p.B) / 3;
        }
    }
}
