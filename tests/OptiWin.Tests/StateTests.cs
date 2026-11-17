using System;
using System.Collections.Generic;
using System.Linq;
using OptiWin.Core;
using OptiWin.Ui;

namespace OptiWin.Tests
{
    // The state behind the window: what a switch shows while a change is in flight, what the
    // restart bar counts, what the home page notices. Run inline, so every step is deterministic.
    internal static partial class Tests
    {
        private static AppState NewState(out MemoryPlatform platform, out FakeElevator elevator)
        {
            var state = new AppState(NewOperations(out platform, out elevator)) { Inline = true };
            state.Load();
            return state;
        }

        private static void TestASwitchShowsTheRequestedStateWhileWorking()
        {
            MemoryPlatform p; FakeElevator e;
            AppState state = NewState(out p, out e);
            TweakDef t = T("explorer.show-extensions");
            var seen = new List<string>();
            state.Changed += ids => seen.Add((state.Busy.Contains(t.Id) ? "busy" : "idle") + ":" + (state.ShownOn(t) ? "on" : "off") + ":" + (state.IsOn(t) ? "real-on" : "real-off"));

            state.SetAsync(new[] { t.Id }, true).GetAwaiter().GetResult();

            Same("busy:on:real-off", seen[0], "first the switch moves, before Windows has been touched");
            Same("idle:on:real-on", seen[1], "then the real state catches up");
            Check(state.ByOptiWin(t), "and History knows about it");
        }

        private static void TestAFailedChangePutsTheSwitchBackAndExplains()
        {
            MemoryPlatform p; FakeElevator e;
            AppState state = NewState(out p, out e);
            e.Refuse = "Administrator permission was declined.";
            TweakDef t = T("desktop.widgets");

            Outcome outcome = state.SetAsync(new[] { t.Id }, true).GetAwaiter().GetResult();

            Check(outcome != null && !outcome.Results[0].Ok, "the change is reported as failed");
            Check(!state.ShownOn(t), "the switch is back to off");
            Same(e.Refuse, state.Errors[t.Id], "with the reason next to it");
            Check(!state.Busy.Contains(t.Id) && !state.ByOptiWin(t), "nothing is left busy or recorded");

            e.Refuse = null;
            state.SetAsync(new[] { t.Id }, true).GetAwaiter().GetResult();
            Check(state.ShownOn(t) && !state.Errors.ContainsKey(t.Id), "a later success clears the message");
        }

        private static void TestTheRestartBarCountsWhatIsReallyWaiting()
        {
            MemoryPlatform p; FakeElevator e;
            AppState state = NewState(out p, out e);
            string[] three = { "explorer.show-extensions", "explorer.compact-rows", "quiet.explorer-onedrive-ads" };

            state.SetAsync(three, true).GetAwaiter().GetResult();
            Same(3, state.PendingExplorer, "three settings wait for File Explorer");
            state.SetAsync(new[] { three[0] }, false).GetAwaiter().GetResult();
            Same(2, state.PendingExplorer, "turning one back off cancels it out");
            state.SetAsync(new[] { "desktop.scrollbars", "developer.long-paths" }, true).GetAwaiter().GetResult();
            Check(state.PendingSignIn && state.PendingReboot, "sign-in and reboot are tracked separately");

            state.RestartExplorerAsync().GetAwaiter().GetResult();
            Same(0, state.PendingExplorer, "restarting File Explorer clears its count");
            Same(1, p.ExplorerRestarts, "and it was restarted once");
            Check(state.PendingSignIn && state.PendingReboot, "the other reminders stay");
        }

        private static void TestWindowsResettingASettingIsNoticed()
        {
            MemoryPlatform p; FakeElevator e;
            AppState state = NewState(out p, out e);
            TweakDef t = T("quiet.tips");
            state.SetAsync(new[] { t.Id }, true).GetAwaiter().GetResult();
            Same(0, state.ResetByWindows().Count, "nothing to report at first");

            foreach (RegistryEntry entry in t.Registry) p.RegSet(entry.Path, entry.Name, RegKind.DWord, 1); // an update turns tips back on
            bool raised = false;
            state.Changed += ids => raised = true;
            state.RefreshAsync().GetAwaiter().GetResult();

            Check(raised, "coming back to the window notices the change");
            Same(t.Id, state.ResetByWindows().Single().Id, "and the home page can offer to turn it back on");
            state.SetAsync(new[] { t.Id }, true).GetAwaiter().GetResult();
            Same(0, state.ResetByWindows().Count, "which clears the notice");
        }

