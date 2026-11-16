using System;
using System.Collections.Generic;
using System.Linq;

namespace OptiWin.Core
{
    /// <summary>Runs part of the work with administrator rights. Returns an error message, or null.</summary>
    public interface IElevator
    {
        string Run(string action, IList<string> ids);
    }

    /// <summary>The state of every setting at one moment.</summary>
    public sealed class Snapshot
    {
        public Dictionary<string, TweakStatus> Status = new Dictionary<string, TweakStatus>(StringComparer.Ordinal);
        public Dictionary<string, AppliedRecord> Applied = new Dictionary<string, AppliedRecord>(StringComparer.Ordinal);
    }

    /// <summary>What a change did: per-setting results, their fresh state, and what needs a restart.</summary>
    public sealed class Outcome
    {
        public List<ChangeResult> Results = new List<ChangeResult>();
        public Snapshot After = new Snapshot();
        public int ExplorerChanges;
        public bool NeedsSignIn;
        public bool NeedsReboot;
    }

    /// <summary>
    /// The operations the interface performs, independent of any window. Settings that need
    /// administrator rights are handed to the elevator, in one batch, so Windows asks once.
    /// </summary>
    public sealed class Operations
    {
        private readonly Engine _engine;
        private readonly IElevator _elevator;
        private readonly object _gate = new object();

        public Operations(Engine engine, IElevator elevator)
        {
            _engine = engine;
            _elevator = elevator;
        }

        public Engine Engine { get { return _engine; } }
        public Catalog Catalog { get { return _engine.Catalog; } }
        public IPlatform Platform { get { return _engine.Platform; } }

        public Snapshot ReadAll(bool skipSlow)
        {
            lock (_gate)
            {
                var snapshot = new Snapshot { Applied = _engine.LoadState() };
                foreach (TweakDef t in Catalog.Tweaks) snapshot.Status[t.Id] = _engine.GetStatus(t, skipSlow);
                return snapshot;
            }
        }

        public TweakStatus Check(string id)
        {
            lock (_gate)
            {
                TweakDef t = Catalog.Find(id);
                return t == null ? new TweakStatus(TweakState.Error, "Unknown setting.") : _engine.GetStatus(t);
            }
        }

        public Outcome TurnOn(IList<string> ids)
        {
            lock (_gate)
            {
                var outcome = new Outcome();
                var byId = new Dictionary<string, ChangeResult>(StringComparer.Ordinal);
                var direct = new List<TweakDef>();
                var elevated = new List<TweakDef>();
                List<TweakDef> wanted = Known(ids);

                foreach (TweakDef t in wanted)
                {
                    TweakStatus status = _engine.GetStatus(t);
                    if (status.State == TweakState.On) byId[t.Id] = new ChangeResult(t.Id, true);
                    else if (status.State == TweakState.NotApplicable || status.State == TweakState.Error)
                        byId[t.Id] = new ChangeResult(t.Id, false, "This setting cannot be turned on here: " + status.Reason + ".");
                    else if (t.Admin && !Platform.IsAdmin) elevated.Add(t);
                    else direct.Add(t);
                }

                foreach (ChangeResult r in _engine.Apply(direct))
                {
                    byId[r.Id] = r;
                    if (r.Ok) NoteRestart(outcome, Catalog.Find(r.Id));
                }

                if (elevated.Count > 0)
                {
                    string failure = _elevator.Run("apply", elevated.Select(t => t.Id).ToList());
                    foreach (TweakDef t in elevated)
                    {
                        bool ok = failure == null && _engine.GetStatus(t).State == TweakState.On;
                        byId[t.Id] = new ChangeResult(t.Id, ok, ok ? null : failure ?? "Windows did not accept this change.");
                        if (ok) NoteRestart(outcome, t);
                    }
                }

                Finish(outcome, wanted, byId);
                return outcome;
            }
        }

        public Outcome Undo(IList<string> ids)
        {
            lock (_gate)
            {
                var outcome = new Outcome();
                var byId = new Dictionary<string, ChangeResult>(StringComparer.Ordinal);
                var direct = new List<TweakDef>();
                var elevated = new List<TweakDef>();
                List<TweakDef> wanted = Known(ids);
                Dictionary<string, AppliedRecord> state = _engine.LoadState();

                foreach (TweakDef t in wanted)
                {
                    if (!state.ContainsKey(t.Id)) byId[t.Id] = new ChangeResult(t.Id, true);
                    else if (t.Admin && !Platform.IsAdmin) elevated.Add(t);
                    else direct.Add(t);
                }

                foreach (ChangeResult r in _engine.Undo(direct.Select(t => t.Id)))
                {
                    byId[r.Id] = r;
                    TweakDef t = Catalog.Find(r.Id);
                    if (r.Ok && t.Reversible) NoteRestart(outcome, t);
                }

                if (elevated.Count > 0)
                {
                    string failure = _elevator.Run("undo", elevated.Select(t => t.Id).ToList());
                    Dictionary<string, AppliedRecord> after = _engine.LoadState();
                    foreach (TweakDef t in elevated)
                    {
                        bool ok = failure == null && !after.ContainsKey(t.Id);
                        byId[t.Id] = new ChangeResult(t.Id, ok, ok ? null : failure ?? "The change could not be undone.");
                        if (ok) NoteRestart(outcome, t);
                    }
                }

                Finish(outcome, wanted, byId);
                return outcome;
            }
        }

        public void RestartExplorer()
        {
            lock (_gate) Platform.RestartExplorer();
        }

        private List<TweakDef> Known(IEnumerable<string> ids)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var list = new List<TweakDef>();
            foreach (string id in ids)
            {
                TweakDef t = Catalog.Find(id);
                if (t != null && seen.Add(id)) list.Add(t);
            }
            return list;
        }

        private void Finish(Outcome outcome, List<TweakDef> wanted, Dictionary<string, ChangeResult> byId)
        {
            outcome.After.Applied = _engine.LoadState();
            foreach (TweakDef t in wanted)
            {
                ChangeResult r;
                outcome.Results.Add(byId.TryGetValue(t.Id, out r) ? r : new ChangeResult(t.Id, false, "The setting could not be changed."));
                outcome.After.Status[t.Id] = _engine.GetStatus(t);
            }
        }

        private static void NoteRestart(Outcome outcome, TweakDef t)
        {
            switch (t.Restart)
            {
                case RestartKind.Explorer: outcome.ExplorerChanges++; break;
                case RestartKind.SignIn: outcome.NeedsSignIn = true; break;
                case RestartKind.Reboot: outcome.NeedsReboot = true; break;
            }
        }
    }
}
