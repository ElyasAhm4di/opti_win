using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OptiWin.Core;

namespace OptiWin.Tests
{
    /// <summary>
    /// Engine tests with no framework: each test is a method, a failed check throws.
    /// Run with:  dotnet run --project tests/OptiWin.Tests
    /// </summary>
    internal static partial class Tests
    {
        private static int Main()
        {
            var tests = typeof(Tests).GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                .Where(m => m.Name.StartsWith("Test", StringComparison.Ordinal)).OrderBy(m => m.MetadataToken).ToList();
            int failed = 0;
            foreach (MethodInfo test in tests)
            {
                try
                {
                    test.Invoke(null, null);
                    Console.WriteLine("ok    " + Words(test.Name));
                }
                catch (TargetInvocationException error)
                {
                    failed++;
                    Console.WriteLine("FAIL  " + Words(test.Name) + "\n      " + error.InnerException.Message);
                }
            }
            Console.WriteLine();
            Console.WriteLine((tests.Count - failed) + " of " + tests.Count + " tests passed.");
            return failed == 0 ? 0 : 1;
        }

        private static string Words(string name)
        {
            return string.Concat(name.Substring(4).Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));
        }

        private static void Check(bool condition, string what)
        {
            if (!condition) throw new Exception("Expected: " + what);
        }

        private static void Same(object expected, object actual, string what)
        {
            if (!Equals(expected, actual)) throw new Exception(what + ": expected <" + expected + "> but was <" + actual + ">");
        }

        // ---- fixtures -----------------------------------------------------------------------

        private static readonly Catalog Catalog = Catalog.LoadEmbedded(typeof(Tests).Assembly);

        private sealed class FakeElevator : IElevator
        {
            public readonly List<string> Calls = new List<string>();
            public string Refuse;
            public Engine Elevated;

            public string Run(string action, IList<string> ids)
            {
                Calls.Add(action + " " + string.Join(",", ids));
                if (Refuse != null) return Refuse;
                if (action == "apply") Elevated.Apply(ids.Select(id => Elevated.Catalog.Find(id)));
                else Elevated.Undo(ids);
                return null;
            }
        }

        private static Operations NewOperations(out MemoryPlatform platform, out FakeElevator elevator)
        {
            platform = new MemoryPlatform();
            var engine = new Engine(platform, Catalog);
            elevator = new FakeElevator { Elevated = engine };
            return new Operations(engine, elevator);
        }

        private static TweakDef T(string id)
        {
            TweakDef t = Catalog.Find(id);
            Check(t != null, "setting " + id + " exists");
            return t;
        }

        private const string Advanced = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

        // ---- JSON ---------------------------------------------------------------------------

        private static void TestJsonReadsAndWritesBack()
        {
            const string text = "{ \"a\": 1, \"b\": [true, null, \"x\\n\\u00e9\"], \"c\": { \"d\": -2.5 }, \"e\": \"\" }";
            Dictionary<string, object> o = Json.ParseObject(text);
            Same(1L, o["a"], "whole numbers are long");
            Same("x\n\u00e9", Json.List(o, "b")[2], "escapes");
            Same(-2.5, Json.Obj(o, "c")["d"], "fractions are double");
            Same("", o["e"], "empty string");
            Dictionary<string, object> again = Json.ParseObject(Json.Write(o));
            Same(Json.Write(o), Json.Write(again), "write then read is stable");
        }

        private static void TestJsonRejectsBrokenText()
        {
            foreach (string bad in new[] { "{", "{\"a\":}", "[1,]", "{\"a\":1} x", "\"open" })
            {
                bool threw = false;
                try { Json.Parse(bad); } catch (FormatException) { threw = true; }
                Check(threw, "\"" + bad + "\" is rejected");
            }
        }

        // ---- catalogue ----------------------------------------------------------------------