        private static void TestARefreshDoesNotForgetSlowAnswers()
        {
            MemoryPlatform p; FakeElevator e;
            AppState state = NewState(out p, out e);
            p.OnPath.Add("winget.exe");
            p.Runner = (exe, args) => new ProcessResult { Started = true, ExitCode = 1 };
            state.Load();
            TweakDef t = T("search.install-everything");
            Same(TweakState.Checking, state.StateOf(t), "unknown until someone looks");

            state.RequestChecks(new[] { t });
            Same(TweakState.Off, state.StateOf(t), "answered once its page is shown");
            int asked = p.Commands.Count;
            state.RefreshAsync().GetAwaiter().GetResult();
            Same(TweakState.Off, state.StateOf(t), "a quick refresh keeps that answer");
            state.RequestChecks(new[] { t });
            Same(asked, p.Commands.Count, "and winget is not asked again for nothing");
        }

        private static void TestTheHomeCountLeavesOutChoiceSectionsAndIrrelevantSettings()
        {
            MemoryPlatform p; FakeElevator e;
            AppState state = NewState(out p, out e);
            Same(18, state.RecommendedEverywhere().Count, "recommended settings on Windows 11");
            Check(state.RecommendedEverywhere().All(t => !Catalog.Module(t.Module).OptIn), "none from the 'your choice' sections");
            Same(24, state.Improvements().Count, "the one-click list adds the clean look to them");
            Check(Catalog.CleanLook.All(id => state.Improvements().Any(t => t.Id == id)), "every part of the clean look is in it");

            p.BuildNumber = 19045; // Windows 10
            state.Load();
            Check(state.RecommendedEverywhere().Count < 18, "settings that need Windows 11 are not counted on Windows 10");
            Check(state.RecommendedEverywhere().All(t => !state.IsNA(t)), "and none of the counted ones is irrelevant");
        }
    }
}

namespace OptiWin.Tests
{
    internal static partial class Tests
    {
        private static void TestTheCleanLookIsMadeOfSafeVisibleSettings()
        {
            foreach (string id in Catalog.CleanLook)
            {
                TweakDef t = T(id);
                Check(t.Kind == TweakKind.Registry || t.Kind == TweakKind.Custom, id + " installs and removes nothing");
                Check(t.Reversible, id + " can be undone");
                Check(!t.Admin || t.Kind == TweakKind.Registry, id + " can go through the administrator helper if it needs to");
                Check(!t.Advanced && t.Warning == null, id + " carries no warning");
            }
            Check(Catalog.CleanLook.Distinct().Count() == Catalog.CleanLook.Length, "no setting is listed twice");

            MemoryPlatform p; FakeElevator elevator;
            Operations ops = NewOperations(out p, out elevator);
            Outcome on = ops.TurnOn(Catalog.CleanLook);
            Check(on.Results.All(r => r.Ok), "the whole makeover turns on");
            Same(Catalog.CleanLook.Length, on.After.Applied.Count, "and is recorded in History");
            Check(ops.Undo(Catalog.CleanLook).Results.All(r => r.Ok) && ops.ReadAll(true).Applied.Count == 0, "and goes back in one step");
        }
    }
}

namespace OptiWin.Tests
{
    internal static partial class Tests
    {
        private static void TestDesktopIconsUseTheDesktopsOwnSwitch()
        {
            var p = new MemoryPlatform();
            var engine = new Engine(p, Catalog);
            TweakDef t = T("look.clean-desktop");

            Same(TweakState.Off, engine.GetStatus(t).State, "icons showing");
            Check(engine.Apply(new[] { t })[0].Ok && p.DesktopIcons == false, "hidden");
            Check(engine.Undo(new[] { t.Id })[0].Ok && p.DesktopIcons == true, "shown again on undo");

            p.DesktopIcons = false; // the person hid them already
            Same(TweakState.On, engine.GetStatus(t).State, "already hidden counts as done");

            p.DesktopIcons = true;
            engine.Apply(new[] { t });
            p.DesktopIcons = true; // the person showed them again from the desktop menu
            Check(engine.Undo(new[] { t.Id })[0].Ok && p.DesktopIcons == true, "undo does not hide them again by toggling blindly");

            var q = new MemoryPlatform { DesktopIcons = null };
            ChangeResult r = new Engine(q, Catalog).Apply(new[] { t })[0];
            Check(!r.Ok && r.Error.Contains("not available"), "no desktop: a clear message, nothing recorded");
        }
    }
}
