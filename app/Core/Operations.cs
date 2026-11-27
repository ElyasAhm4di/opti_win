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

    /// <summary>What a change did: per-setting results, their fresh state, and what changed.</summary>
    public sealed class Outcome
    {
        public List<ChangeResult> Results = new List<ChangeResult>();
        public Snapshot After = new Snapshot();

        /// <summary>The settings whose state really changed (some need a restart to show).</summary>
        public List<string> Changed = new List<string>();
    }

    /// <summary>
    /// The operations the interface performs, independent of any window. Settings that need
    /// administrator rights are handed to the elevator, in one batch, so Windows asks once.
    /// Settings of the same group exclude each other: turning one on first undoes the other.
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
                List<TweakDef> asked = Known(ids);
                // One setting per group: if several of the same group are asked, the last one wins.
                List<TweakDef> wanted = asked.Where((t, i) => t.Group == null || !asked.Skip(i + 1).Any(o => o.Group == t.Group)).ToList();
                var touched = new List<TweakDef>(wanted);

                // A setting of the same group that OptiWin turned on before is undone first: the
                // new one then records what Windows had originally, not what OptiWin had put there.
                Dictionary<string, AppliedRecord> state = _engine.LoadState();
                List<string> displaced = Catalog.Tweaks
                    .Where(o => o.Group != null && state.ContainsKey(o.Id) && wanted.Any(t => t.Group == o.Group && t.Id != o.Id))
                    .Select(o => o.Id).ToList();
                if (displaced.Count > 0)
                {
                    var ignored = new Dictionary<string, ChangeResult>(StringComparer.Ordinal);
                    UndoInto(outcome, displaced, ignored);
                    touched.AddRange(displaced.Select(Catalog.Find));
                }

                var direct = new List<TweakDef>();
                var elevated = new List<TweakDef>();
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
                    if (r.Ok) outcome.Changed.Add(r.Id);
                }

                if (elevated.Count > 0)
                {
                    string failure = _elevator.Run("apply", elevated.Select(t => t.Id).ToList());
                    foreach (TweakDef t in elevated)
                    {
                        bool ok = failure == null && _engine.GetStatus(t).State == TweakState.On;
                        byId[t.Id] = new ChangeResult(t.Id, ok, ok ? null : failure ?? "Windows did not accept this change.");
                        if (ok) outcome.Changed.Add(t.Id);
                    }
                }

                Finish(outcome, asked, byId, touched);
                return outcome;
            }
        }

        public Outcome Undo(IList<string> ids)
        {
            lock (_gate)
            {
                var outcome = new Outcome();
                var byId = new Dictionary<string, ChangeResult>(StringComparer.Ordinal);
                List<TweakDef> wanted = Known(ids);
                UndoInto(outcome, wanted.Select(t => t.Id).ToList(), byId);
                Finish(outcome, wanted, byId, wanted);
                return outcome;
            }
        }

        public void RestartExplorer()
        {
            lock (_gate) Platform.RestartExplorer();
        }

        private void UndoInto(Outcome outcome, IList<string> ids, Dictionary<string, ChangeResult> byId)
        {
            var direct = new List<TweakDef>();
            var elevated = new List<TweakDef>();
            Dictionary<string, AppliedRecord> state = _engine.LoadState();

            foreach (TweakDef t in Known(ids))
            {
                if (!state.ContainsKey(t.Id)) byId[t.Id] = new ChangeResult(t.Id, true);
                else if (t.Admin && !Platform.IsAdmin) elevated.Add(t);
                else direct.Add(t);
            }

            foreach (ChangeResult r in _engine.Undo(direct.Select(t => t.Id)))
            {
                byId[r.Id] = r;
                TweakDef t = Catalog.Find(r.Id);
                if (r.Ok && t.Reversible) outcome.Changed.Add(t.Id);
            }

            if (elevated.Count > 0)
            {
                string failure = _elevator.Run("undo", elevated.Select(t => t.Id).ToList());
                Dictionary<string, AppliedRecord> after = _engine.LoadState();
                foreach (TweakDef t in elevated)
                {
                    bool ok = failure == null && !after.ContainsKey(t.Id);
                    byId[t.Id] = new ChangeResult(t.Id, ok, ok ? null : failure ?? "The change could not be undone.");
                    if (ok) outcome.Changed.Add(t.Id);
                }
            }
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

        private void Finish(Outcome outcome, List<TweakDef> asked, Dictionary<string, ChangeResult> byId, List<TweakDef> touched)
        {
            outcome.After.Applied = _engine.LoadState();
            foreach (TweakDef t in asked)
            {
                ChangeResult r;
                if (!byId.TryGetValue(t.Id, out r))
                    r = t.Group != null ? new ChangeResult(t.Id, true) : new ChangeResult(t.Id, false, "The setting could not be changed.");
                outcome.Results.Add(r);
            }
            foreach (TweakDef t in touched.Concat(asked).Distinct())
                outcome.After.Status[t.Id] = _engine.GetStatus(t);

            // Installing something (Git, Windows Terminal) can make other settings possible: those
            // that depend on what is on the PC are read again (quick checks only).
            foreach (TweakDef t in Catalog.Tweaks.Where(x => x.Precondition != null && !outcome.After.Status.ContainsKey(x.Id)))
            {
                TweakStatus status = _engine.GetStatus(t, true);
                if (status.State != TweakState.Checking) outcome.After.Status[t.Id] = status;
            }
        }
    }
}