        private static void TestCatalogueIsConsistent()
        {
            Same(8, Catalog.Modules.Count, "sections");
            Same(76, Catalog.Tweaks.Count, "settings");
            foreach (TweakDef t in Catalog.Tweaks)
            {
                Check(t.Id.StartsWith(t.Module.ToLowerInvariant() + ".", StringComparison.Ordinal), t.Id + " is prefixed by its section");
                Check(t.Id.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-'), t.Id + " is lowercase");
                Check(t.Title.Length <= 60, t.Id + " has a short title (" + t.Title.Length + ")");
                Check(t.Why.Length <= 170 && ".!?".IndexOf(t.Why[t.Why.Length - 1]) >= 0, t.Id + " has a one-sentence explanation ending with punctuation");
                Check(t.TechLines().All(line => line.Length > 0), t.Id + " says concretely what it does");
            }
        }

        private static void TestAdminSettingsAreFlaggedAndReplayable()
        {
            foreach (TweakDef t in Catalog.Tweaks)
            {
                bool system = t.Registry.Any(e => e.Path.StartsWith("HKLM\\", StringComparison.Ordinal) ||
                                                  e.Path.StartsWith("HKCU\\Software\\Policies\\", StringComparison.Ordinal));
                if (system) Check(t.Admin, t.Id + " writes to a protected place, so it is marked admin");
                if (t.Admin) Check(t.Kind == TweakKind.Registry, t.Id + " is admin, so it must be plain registry values (the helper replays only those)");
            }
        }

        private static void TestRecommendationsAreSafeOnes()
        {
            foreach (TweakDef t in Catalog.Tweaks.Where(x => x.Recommended))
            {
                Check(t.Kind == TweakKind.Registry || t.Kind == TweakKind.Custom, t.Id + " recommended: no install or uninstall");
                Check(!t.Advanced && t.Warning == null, t.Id + " recommended: not advanced, no warning");
            }
            int counted = Catalog.Modules.Where(m => !m.OptIn).Sum(m => m.Tweaks.Count(t => t.Recommended));
            Same(18, counted, "recommended settings counted on the home page");
        }

        // ---- registry settings --------------------------------------------------------------

        private static void TestTurningOnWritesTheValueAndUndoRemovesIt()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("explorer.show-extensions");

            Same(TweakState.Off, engine.GetStatus(t).State, "off at first");
            Check(engine.Apply(new[] { t })[0].Ok, "apply succeeds");
            Same(0L, p.RegGet(Advanced, "HideFileExt").Value, "value written");
            Same(TweakState.On, engine.GetStatus(t).State, "on after apply");
            Check(engine.LoadState().ContainsKey(t.Id), "original state recorded");

            Check(engine.Undo(new[] { t.Id })[0].Ok, "undo succeeds");
            Check(p.RegGet(Advanced, "HideFileExt") == null, "value removed, as it did not exist before");
            Check(!p.RegKeyExists(Advanced), "keys OptiWin created are removed");
            Check(!engine.LoadState().ContainsKey(t.Id), "record forgotten");
        }

        private static void TestUndoRestoresTheExactPreviousValue()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("explorer.show-extensions");
            p.RegSet(Advanced, "HideFileExt", RegKind.DWord, 1);
            p.RegSet(Advanced, "Other", RegKind.String, "keep me");

            engine.Apply(new[] { t });
            engine.Undo(new[] { t.Id });

