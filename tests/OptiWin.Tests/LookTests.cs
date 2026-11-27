using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OptiWin.Core;
using OptiWin.Ui;

namespace OptiWin.Tests
{
    // Styles, wallpapers, the taskbar that hides, startup apps and the Linux-style terminal.
    internal static partial class Tests
    {
        private const string DesktopKey = @"HKCU\Control Panel\Desktop";
        private const string UserRun = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
        private const string MachineRun = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string MachineRun32 = @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        private const string UserApproved = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        /// <summary>Wallpapers are drawn by the window; here a file simply appears in the pretend PC.</summary>
        private static List<string> FakeRenderer(MemoryPlatform p)
        {
            var drawn = new List<string>();
            Handlers.WallpaperRenderer = (design, width, height, path) => { drawn.Add(design + " " + width + "x" + height); p.Files[path] = "png"; };
            return drawn;
        }

        // ---- styles -------------------------------------------------------------------------

        private static void TestStylesAreMadeOfSafeVisibleSettings()
        {
            Check(Catalog.Styles.Length == 3, "Mac, Linux and clean Windows");
            Check(Catalog.Styles.Select(s => s.Key).Distinct().Count() == Catalog.Styles.Length, "each style has its own key");
            foreach (StyleDef style in Catalog.Styles)
            {
                foreach (string id in style.Settings.Concat(style.Off))
                {
                    TweakDef t = T(id);
                    Check(t.Kind == TweakKind.Registry || t.Kind == TweakKind.Custom, id + " installs and removes nothing");
                    Check(t.Reversible, id + " can be undone");
                    Check(!t.Admin || t.Kind == TweakKind.Registry, id + " can go through the administrator helper if it needs to");
                    Check(!t.Advanced && t.Warning == null, id + " carries no warning");
                }
                Check(style.Settings.Distinct().Count() == style.Settings.Length, style.Key + " lists each setting once");
                Check(!style.Settings.Intersect(style.Off).Any(), style.Key + " does not turn a setting both on and off");
                Check(style.Settings.Contains("look.wallpaper-" + style.Wallpaper), style.Key + " sets the wallpaper its card shows");
                Check(style.Settings.Select(T).Where(t => t.Group != null).GroupBy(t => t.Group).All(g => g.Count() == 1), style.Key + " has one setting per group");
                Check(style.Description.Length <= 110 && style.Description.EndsWith(".", StringComparison.Ordinal), style.Key + " has a short description");
                Check(Wallpapers_Designs.Contains(style.Wallpaper), style.Key + ": the wallpaper '" + style.Wallpaper + "' is drawn by the app");
            }
            Same(Catalog.Styles[0], Catalog.Style("mac"), "styles are found by key");
        }

        // Mirrors Wallpapers.Designs (that file needs WPF, so it is not compiled here).
        private static readonly string[] Wallpapers_Designs = { "dusk", "aurora", "pastel" };

        private static void TestSwitchingStylesKeepsOneLookAndUndoesCleanly()
        {
            MemoryPlatform p; FakeElevator e;
            Operations ops = NewOperations(out p, out e);
            p.BuildNumber = 26100;
            FakeRenderer(p);
            string[] all = Catalog.Styles.SelectMany(s => s.Settings.Concat(s.Off)).Distinct().ToArray();
            Func<string> mark = () => p.Wallpaper + "|" + p.AutoHide + "|" + p.DesktopIcons + "|" + string.Join(";", all.Select(T).SelectMany(t => t.Registry)
                .Select(r => r.Path + "\\" + r.Name + "=" + (p.RegGet(r.Path, r.Name) == null ? "<none>" : Convert.ToString(p.RegGet(r.Path, r.Name).Value))));
            string before = mark();

            foreach (StyleDef style in Catalog.Styles)
            {
                // What the interface does: put back what this style turns off, then turn its settings on.
                Dictionary<string, AppliedRecord> applied = ops.ReadAll(true).Applied;
                List<string> back = style.Off.Where(applied.ContainsKey).ToList();
                if (back.Count > 0) Check(ops.Undo(back).Results.All(r => r.Ok), style.Key + ": the previous style's extras are put back");
                Outcome on = ops.TurnOn(style.Settings);
                Check(on.Results.All(r => r.Ok), style.Key + " turns on");
                Check(style.Settings.All(id => ops.Check(id).State == TweakState.On), "every setting of " + style.Key + " is on");
                Check(style.Off.All(id => !ops.ReadAll(true).Applied.ContainsKey(id)), style.Key + ": nothing it excludes is left on by OptiWin");
                Check(p.Wallpaper.Contains(style.Wallpaper + "-"), style.Key + " shows its own wallpaper");
                Same(1, ops.ReadAll(true).Applied.Keys.Count(id => id.StartsWith("look.wallpaper-", StringComparison.Ordinal)), "one wallpaper recorded at a time");
            }
            Same(false, p.AutoHide, "the Linux style put back the taskbar the Mac style had hidden");
            Same("0", Convert.ToString(p.RegGet(Advanced, "TaskbarAl").Value), "Linux moved the icons to the left, and the clean style left them there");

            Check(ops.Undo(ops.ReadAll(true).Applied.Keys.ToList()).Results.All(r => r.Ok), "everything undoes");
            Same(before, mark(), "and the PC is exactly as before: wallpaper, taskbar, icons, registry");
            Same(0, ops.ReadAll(true).Applied.Count, "with nothing left in History");
        }

