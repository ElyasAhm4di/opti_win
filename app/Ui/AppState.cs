using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using OptiWin.Core;

namespace OptiWin.Ui
{
    /// <summary>
    /// What the window knows right now: the state of every setting, what is in progress, what
    /// OptiWin changed. Lives on the UI thread; the slow work runs in the background and comes
    /// back here. Screens subscribe to Changed and repaint only what moved.
    /// </summary>
    internal sealed class AppState
    {
        public readonly Operations Ops;
        public Dictionary<string, TweakStatus> Status = new Dictionary<string, TweakStatus>();
        public Dictionary<string, AppliedRecord> Applied = new Dictionary<string, AppliedRecord>();

        public readonly HashSet<string> Busy = new HashSet<string>();
        public readonly Dictionary<string, bool> Optimistic = new Dictionary<string, bool>();
        public readonly Dictionary<string, string> Errors = new Dictionary<string, string>();
        public readonly HashSet<string> Expanded = new HashSet<string>();
        public readonly Dictionary<string, int> Stagger = new Dictionary<string, int>();

        // Settings changed since the last restart of the relevant kind. Turning one on and back
        // off cancels out, so the bar counts what is really waiting.
        private readonly Dictionary<RestartKind, HashSet<string>> _waiting = new Dictionary<RestartKind, HashSet<string>>
        {
            { RestartKind.Explorer, new HashSet<string>() },
            { RestartKind.SignIn, new HashSet<string>() },
            { RestartKind.Reboot, new HashSet<string>() },
            { RestartKind.Terminal, new HashSet<string>() },
        };

        public int PendingExplorer { get { return _waiting[RestartKind.Explorer].Count; } }
        public bool PendingSignIn { get { return _waiting[RestartKind.SignIn].Count > 0; } }
        public bool PendingReboot { get { return _waiting[RestartKind.Reboot].Count > 0; } }
        public bool PendingTerminal { get { return _waiting[RestartKind.Terminal].Count > 0; } }

        /// <summary>A newer version of OptiWin, and where to get it (null when this one is the latest).</summary>
        public string Newer;
        public string NewerUrl;

        /// <summary>Antivirus programs Windows reports as on. Read in the background after the window opens.</summary>
        public string[] Antivirus = new string[0];

        public async Task LoadAntivirusAsync()
        {
            string[] found;
            try { found = Inline ? Ops.Platform.ActiveAntivirus() : await Task.Run(() => Ops.Platform.ActiveAntivirus()); }
            catch (Exception) { found = new string[0]; }
            Antivirus = found ?? new string[0];
            Raise(new string[0]);
        }

        /// <summary>Screenshots and tests run everything inline, so each step is finished when it returns.</summary>
        public bool Inline;

        private readonly HashSet<string> _checksAsked = new HashSet<string>();
        private readonly Queue<string> _checkQueue = new Queue<string>();
        private bool _checking;

        /// <summary>Raised with the ids that changed (empty when it is the surroundings that changed).</summary>
        public event Action<ICollection<string>> Changed;

        public AppState(Operations ops) { Ops = ops; }

        public Catalog Catalog { get { return Ops.Catalog; } }
        public bool IsAdmin { get { return Ops.Platform.IsAdmin; } }
        public DateTime Now { get { return Ops.Platform.Now; } }

        public void Load()
        {
            Snapshot snapshot = Ops.ReadAll(true);
            Status = snapshot.Status;
            Applied = snapshot.Applied;
        }

        // ---- reading ------------------------------------------------------------------------

        public TweakState StateOf(TweakDef t)
        {
            TweakStatus s;
            return Status.TryGetValue(t.Id, out s) ? s.State : TweakState.Error;
        }

        public string ReasonOf(TweakDef t)
        {
            TweakStatus s;
            return Status.TryGetValue(t.Id, out s) ? s.Reason : null;
        }

        public bool IsOn(TweakDef t) { return StateOf(t) == TweakState.On; }
        public bool IsOff(TweakDef t) { return StateOf(t) == TweakState.Off; }
        public bool IsNA(TweakDef t) { return StateOf(t) == TweakState.NotApplicable; }
        public bool ByOptiWin(TweakDef t) { return Applied.ContainsKey(t.Id); }

        /// <summary>What the switch shows: the requested state while a change is in flight, else the real one.</summary>
        public bool ShownOn(TweakDef t)
        {
            bool wanted;
            return Optimistic.TryGetValue(t.Id, out wanted) ? wanted : IsOn(t);
        }

        /// <summary>Recommended settings of a section that concern this PC.</summary>
        public List<TweakDef> Recommended(ModuleDef m)
        {
            return m.Tweaks.Where(t => t.Recommended && !IsNA(t)).ToList();
        }

        /// <summary>Recommended settings counted on the home page (the "your choice" sections are left out).</summary>
        public List<TweakDef> RecommendedEverywhere()
        {
            return Catalog.Modules.Where(m => !m.OptIn).SelectMany(Recommended).ToList();
        }

        /// <summary>
        /// Everything the home page offers in one click: the recommended settings, plus the clean
        /// look (taskbar and desktop). Those concerning this PC, in catalogue order, without repeats.
        /// </summary>
        public List<TweakDef> Improvements()
        {
            var wanted = new HashSet<string>(RecommendedEverywhere().Select(t => t.Id).Concat(StartupLater().Select(t => t.Id)));
            return Catalog.Tweaks.Where(t => wanted.Contains(t.Id) && !IsNA(t)).ToList();
        }