            Same(1L, p.RegGet(Advanced, "HideFileExt").Value, "previous value restored");
            Same("keep me", p.RegGet(Advanced, "Other").Value, "neighbouring values untouched");
        }

        private static void TestTheOriginalStateIsNeverOverwritten()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("desktop.fast-menus");
            const string desktop = @"HKCU\Control Panel\Desktop";
            p.RegSet(desktop, "MenuShowDelay", RegKind.String, "400");

            engine.Apply(new[] { t });
            p.RegSet(desktop, "MenuShowDelay", RegKind.String, "250"); // Windows or the user changes it meanwhile
            engine.Apply(new[] { t });                                  // turned on again from the home page
            engine.Undo(new[] { t.Id });

            Same("400", p.RegGet(desktop, "MenuShowDelay").Value, "back to what Windows had before OptiWin");
        }

        private static void TestDefaultValueSettingCleansUpItsKeys()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("explorer.classic-context-menu");
            const string clsid = @"HKCU\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
            p.RegSet(@"HKCU\Software\Classes\CLSID", "marker", RegKind.String, "x");

            engine.Apply(new[] { t });
            Check(p.RegGet(clsid + @"\InprocServer32", "") != null, "the (Default) value is written");
            Same(TweakState.On, engine.GetStatus(t).State, "on");

            engine.Undo(new[] { t.Id });
            Check(!p.RegKeyExists(clsid), "the key Windows reacts to is gone");
            Check(p.RegKeyExists(@"HKCU\Software\Classes\CLSID"), "keys that existed before stay");
        }

        private static void TestAFailedChangeLeavesNothingHalfDone()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("search.no-web"); // two values, in two keys
            p.DenyWrite = (path, name) => name == "BingSearchEnabled";

            ChangeResult r = engine.Apply(new[] { t })[0];
            Check(!r.Ok && r.Error.Contains("administrator"), "fails with a clear message");
            Check(p.RegGet(@"HKCU\Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions") == null, "first value rolled back");
            Check(!engine.LoadState().ContainsKey(t.Id), "nothing recorded in History");
        }

        // ---- status -------------------------------------------------------------------------

        private static void TestSettingsForNewerWindowsAreNotOffered()
        {
            var p = new MemoryPlatform { BuildNumber = 19045 };
            var engine = new Engine(p, Catalog);
            TweakStatus s = engine.GetStatus(T("desktop.taskbar-left"));
            Same(TweakState.NotApplicable, s.State, "Windows 11 setting on Windows 10");
            Same("Needs Windows 11", s.Reason, "reason");
            p.BuildNumber = 22000;
            Same("Needs a newer version of Windows", engine.GetStatus(T("desktop.end-task")).Reason, "older Windows 11");
        }

        private static void TestAccessibilityInUseIsLeftAlone()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("desktop.accessibility-shortcuts");
            Same(TweakState.Off, engine.GetStatus(t).State, "offered by default");
            p.RegSet(@"HKCU\Control Panel\Accessibility\StickyKeys", "Flags", RegKind.String, "511"); // Sticky Keys is on
            Same(TweakState.NotApplicable, engine.GetStatus(t).State, "not offered when the feature is in use");
        }

        private static void TestTerminalDefaultCountsWhenWindowsAlreadyDecides()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("developer.default-terminal");
            Same(TweakState.NotApplicable, engine.GetStatus(t).State, "needs Windows Terminal");
            p.OnPath.Add("wt.exe");
            Same(TweakState.On, engine.GetStatus(t).State, "already the default on recent Windows 11");
            p.RegSet(@"HKCU\Console\%%Startup", "DelegationTerminal", RegKind.String, "{B23D10C0-E52E-411E-9D5B-C09FDF709C7D}");
            Same(TweakState.Off, engine.GetStatus(t).State, "off when the old console is chosen");
        }

        private static void TestStoreAppsAreWhatWindowsSaysTheyAre()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog) { AppListLifetimeMs = 0 };
            TweakDef t = T("apps.clipchamp");
            string listed = "Microsoft.WindowsTerminal\r\nClipchamp.ClipchampExtra\r\n";
            p.Runner = (exe, args) => new ProcessResult { Started = true, Output = listed };

            Same(TweakState.Checking, engine.GetStatus(t, true).State, "a quick read defers it");
            Same(0, p.Commands.Count, "without asking Windows");
            Same(TweakState.On, engine.GetStatus(t).State, "absent app counts as done (a similar name does not confuse it)");
            listed += "Clipchamp.Clipchamp\r\n";
            Same(TweakState.Off, engine.GetStatus(t).State, "installed app is offered for removal");

            p.Runner = (exe, args) => new ProcessResult { Started = true, ExitCode = 1 };
            Same(TweakState.Error, engine.GetStatus(t).State, "a failed listing is reported, not guessed");
        }

        private static void TestUninstallingAnAppChecksThatWindowsDidIt()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("apps.weather");
            var apps = new HashSet<string> { t.PackageName };
            bool obey = false;
            p.Runner = (exe, args) =>
            {
                if (args.Contains(Engine.ListAppsCommand)) return new ProcessResult { Started = true, Output = string.Join("\n", apps) };
                if (obey) apps.Remove(t.PackageName);
                return new ProcessResult { Started = true };
            };

            ChangeResult refused = engine.Apply(new[] { t })[0];
            Check(!refused.Ok && !engine.LoadState().ContainsKey(t.Id), "if the app is still there, it is a failure and nothing is recorded");
            obey = true;
            Check(engine.Apply(new[] { t })[0].Ok, "succeeds when Windows removes it");
            Same(TweakState.On, engine.GetStatus(t).State, "and it reads as gone straight away");
            Check(engine.Undo(new[] { t.Id })[0].Ok && !engine.LoadState().ContainsKey(t.Id), "undo only forgets it: the Store reinstalls");
        }

        private static void TestWingetIsSlowSoItIsCheckedOnDemand()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("search.install-everything");
            Same(TweakState.NotApplicable, engine.GetStatus(t).State, "winget missing");
            p.OnPath.Add("winget.exe");
            Same(TweakState.Checking, engine.GetStatus(t, true).State, "deferred when a quick read is asked");
            Same(0, p.Commands.Count, "and winget was not run");
            p.Runner = (exe, args) => new ProcessResult { Started = true, ExitCode = args.StartsWith("list") ? 1 : 0 };
            Same(TweakState.Off, engine.GetStatus(t).State, "not installed");
        }

        // ---- custom handlers ----------------------------------------------------------------

        private static void TestProfileBlockIsAddedAndRemovedCleanly()
        {
            string block = ProfileBlock.Text;
            Check(block.All(c => c < 128), "the block is plain ASCII");
            Same(block + "\r\n", ProfileBlock.AddTo("", block), "into an empty profile");

            const string original = "Set-Location C:\\dev\r\n";
            string with = ProfileBlock.AddTo(original, block);
            Check(with.StartsWith(original, StringComparison.Ordinal) && with.Contains(block), "after existing content");
            Same(with, ProfileBlock.AddTo(with, block), "adding twice changes nothing");
            Same(original + "\r\n", ProfileBlock.RemoveFrom(with), "removal leaves the rest");

            string old = "before\r\n" + ProfileBlock.Begin + "\r\nold version\r\n" + ProfileBlock.End + "\r\nafter\r\n";
            Same("before\r\n" + block + "\r\nafter\r\n", ProfileBlock.AddTo(old, block), "an older block is replaced in place");
        }

        private static void TestPowerShellProfileSettingRoundTrips()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("developer.powershell-profile");
            string mine = Path.Combine(p.Documents, "WindowsPowerShell", "profile.ps1");
            string other = Path.Combine(p.Documents, "PowerShell", "profile.ps1");
            p.Files[mine] = "Write-Host hello\r\n";

            Check(engine.Apply(new[] { t })[0].Ok, "apply");
            Same(TweakState.On, engine.GetStatus(t).State, "on");
            Check(p.Files[mine].StartsWith("Write-Host hello", StringComparison.Ordinal), "my own lines stay first");

            engine.Undo(new[] { t.Id });
            Check(p.Files[mine].Contains("Write-Host hello") && !p.Files[mine].Contains(ProfileBlock.Begin), "block removed, my lines kept");
            Check(!p.Files.ContainsKey(other), "a profile OptiWin created is deleted again");
        }

        private static void TestPythonAliasAndGitSettings()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);

            TweakDef python = T("developer.python-store-alias");
            string stub = Path.Combine(p.LocalAppData, "Microsoft", "WindowsApps", "python.exe");
            p.Files[stub] = "";
            Same(TweakState.Off, engine.GetStatus(python).State, "stub present");
            engine.Apply(new[] { python });
            Check(!p.Files.ContainsKey(stub), "stub deleted");
            p.Files[stub] = "";
            p.Folders.Add(Path.Combine(p.LocalAppData, "Microsoft", "WindowsApps", "PythonSoftwareFoundation.Python.3.12_qbz5n2kfra8p0"));
            Same(TweakState.NotApplicable, engine.GetStatus(python).State, "left alone when Python is from the Store");

            TweakDef git = T("developer.git-long-paths");
            Same(TweakState.NotApplicable, engine.GetStatus(git).State, "git missing");
            p.OnPath.Add("git.exe");
            string value = "";
            p.Runner = (exe, args) =>
            {
                if (args.Contains("--get")) return new ProcessResult { Started = true, ExitCode = value.Length == 0 ? 1 : 0, Output = value };
                if (args.Contains("--unset")) value = "";
                else value = args.EndsWith("true", StringComparison.Ordinal) ? "true\n" : "false\n";
                return new ProcessResult { Started = true };
            };
            Same(TweakState.Off, engine.GetStatus(git).State, "off");
            engine.Apply(new[] { git });
            Same(TweakState.On, engine.GetStatus(git).State, "on");
            engine.Undo(new[] { git.Id });
            Same("", value, "unset again, as it was");
        }

        // ---- operations ---------------------------------------------------------------------

        private static void TestAdminSettingsGoThroughOneElevation()
        {
            MemoryPlatform p; FakeElevator elevator;
            Operations ops = NewOperations(out p, out elevator);
            Outcome outcome = ops.TurnOn(new[] { "explorer.show-extensions", "search.no-web", "desktop.widgets", "developer.long-paths" });

            Check(outcome.Results.All(r => r.Ok), "all succeed");
            Same(1, elevator.Calls.Count, "Windows asks once");
            Same("apply search.no-web,desktop.widgets,developer.long-paths", elevator.Calls[0], "with every admin setting in the batch");
            Same("explorer.show-extensions,search.no-web,desktop.widgets,developer.long-paths", string.Join(",", outcome.Changed), "what changed is reported, for the restart bar");
            Same(TweakState.On, outcome.After.Status["desktop.widgets"].State, "fresh status returned");
            Check(outcome.After.Applied.ContainsKey("search.no-web"), "fresh history returned");
        }

        private static void TestDeclinedElevationChangesNothing()
        {
            MemoryPlatform p; FakeElevator elevator;
            Operations ops = NewOperations(out p, out elevator);
            elevator.Refuse = "Administrator permission was declined.";
            Outcome outcome = ops.TurnOn(new[] { "search.no-web", "explorer.show-extensions" });

            ChangeResult admin = outcome.Results.Single(r => r.Id == "search.no-web");
            Check(!admin.Ok && admin.Error == elevator.Refuse, "the admin setting reports the refusal");
            Check(outcome.Results.Single(r => r.Id == "explorer.show-extensions").Ok, "the others still apply");
            Same(TweakState.Off, outcome.After.Status["search.no-web"].State, "and it stays off");
            Same("explorer.show-extensions", string.Join(",", outcome.Changed), "only the applied one is reported as changed");
        }

        private static void TestAlreadySetAndUnknownAreHandled()
        {
            MemoryPlatform p; FakeElevator elevator;
            Operations ops = NewOperations(out p, out elevator);
            p.RegSet(Advanced, "HideFileExt", RegKind.DWord, 0); // already how the user set it
            Outcome on = ops.TurnOn(new[] { "explorer.show-extensions", "no.such-setting", "explorer.show-extensions" });

            Same(1, on.Results.Count, "unknown and duplicate ids are ignored");
            Check(on.Results[0].Ok && !on.After.Applied.ContainsKey("explorer.show-extensions"), "nothing recorded: OptiWin did not change it");

            Outcome off = ops.Undo(new[] { "explorer.show-extensions" });
            Check(off.Results[0].Ok, "undoing something OptiWin never did is a no-op");
            Same(0L, p.RegGet(Advanced, "HideFileExt").Value, "and the user's own setting is left alone");
        }

        private static void TestUndoIsNewestFirstAndElevatesWhenNeeded()
        {
            MemoryPlatform p; FakeElevator elevator;
            Operations ops = NewOperations(out p, out elevator);
            ops.TurnOn(new[] { "quiet.tips", "desktop.widgets", "quiet.lock-screen" });
            elevator.Calls.Clear();

            Outcome outcome = ops.Undo(new[] { "quiet.tips", "desktop.widgets", "quiet.lock-screen" });
            Check(outcome.Results.All(r => r.Ok), "all undone");
            Same("undo desktop.widgets", elevator.Calls.Single(), "the admin one is undone with elevation");
            Same(0, outcome.After.Applied.Count, "History is empty");
            Same(TweakState.Off, ops.ReadAll(true).Status["quiet.tips"].State, "everything is off again");
        }

        private static void TestEverySettingTurnsOnAndBackOff()
        {
            // The broad sweep: every registry setting, from a blank registry and from one that
            // already holds other values, must come back to exactly where it started.
            foreach (bool prefilled in new[] { false, true })
            {
                foreach (TweakDef t in Catalog.Tweaks.Where(x => x.Kind == TweakKind.Registry))
                {
                    var p = new MemoryPlatform { Admin = true };
                    if (prefilled)
                        foreach (RegistryEntry e in t.Registry)
                        {
                            if (e.Kind == RegKind.DWord) p.RegSet(e.Path, e.Name, RegKind.DWord, 7777);
                            else p.RegSet(e.Path, e.Name, RegKind.String, "original");
                        }
                    string before = Dump(p, t);
                    var engine = new Engine(p, Catalog);
                    if (engine.GetStatus(t).State == TweakState.NotApplicable) continue;

                    Check(engine.Apply(new[] { t })[0].Ok, t.Id + " applies");
                    Same(TweakState.On, engine.GetStatus(t).State, t.Id + " reads as on");
                    Check(engine.Undo(new[] { t.Id })[0].Ok, t.Id + " undoes");
                    Same(before, Dump(p, t), t.Id + " is back to its starting point (prefilled=" + prefilled + ")");
                }
            }
        }

        private static string Dump(MemoryPlatform p, TweakDef t)
        {
            return string.Join(";", t.Registry.Select(e =>
            {
                RegValue v = p.RegGet(e.Path, e.Name);
                return e.Path + "|" + e.Name + "=" + (v == null ? "<none>" : v.Kind + ":" + v.Value) + "|key=" + p.RegKeyExists(e.Path);
            }));
        }

        private static void TestHistorySurvivesARestartOfTheApp()
        {
            var p = new MemoryPlatform();
            new Engine(p, Catalog).Apply(new[] { T("quiet.tips"), T("desktop.clipboard-history") });

            var later = new Engine(p, Catalog); // a new run of the app, same disk
            Dictionary<string, AppliedRecord> state = later.LoadState();
            Same(2, state.Count, "both records are read back");
            Same(p.Clock, state["quiet.tips"].AppliedAt, "with their date");
            Check(state["quiet.tips"].Order < state["desktop.clipboard-history"].Order, "and their order");
            Check(later.Undo(new[] { "quiet.tips", "desktop.clipboard-history" }).All(r => r.Ok), "and they can still be undone");
        }
    }
}