        private static void TestOnlyOneSettingOfAGroupIsOnAtATime()
        {
            MemoryPlatform p; FakeElevator e;
            Operations ops = NewOperations(out p, out e);
            FakeRenderer(p);
            string original = p.Wallpaper;

            Outcome both = ops.TurnOn(new[] { "look.wallpaper-dusk", "look.wallpaper-aurora" });
            Check(both.Results.All(r => r.Ok), "asking for two wallpapers at once is not an error");
            Check(p.Wallpaper.Contains("aurora-") && !ops.ReadAll(true).Applied.ContainsKey("look.wallpaper-dusk"), "the last one asked wins");

            Outcome next = ops.TurnOn(new[] { "look.wallpaper-pastel" });
            Check(p.Wallpaper.Contains("pastel-"), "a new wallpaper replaces the previous one");
            Check(!ops.ReadAll(true).Applied.ContainsKey("look.wallpaper-aurora"), "the previous one leaves History");
            Same(TweakState.Off, next.After.Status["look.wallpaper-aurora"].State, "and its switch is told it is off");
            ops.Undo(new[] { "look.wallpaper-pastel" });
            Same(original, p.Wallpaper, "undoing brings back the person's own picture, not the previous OptiWin one");

            ops.TurnOn(new[] { "desktop.taskbar-left" });
            Same(0L, Convert.ToInt64(p.RegGet(Advanced, "TaskbarAl").Value), "icons on the left");
            ops.TurnOn(new[] { "look.taskbar-center" });
            Same(1L, Convert.ToInt64(p.RegGet(Advanced, "TaskbarAl").Value), "then in the centre");
            Check(!ops.ReadAll(true).Applied.ContainsKey("desktop.taskbar-left"), "the left setting was undone first, across sections");
            ops.Undo(new[] { "look.taskbar-center" });
            Check(p.RegGet(Advanced, "TaskbarAl") == null, "undo restores what Windows had before both");
        }

        // ---- wallpapers and the taskbar ------------------------------------------------------

        private static void TestAWallpaperIsDrawnAtScreenSizeAndThePreviousOneComesBack()
        {
            var p = new MemoryPlatform { Screen = new[] { 2560, 1440 } };
            List<string> drawn = FakeRenderer(p);
            var engine = new Engine(p, Catalog);
            TweakDef dusk = T("look.wallpaper-dusk");
            string original = p.Wallpaper;
            p.RegSet(DesktopKey, "WallpaperStyle", RegKind.String, "2");

            Same(TweakState.Off, engine.GetStatus(dusk).State, "the person's own wallpaper");
            Check(engine.Apply(new[] { dusk })[0].Ok, "applies");
            Same("dusk 2560x1440", drawn.Single(), "drawn once, at the exact screen size");
            Check(p.Wallpaper.EndsWith("dusk-2560x1440.png", StringComparison.Ordinal) && p.Wallpaper.StartsWith(p.StateDirectory, StringComparison.Ordinal), "saved with OptiWin's files and set");
            Same("10", p.RegGet(DesktopKey, "WallpaperStyle").Value, "fills the screen");
            Same(TweakState.On, engine.GetStatus(dusk).State, "reads as on");
            Same(TweakState.Off, engine.GetStatus(T("look.wallpaper-aurora")).State, "the other designs read as off");

            Check(engine.Undo(new[] { dusk.Id })[0].Ok, "undoes");
            Same(original, p.Wallpaper, "the previous picture is back");
            Same("2", p.RegGet(DesktopKey, "WallpaperStyle").Value, "with its own way of filling the screen");
            Check(p.RegGet(DesktopKey, "TileWallpaper") == null, "and nothing added");

            engine.Apply(new[] { dusk });
            Same(1, drawn.Count, "a picture already drawn is reused");

            var odd = new MemoryPlatform { Screen = new[] { 0, 0 } };
            List<string> oddDrawn = FakeRenderer(odd);
            new Engine(odd, Catalog).Apply(new[] { T("look.wallpaper-aurora") });
            Same("aurora 1920x1080", oddDrawn.Single(), "an unusable screen size gets full HD");

            Handlers.WallpaperRenderer = null;
            var none = new MemoryPlatform();
            var noneEngine = new Engine(none, Catalog);
            ChangeResult r = noneEngine.Apply(new[] { T("look.wallpaper-pastel") })[0];
            Check(!r.Ok && noneEngine.LoadState().Count == 0, "without a way to draw, it fails cleanly and records nothing");
        }