        /// <summary>Startup apps that can start later: not hardware, security, sync or Windows itself.</summary>
        public List<TweakDef> StartupLater()
        {
            ModuleDef m = Catalog.Module(Startup.ModuleKey);
            return m == null ? new List<TweakDef>() : m.Tweaks.Where(t => t.Section == Startup.Later && !IsNA(t)).ToList();
        }

        /// <summary>Startup apps that currently start with Windows.</summary>
        public int StartingWithWindows()
        {
            ModuleDef m = Catalog.Module(Startup.ModuleKey);
            return m == null ? 0 : m.Tweaks.Count(t => t.Inverted && !IsNA(t) && !ShownOn(t));
        }

        /// <summary>Settings OptiWin turned on that Windows has since put back (typically after an update).</summary>
        public List<TweakDef> ResetByWindows()
        {
            return Catalog.Tweaks.Where(t => ByOptiWin(t) && IsOff(t) && t.Reversible &&
                t.Kind != TweakKind.Winget && t.Kind != TweakKind.Appx && !Busy.Contains(t.Id)).ToList();
        }

        // ---- changing -----------------------------------------------------------------------

        public async Task<Outcome> SetAsync(IList<string> requested, bool on)
        {
            List<string> ids = requested.Where(id => !Busy.Contains(id)).Distinct().ToList();
            if (ids.Count == 0) return null;
            foreach (string id in ids)
            {
                Busy.Add(id);
                Optimistic[id] = on;
                Errors.Remove(id);
            }
            Raise(ids);

            Outcome outcome = null;
            string failure = null;
            try
            {
                outcome = Inline
                    ? (on ? Ops.TurnOn(ids) : Ops.Undo(ids))
                    : await Task.Run(() => on ? Ops.TurnOn(ids) : Ops.Undo(ids));
            }
            catch (Exception error)
            {
                failure = error.Message;
            }

            foreach (string id in ids)
            {
                Busy.Remove(id);
                Optimistic.Remove(id);
            }

            if (outcome == null)
            {
                foreach (string id in ids) Errors[id] = failure ?? "The setting could not be changed.";
                Raise(ids);
                return null;
            }

            foreach (var pair in outcome.After.Status) Status[pair.Key] = pair.Value;
            Applied = outcome.After.Applied;
            foreach (ChangeResult r in outcome.Results)
                if (!r.Ok) Errors[r.Id] = r.Error ?? "The setting could not be changed.";
            foreach (string id in outcome.Changed)
            {
                TweakDef t = Catalog.Find(id);
                HashSet<string> set;
                if (t != null && _waiting.TryGetValue(t.Restart, out set) && !set.Add(id)) set.Remove(id);
            }
            Raise(ids);
            return outcome;
        }

        public async Task RestartExplorerAsync()
        {
            if (Inline) Ops.RestartExplorer();
            else await Task.Run(() => Ops.RestartExplorer());
            _waiting[RestartKind.Explorer].Clear();
            Raise(new string[0]);
        }

        /// <summary>Slow checks (winget) run one at a time, only for settings a screen is showing.</summary>
        public void RequestChecks(IEnumerable<TweakDef> tweaks)
        {
            foreach (TweakDef t in tweaks)
                if (StateOf(t) == TweakState.Checking && _checksAsked.Add(t.Id)) _checkQueue.Enqueue(t.Id);
            PumpChecks();
        }

        private async void PumpChecks()
        {
            if (_checking) return;
            _checking = true;
            try
            {
                while (_checkQueue.Count > 0)
                {
                    string id = _checkQueue.Dequeue();
                    TweakStatus status;
                    try { status = Inline ? Ops.Check(id) : await Task.Run(() => Ops.Check(id)); }
                    catch (Exception error) { status = new TweakStatus(TweakState.Error, error.Message); }
                    Status[id] = status;
                    Raise(new[] { id });
                }
            }
            finally { _checking = false; }
        }

        /// <summary>Re-reads everything quickly, e.g. when the window comes back to the front.</summary>
        public async Task RefreshAsync()
        {
            if (Busy.Count > 0) return;
            Snapshot snapshot = Inline ? Ops.ReadAll(true) : await Task.Run(() => Ops.ReadAll(true));
            if (Busy.Count > 0) return;

            var changed = new List<string>();
            foreach (var pair in snapshot.Status)
            {
                TweakStatus old;
                bool known = Status.TryGetValue(pair.Key, out old);
                // A quick read cannot answer the slow checks: keep the answer we already have.
                if (pair.Value.State == TweakState.Checking && known && old.State != TweakState.Checking) continue;
                if (!known || old.State != pair.Value.State || old.Reason != pair.Value.Reason)
                {
                    Status[pair.Key] = pair.Value;
                    changed.Add(pair.Key);
                }
            }
            bool historyChanged = snapshot.Applied.Count != Applied.Count || snapshot.Applied.Keys.Any(k => !Applied.ContainsKey(k));
            Applied = snapshot.Applied;
            if (changed.Count > 0 || historyChanged) Raise(changed);
        }

        public void Raise(ICollection<string> ids)
        {
            Action<ICollection<string>> handler = Changed;
            if (handler != null) handler(ids);
        }
    }
}