        private static void TestTheTaskbarHidesLikeADockAndComesBack()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("look.taskbar-autohide");

            Same(TweakState.Off, engine.GetStatus(t).State, "always visible at first");
            Check(engine.Apply(new[] { t })[0].Ok && p.AutoHide == true, "hides itself");
            Check(engine.Undo(new[] { t.Id })[0].Ok && p.AutoHide == false, "visible again on undo");

            p.AutoHide = true;
            Same(TweakState.On, engine.GetStatus(t).State, "already hiding counts as done");

            var q = new MemoryPlatform { AutoHide = null };
            ChangeResult r = new Engine(q, Catalog).Apply(new[] { t })[0];
            Check(!r.Ok && r.Error.Contains("not available"), "no taskbar: a clear message");
        }

        // ---- startup apps -------------------------------------------------------------------

        private static MemoryPlatform StartupPc()
        {
            var p = new MemoryPlatform();
            Action<string, string, string, string> app = (where, name, command, company) =>
            {
                p.RegSet(where, name, RegKind.String, command);
                if (company != null) p.Identities[p.Expand(Startup.ProgramOf(command))] = new AppIdentity { Description = name, Company = company };
            };
            app(UserRun, "Discord", @"C:\Users\demo\AppData\Local\Discord\Update.exe --processStart Discord.exe", "Discord Inc.");
            app(UserRun, "OneDrive", "\"C:\\Program Files\\Microsoft OneDrive\\OneDrive.exe\" /background", "Microsoft Corporation");
            app(MachineRun, "RtkAudUService", "\"C:\\Windows\\System32\\RtkAudUService64.exe\" -background", null);
            app(MachineRun, "Logi Options", "\"C:\\Program Files\\Logitech\\LogiOptions.exe\" /noui", "Logitech");
            app(MachineRun32, "Steam", "\"C:\\Program Files (x86)\\Steam\\steam.exe\" -silent", "Valve Corporation");
            app(UserRun, "Greenshot", "\"C:\\Program Files\\Greenshot\\Greenshot.exe\"", "Greenshot");
            app(UserRun, "NordVPN", "\"C:\\Program Files\\NordVPN\\NordVPN.exe\" /autostart", "nordvpn s.a.");
            p.RegSet(UserRun, "", RegKind.String, "a default value is not an app");
            p.RegSet(UserRun, "Counter", RegKind.DWord, 1);

            // A shortcut in the person's Startup folder, next to the folder's own desktop.ini.
            string shortcut = Path.Combine(p.UserStartupFolder, "Spotify.lnk");
            p.Files[shortcut] = "";
            p.Files[Path.Combine(p.UserStartupFolder, "desktop.ini")] = "";
            p.Shortcuts[shortcut] = @"C:\Users\demo\AppData\Roaming\Spotify\Spotify.exe";
            p.Identities[@"C:\Users\demo\AppData\Roaming\Spotify\Spotify.exe"] = new AppIdentity { Description = "Spotify", Company = "Spotify Ltd" };

            // Store apps: Teams may start, WhatsApp was turned off by the person, Phone Link never asked.
            p.RegSet(Startup.StoreTasks + @"\MSTeams_8wekyb3d8bbwe\TeamsTfwStartupTask", "State", RegKind.DWord, 2);
            p.RegSet(Startup.StoreTasks + @"\5319275A.WhatsAppDesktop_cv1g1gvanyjgm\WhatsAppStartupTask", "State", RegKind.DWord, 1);
            p.RegSet(Startup.StoreTasks + @"\Microsoft.YourPhone_8wekyb3d8bbwe\YourPhoneStartupTask", "State", RegKind.DWord, 0);
            return p;
        }

        private static Catalog WithStartup(MemoryPlatform p)
        {
            Catalog catalog = Catalog.LoadEmbedded(typeof(Tests).Assembly);
            Startup.AddTo(catalog, p);
            return catalog;
        }

        private static void TestStartupAppsAreFoundWhereTaskManagerLooks()
        {
            MemoryPlatform p = StartupPc();
            Catalog catalog = WithStartup(p);
            List<TweakDef> apps = catalog.Module(Startup.ModuleKey).Tweaks.Where(t => t.Inverted).ToList();
            Func<string, TweakDef> app = title => apps.SingleOrDefault(t => t.Title == title);

            Same("Discord, Microsoft Teams, Spotify, Steam, WhatsApp, Greenshot, Logi Options, NordVPN, OneDrive, RtkAudUService",
                string.Join(", ", apps.Select(t => t.Title)), "apps that can wait, then unknown ones, then those better left on, alphabetically");
            Check(app("Discord").Section == Startup.Later && app("Steam").Section == Startup.Later && app("Spotify").Section == Startup.Later, "everyday apps can start later");
            Check(app("OneDrive").Section == Startup.Keep, "sync is better left on");
            Same(Startup.Unsure, app("Greenshot").Section, "an app OptiWin does not know is left to the person");
            Same(Startup.Keep, app("NordVPN").Section, "a VPN is better left on");
            Check(app("Logi Options").Section == Startup.Keep, "hardware companions are better left on");
            Check(app("RtkAudUService").Section == Startup.Keep, "programs in the Windows folder are better left on");
            Same("By Discord Inc.", app("Discord").Why, "the publisher says who it is");
            Check(app("Steam").Admin && app("Logi Options").Admin && !app("Discord").Admin && !app("Spotify").Admin, "apps registered for everyone need administrator permission");
            Same(@"HKLM\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32", app("Steam").Data["approvedPath"], "32-bit apps are approved where Windows looks for them");
            Same("Spotify.lnk", app("Spotify").Data["approvedName"], "a shortcut is known by its file name");
            Same(@"C:\Users\demo\AppData\Roaming\Spotify\Spotify.exe", app("Spotify").IconPath, "and shows the icon of the program it opens");
            Check(app("Microsoft Teams").Handler == "startup-task" && app("Microsoft Teams").Section == Startup.Later, "Store apps are there too");
            Check(app("Your Phone") == null && app("Phone Link") == null, "a Store app that never asked to start is not listed");

            var engine = new Engine(p, catalog);
            Same(TweakState.Off, engine.GetStatus(app("Microsoft Teams")).State, "Teams starts with Windows");
            Same(TweakState.On, engine.GetStatus(app("WhatsApp")).State, "WhatsApp was already turned off by the person");

            Catalog again = WithStartup(p);
            Check(apps.Select(t => t.Id).SequenceEqual(again.Module(Startup.ModuleKey).Tweaks.Where(t => t.Inverted).Select(t => t.Id)), "ids stay the same from one run to the next");
            Check(apps.All(t => t.Id.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-')), "ids are plain");
        }

        private static void TestTurningOffAStartupAppWritesWhatTaskManagerWrites()
        {
            MemoryPlatform p = StartupPc();
            Catalog catalog = WithStartup(p);
            var engine = new Engine(p, catalog);
            TweakDef discord = catalog.Module(Startup.ModuleKey).Tweaks.Single(t => t.Title == "Discord");

            Check(engine.Apply(new[] { discord })[0].Ok, "turns off");
            var value = (byte[])p.RegGet(UserApproved, "Discord").Value;
            Same(12, value.Length, "twelve bytes, as Task Manager writes");
            Same((byte)3, value[0], "marked as disabled");
            Same(p.Now.ToFileTimeUtc(), BitConverter.ToInt64(value, 4), "with the time it was turned off");
            Same(TweakState.On, engine.GetStatus(discord).State, "reads as not starting");
            Check(engine.Undo(new[] { discord.Id })[0].Ok && p.RegGet(UserApproved, "Discord") == null, "undo removes the mark, so it starts again");

            byte[] enabled = { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
            p.RegSet(UserApproved, "Discord", RegKind.Binary, enabled);
            Same(TweakState.Off, engine.GetStatus(discord).State, "02 means it may start");
            engine.Apply(new[] { discord });
            engine.Undo(new[] { discord.Id });
            Check(((byte[])p.RegGet(UserApproved, "Discord").Value).SequenceEqual(enabled), "undo puts back the exact bytes Windows had");
            Check(p.RegGet(UserRun, "Discord") != null, "the app's own entry is never touched");

            TweakDef teams = catalog.Module(Startup.ModuleKey).Tweaks.Single(t => t.Title == "Microsoft Teams");
            string task = Startup.StoreTasks + @"\MSTeams_8wekyb3d8bbwe\TeamsTfwStartupTask";
            Check(engine.Apply(new[] { teams })[0].Ok, "a Store app turns off");
            Same(1L, Convert.ToInt64(p.RegGet(task, "State").Value), "its task is marked as turned off by the person");
            Check(engine.Undo(new[] { teams.Id })[0].Ok, "and back");
            Same(2L, Convert.ToInt64(p.RegGet(task, "State").Value), "it may start again");

            // An app registered for everyone goes through the administrator helper.
            var elevator = new FakeElevator { Elevated = engine };
            var ops = new Operations(engine, elevator);
            TweakDef steam = catalog.Module(Startup.ModuleKey).Tweaks.Single(t => t.Title == "Steam");
            Check(ops.TurnOn(new[] { steam.Id }).Results.Single().Ok, "Steam turns off");
            Same("apply " + steam.Id, elevator.Calls.Single(), "with one administrator request");
            Check(p.RegGet(@"HKLM\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32", "Steam") != null, "marked where Windows reads 32-bit apps");
        }

        private static void TestStartupAppsThatCanWaitAreInTheOneClickList()
        {
            MemoryPlatform p = StartupPc();
            Catalog catalog = WithStartup(p);
            var engine = new Engine(p, catalog);
            var state = new AppState(new Operations(engine, new FakeElevator { Elevated = engine })) { Inline = true };
            state.Load();

            List<string> later = state.StartupLater().Select(t => t.Title).ToList();
            Same("Discord, Microsoft Teams, Spotify, Steam, WhatsApp", string.Join(", ", later), "only the apps known to be able to wait");
            List<TweakDef> todo = state.Improvements().Where(t => !state.ShownOn(t)).ToList();
            int recommended = state.RecommendedEverywhere().Count(t => !state.ShownOn(t));
            Same(recommended + 4, todo.Count, "the recommended settings, plus the four apps still starting");
            Check(todo.All(t => t.Section != Startup.Keep && t.Section != Startup.Unsure), "nothing unknown or better left on is proposed in bulk");
            Same(9, state.StartingWithWindows(), "nine apps start with Windows (WhatsApp is already off)");
        }

        private static void TestOnlyAppsKnownToWaitAreProposed()
        {
            Check(Startup.KnownLater("Discord C:\\Users\\demo\\AppData\\Local\\Discord\\Update.exe"), "Discord");
            Check(Startup.KnownLater("MicrosoftEdgeAutoLaunch \"C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe\""), "Edge's own launcher");
            Check(Startup.KnownLater("Ubisoft Connect C:\\Program Files (x86)\\Ubisoft\\upc.exe"), "game launchers");
            Check(!Startup.KnownLater("ZoomText C:\\Program Files\\ZoomText\\zt.exe"), "a screen magnifier is not Zoom");
            Check(!Startup.KnownLater("Contoso Helper C:\\Contoso\\helper.exe"), "an unknown app is not proposed");
            Check(Startup.Essential(@"C:\Program Files\Everything\Everything.exe", new AppIdentity { Company = "voidtools", Description = "Everything" }), "tools OptiWin installs keep running");
            Check(Startup.Essential(@"C:\Program Files\QuickLook\QuickLook.exe", new AppIdentity { Description = "QuickLook" }), "QuickLook keeps running");
        }

        private static void TestStoreAppNamesAreReadable()
        {
            Same("Spotify", Startup.StoreName("SpotifyAB.SpotifyMusic"), "known apps by their usual name");
            Same("Phone Link", Startup.StoreName("Microsoft.YourPhone"), "even when the package says otherwise");
            Same("Photo Editor", Startup.StoreName("Contoso.PhotoEditor"), "others spelled out");
            Same("HTML Viewer", Startup.StoreName("Fabrikam.HTMLViewer"), "capitals kept together");
            Same("Notes", Startup.StoreName("Notes"), "a single word stays as it is");
        }

        // ---- antivirus ----------------------------------------------------------------------

        private static void TestTwoAntivirusProgramsAreNoticed()
        {
            MemoryPlatform p; FakeElevator e;
            AppState state = NewState(out p, out e);
            Same(0, state.Antivirus.Length, "nothing known before the window asks");
            p.Antivirus = new[] { "AVG Antivirus", "McAfee LiveSafe" };
            int told = 0;
            state.Changed += ids => told++;
            state.LoadAntivirusAsync().GetAwaiter().GetResult();
            Same(2, state.Antivirus.Length, "both are reported");
            Same(1, told, "and the window is told");
        }

        // ---- the Linux-style terminal --------------------------------------------------------

        private const string TerminalSettingsText =
            "// This file was initially generated by Windows Terminal\n" +
            "{\n" +
            "    \"$schema\": \"https://aka.ms/terminal-profiles-schema\",\n" +
            "    \"defaultProfile\": \"{61c54bbd-c2c6-5271-96e7-009a87ff44bf}\",\n" +
            "    \"profiles\":\n" +
            "    {\n" +
            "        \"defaults\": {},\n" +
            "        \"list\":\n" +
            "        [\n" +
            "            { \"guid\": \"{61c54bbd-c2c6-5271-96e7-009a87ff44bf}\", \"name\": \"Windows PowerShell\", },\n" +
            "        ]\n" +
            "    },\n" +
            "    /* colour schemes */\n" +
            "    \"schemes\": [],\n" +
            "}\n";

        private static string TerminalSettings(IPlatform p)
        {
            return Path.Combine(p.LocalAppData, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState", "settings.json");
        }

        private static MemoryPlatform TerminalPc()
        {
            var p = new MemoryPlatform { BuildNumber = 26100 };
            p.OnPath.Add("wt.exe");
            p.Files[TerminalSettings(p)] = TerminalSettingsText;
            p.Files[Path.Combine(@"C:\Program Files\Git", "bin", "bash.exe")] = "";
            p.Files[Path.Combine(@"C:\Users\demo", ".bashrc")] = "export EDITOR=nano\n";
            return p;
        }

        private static void TestTheTerminalBecomesLinuxLikeAndGoesBack()
        {
            MemoryPlatform p = TerminalPc();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("developer.linux-terminal");
            string fragment = Path.Combine(p.LocalAppData, "Microsoft", "Windows Terminal", "Fragments", "OptiWin", "optiwin.json");
            string bashrc = Path.Combine(@"C:\Users\demo", ".bashrc");

            Same(TweakState.Off, engine.GetStatus(t).State, "available, not set up yet");
            Check(engine.Apply(new[] { t })[0].Ok, "applies");
            Dictionary<string, object> added = Json.ParseObject(p.Files[fragment]);
            var bash = (Dictionary<string, object>)Json.List(added, "profiles")[0];
            Same("Bash (OptiWin)", Json.Str(bash, "name"), "a Bash profile is added next to the others");
            Check(Json.Str(bash, "commandline").Contains("bash.exe\" --login -i"), "it opens Git's Bash as a login shell");
            Same("OptiWin Mocha", Json.Str(bash, "colorScheme"), "with a soft colour scheme");
            Same(3, Json.List(added, "profiles").Count(o => ((Dictionary<string, object>)o).ContainsKey("updates")), "PowerShell and Command Prompt get the same look");
            Same(2, Json.List(added, "schemes").Count, "two colour schemes come with it");
            Check(p.Files[TerminalSettings(p)].Contains("\"defaultProfile\": \"Bash (OptiWin)\""), "Bash opens by default");
            Check(p.Files[TerminalSettings(p)].Contains("// This file was initially generated"), "the rest of the settings file is left as it was, comments included");
            Check(p.Files[bashrc].StartsWith("export EDITOR=nano\n", StringComparison.Ordinal) && p.Files[bashrc].Contains("alias ll="), "the person's .bashrc keeps its lines and gains the usual aliases");
            Same(TweakState.On, engine.GetStatus(t).State, "reads as on");

            // Windows Terminal may write the default back as the profile's id.
            string guid = "{2c4de342-38b7-51cf-b940-2309a097f518}";
            p.Files[TerminalSettings(p)] = p.Files[TerminalSettings(p)]
                .Replace("\"defaultProfile\": \"Bash (OptiWin)\"", "\"defaultProfile\": \"" + guid + "\"")
                .Replace("\"name\": \"Windows PowerShell\", },", "\"name\": \"Windows PowerShell\", },\n            { \"guid\": \"" + guid + "\", \"name\": \"Bash (OptiWin)\", \"source\": \"OptiWin\" },");
            Same(TweakState.On, engine.GetStatus(t).State, "still on when the default is written as an id");

            Check(engine.Undo(new[] { t.Id })[0].Ok, "undoes");
            Check(!p.Files.ContainsKey(fragment), "the added profiles are gone");
            Check(p.Files[TerminalSettings(p)].Contains("\"defaultProfile\": \"{61c54bbd-c2c6-5271-96e7-009a87ff44bf}\""), "PowerShell is the default again");
            Same("export EDITOR=nano\n", p.Files[bashrc], ".bashrc is exactly as it was");
        }

        private static void TestTheTerminalInstallsWhatIsMissing()
        {
            TweakDef t = T("developer.linux-terminal");
            Func<MemoryPlatform, TweakStatus> status = p => new Engine(p, Catalog).GetStatus(t);
            string bash = Path.Combine(@"C:\Program Files\Git", "bin", "bash.exe");

            // Without winget, only what is already there can be used.
            MemoryPlatform noTerminal = TerminalPc();
            noTerminal.OnPath.Remove("wt.exe");
            Same("Windows Terminal is not installed", status(noTerminal).Reason, "no Windows Terminal and no way to install it");
            MemoryPlatform noBash = TerminalPc();
            noBash.Files.Remove(bash);
            Same("Install Git for Windows or Ubuntu first", status(noBash).Reason, "nothing to run Bash with and no way to install it");

            // With winget, one click installs Git first.
            MemoryPlatform fresh = TerminalPc();
            fresh.Files.Remove(bash);
            fresh.OnPath.Add("winget.exe");
            fresh.Runner = (exe, args) =>
            {
                if (exe == "winget.exe" && args.StartsWith("install --id Git.Git", StringComparison.Ordinal)) fresh.Files[bash] = "";
                return new ProcessResult { Started = true };
            };
            Same(TweakState.Off, status(fresh).State, "offered even though Git is missing");
            Check(new Engine(fresh, Catalog).Apply(new[] { t })[0].Ok, "one click");
            Check(fresh.Commands.Any(c => c.StartsWith("winget.exe install --id Git.Git ", StringComparison.Ordinal)), "Git was installed first");
            Check(fresh.Files[TerminalSettings(fresh)].Contains("\"defaultProfile\": \"Bash (OptiWin)\""), "then Bash opens by default");

            var failing = TerminalPc();
            failing.Files.Remove(bash);
            failing.OnPath.Add("winget.exe");
            failing.Runner = (exe, args) => new ProcessResult { Started = true, ExitCode = 1 };
            var failingEngine = new Engine(failing, Catalog);
            ChangeResult r = failingEngine.Apply(new[] { t })[0];
            Check(!r.Ok && r.Error.Contains("Git for Windows could not be installed"), "a failed download says so");
            Check(failingEngine.LoadState().Count == 0 && !failing.Files[TerminalSettings(failing)].Contains("OptiWin"), "and nothing is half done");

            // Windows Terminal never opened: OptiWin writes the first settings file, and undo leaves PowerShell first.
            MemoryPlatform neverOpened = TerminalPc();
            neverOpened.Files.Remove(TerminalSettings(neverOpened));
            var engine = new Engine(neverOpened, Catalog);
            Check(engine.Apply(new[] { t })[0].Ok, "works before Windows Terminal was ever opened");
            Check(neverOpened.Files[TerminalSettings(neverOpened)].Contains("\"defaultProfile\": \"Bash (OptiWin)\""), "Bash opens first");
            Check(engine.Undo(new[] { t.Id })[0].Ok, "undoes");
            Check(neverOpened.Files[TerminalSettings(neverOpened)].Contains("\"defaultProfile\": \"{61c54bbd-c2c6-5271-96e7-009a87ff44bf}\""), "Windows PowerShell opens first again, as by default");

            // With Ubuntu installed, the terminal opens Ubuntu itself.
            noBash.RegSet(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Lxss\{0e1d2c3b-4a59-6877-8695-a4b3c2d1e0f9}", "DistributionName", RegKind.String, "Ubuntu");
            Same(TweakState.Off, status(noBash).State, "Ubuntu is enough");
            Check(new Engine(noBash, Catalog).Apply(new[] { t })[0].Ok, "applies");
            Check(noBash.Files[TerminalSettings(noBash)].Contains("\"defaultProfile\": \"Ubuntu\""), "Ubuntu opens by default");
            Check(!noBash.Files[Path.Combine(@"C:\Users\demo", ".bashrc")].Contains("OptiWin"), "Git's .bashrc is left alone when Git is not there");
        }

        private static void TestAnInstallMakesDependentSettingsAvailable()
        {
            MemoryPlatform p; FakeElevator e;
            Operations ops = NewOperations(out p, out e);
            p.OnPath.Add("winget.exe");
            p.Runner = (exe, args) =>
            {
                if (args.StartsWith("install --id Git.Git", StringComparison.Ordinal)) p.OnPath.Add("git.exe");
                return new ProcessResult { Started = true, ExitCode = args.StartsWith("list", StringComparison.Ordinal) ? 1 : 0, Output = "false" };
            };
            Same(TweakState.NotApplicable, ops.ReadAll(true).Status["developer.git-long-paths"].State, "Git's setting waits for Git");
            Outcome installed = ops.TurnOn(new[] { "developer.install-git" });
            Check(installed.Results.Single().Ok, "Git installs");
            Check(installed.After.Status.ContainsKey("developer.git-long-paths") && installed.After.Status["developer.git-long-paths"].State != TweakState.NotApplicable,
                "and the setting that needs Git is offered right away, without restarting OptiWin");
        }

        private static void TestUbuntuIsInstalledWithTheOfficialCommand()
        {
            var p = new MemoryPlatform { BuildNumber = 26100 };
            var engine = new Engine(p, Catalog);
            TweakDef t = T("developer.install-ubuntu");

            Same(TweakState.Off, engine.GetStatus(t).State, "no Linux yet");
            Check(engine.Apply(new[] { t })[0].Ok, "starts the installation");
            Check(p.Commands.Contains("elevated: wsl.exe --install -d Ubuntu"), "Microsoft's own command, with administrator rights, in a visible window");
            Same(TweakState.Off, engine.GetStatus(t).State, "not done until the PC restarts and Ubuntu is set up");
            p.RegSet(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Lxss\{0e1d2c3b-4a59-6877-8695-a4b3c2d1e0f9}", "DistributionName", RegKind.String, "Ubuntu-24.04");
            Same(TweakState.On, engine.GetStatus(t).State, "then it reads as installed");

            var failing = new MemoryPlatform { BuildNumber = 26100, ElevatedRunner = (exe, args) => 1 };
            ChangeResult r = new Engine(failing, Catalog).Apply(new[] { t })[0];
            Check(!r.Ok && r.Error.Contains("code 1"), "a failed installation says so");

            Same(TweakState.NotApplicable, new Engine(new MemoryPlatform { BuildNumber = 17763 }, Catalog).GetStatus(t).State, "too old a Windows: not offered");
        }

        private static void TestTerminalSettingsWithCommentsCanBeRead()
        {
            var o = (Dictionary<string, object>)Json.ParseLenient("// note\n{ \"a\": \"https://example.com//x\", /* block */ \"b\": [1, 2, ], }");
            Same("https://example.com//x", Json.Str(o, "a"), "slashes inside text are kept");
            Same(2, Json.List(o, "b").Count, "trailing commas are accepted");
            Check(Json.ParseLenient(TerminalSettingsText) is Dictionary<string, object>, "a real settings file reads");
        }
    }
}

namespace OptiWin.Tests
{
    internal static partial class Tests
    {
        private static void TestANewerVersionIsNoticedAndNotAnOlderOne()
        {
            const string answer = "{ \"tag_name\": \"v2.4.0\", \"html_url\": \"https://github.com/ElyasAhm4di/opti_win/releases/tag/v2.4.0\" }";
            Release r = Updates.Newer(answer, new Version(2, 3, 0, 0));
            Check(r != null && r.Version == "2.4.0" && r.Url.EndsWith("v2.4.0", StringComparison.Ordinal), "2.4.0 is newer than 2.3.0");
            Check(Updates.Newer(answer, new Version(2, 4, 0, 0)) == null, "the same version is not announced");
            Check(Updates.Newer(answer, new Version(2, 5, 0, 0)) == null, "an older one neither");
            Check(Updates.Newer("{ \"message\": \"Not Found\" }", new Version(2, 3, 0, 0)) == null, "an odd answer says nothing");
        }
    }
}
