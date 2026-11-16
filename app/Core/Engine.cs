using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace OptiWin.Core
{
    public enum TweakState
    {
        /// <summary>The setting is in place (by OptiWin or already before it).</summary>
        On,
        Off,
        /// <summary>It does not concern this PC; Reason says why.</summary>
        NotApplicable,
        /// <summary>The check itself failed; Reason holds the message.</summary>
        Error,
        /// <summary>A slow check (winget) that has not run yet.</summary>
        Checking,
    }

    public sealed class TweakStatus
    {
        public TweakState State;
        public string Reason;

        public TweakStatus(TweakState state, string reason = null) { State = state; Reason = reason; }
    }

    public sealed class ChangeResult
    {
        public string Id;
        public bool Ok;
        public string Error;

        public ChangeResult(string id, bool ok, string error = null) { Id = id; Ok = ok; Error = error; }
    }

    /// <summary>What OptiWin remembers about a setting it changed: when, and what was there before.</summary>
    public sealed class AppliedRecord
    {
        public DateTime AppliedAt;
        public long Order;
        public Dictionary<string, object> Backup;
    }

    /// <summary>
    /// Reads, turns on and undoes settings. Before a setting is changed for the first time, its
    /// original state is saved to disk; that record is never overwritten, so Undo always returns
    /// to what Windows had before OptiWin, however many times the setting was toggled since.
    /// </summary>
    public sealed class Engine
    {
        public const string ListAppsCommand = "Get-AppxPackage | ForEach-Object { $_.Name }";

        /// <summary>How long the list of installed Store apps is reused before asking Windows again.</summary>
        public int AppListLifetimeMs = 10000;

        private HashSet<string> _apps;
        private int _appsAt;

        private readonly IPlatform _p;
        private readonly Catalog _catalog;

        public Engine(IPlatform platform, Catalog catalog)
        {
            _p = platform;
            _catalog = catalog;
        }

        public IPlatform Platform { get { return _p; } }
        public Catalog Catalog { get { return _catalog; } }

        // ---- status -------------------------------------------------------------------------

        public TweakStatus GetStatus(TweakDef t, bool skipSlow = false)
        {
            if (t.MinBuild > 0 && _p.Build < t.MinBuild)
            {
                bool needs11 = _p.Build < 22000 && t.MinBuild >= 22000;
                return new TweakStatus(TweakState.NotApplicable, needs11 ? "Needs Windows 11" : "Needs a newer version of Windows");
            }
            if (t.Kind == TweakKind.Winget && _p.FindOnPath("winget.exe") == null)
                return new TweakStatus(TweakState.NotApplicable, "winget is missing: install \"App Installer\" from the Microsoft Store");

            try
            {
                string reason = Handlers.Precondition(_p, t);
                if (reason != null) return new TweakStatus(TweakState.NotApplicable, reason);
                if (skipSlow && (t.Kind == TweakKind.Winget || t.Kind == TweakKind.Appx)) return new TweakStatus(TweakState.Checking);
                bool on = IsOn(t) || Handlers.Satisfied(_p, t);
                return new TweakStatus(on ? TweakState.On : TweakState.Off);
            }
            catch (Exception error)
            {
                return new TweakStatus(TweakState.Error, error.Message);
            }
        }

        private bool IsOn(TweakDef t)
        {
            switch (t.Kind)
            {
                case TweakKind.Registry:
                    foreach (RegistryEntry e in t.Registry) if (!Matches(e)) return false;
                    return true;
                case TweakKind.Winget:
                    return _p.Run("winget.exe", "list --id " + t.PackageId + " --exact --accept-source-agreements --disable-interactivity", 60000).ExitCode == 0;
                case TweakKind.Appx:
                    return !AppxInstalled(t.PackageName);
                default:
                    return Handlers.Get(t.Handler).IsOn(_p, t);
            }
        }

        private bool Matches(RegistryEntry e)
        {
            RegValue current = _p.RegGet(e.Path, e.Name);
            if (current == null || current.Kind != e.Kind) return false;
            if (e.Kind == RegKind.DWord) return Convert.ToInt64(current.Value) == Convert.ToInt64(e.Value);
            return string.Equals(Convert.ToString(current.Value), Convert.ToString(e.Value), StringComparison.Ordinal);
        }

        /// <summary>
        /// Whether a Store app is installed for this user. Windows is the only reliable source, so
        /// it is asked (once for all apps, then remembered for a few seconds).
        /// </summary>
        public bool AppxInstalled(string packageName)
        {
            if (_apps == null || unchecked(Environment.TickCount - _appsAt) >= AppListLifetimeMs)
            {
                ProcessResult r = _p.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"" + ListAppsCommand + "\"", 120000);
                if (!r.Started || r.ExitCode != 0) throw new InvalidOperationException("Windows could not list the installed apps.");
                _apps = new HashSet<string>(r.Output.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0), StringComparer.OrdinalIgnoreCase);
                _appsAt = Environment.TickCount;
            }
            return _apps.Contains(packageName);
        }

        // ---- saved original state -----------------------------------------------------------

        private string StateFile { get { return Path.Combine(_p.StateDirectory, "state.json"); } }

        public Dictionary<string, AppliedRecord> LoadState()
        {
            var result = new Dictionary<string, AppliedRecord>(StringComparer.Ordinal);
            string text = _p.ReadFile(StateFile);
            if (string.IsNullOrWhiteSpace(text)) return result;
            Dictionary<string, object> root;
            try { root = Json.ParseObject(text); }
            catch (FormatException)
            {
                // A damaged file must not stop the app. It is kept aside, not thrown away.
                try { _p.WriteFile(Path.Combine(_p.StateDirectory, "state.damaged.json"), text, false); } catch (Exception) { }
                return result;
            }
            foreach (var pair in root)
            {
                var o = pair.Value as Dictionary<string, object>;
                if (o == null) continue;
                DateTime at;
                DateTime.TryParseExact(Json.Str(o, "appliedAt", ""), "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out at);
                result[pair.Key] = new AppliedRecord
                {
                    AppliedAt = at,
                    Order = Json.Long(o, "order"),
                    Backup = Json.Obj(o, "backup") ?? new Dictionary<string, object>(),
                };
            }
            return result;
        }

        private void SaveState(Dictionary<string, AppliedRecord> state)
        {
            var root = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var pair in state.OrderBy(x => x.Value.Order))
            {
                root[pair.Key] = new Dictionary<string, object>
                {
                    { "appliedAt", pair.Value.AppliedAt.ToString("s", CultureInfo.InvariantCulture) },
                    { "order", pair.Value.Order },
                    { "backup", pair.Value.Backup },
                };
            }
            _p.WriteFile(StateFile, Json.Write(root), false);
        }

        // ---- turning on ---------------------------------------------------------------------

        public List<ChangeResult> Apply(IEnumerable<TweakDef> tweaks)
        {
            var results = new List<ChangeResult>();
            Dictionary<string, AppliedRecord> state = LoadState();
            long order = state.Count == 0 ? 0 : state.Values.Max(r => r.Order);

            foreach (TweakDef t in tweaks)
            {
                bool created = false;
                try
                {
                    if (!state.ContainsKey(t.Id))
                    {
                        state[t.Id] = new AppliedRecord { AppliedAt = _p.Now, Order = ++order, Backup = Backup(t) };
                        SaveState(state);
                        created = true;
                    }
                    ApplyOne(t);
                    results.Add(new ChangeResult(t.Id, true));
                }
                catch (Exception error)
                {
                    if (created)
                    {
                        // Leave nothing half done: put back what was touched and forget the record.
                        if (t.Kind == TweakKind.Registry) { try { UndoOne(t, state[t.Id].Backup); } catch (Exception) { } }
                        state.Remove(t.Id);
                        try { SaveState(state); } catch (Exception) { }
                    }
                    results.Add(new ChangeResult(t.Id, false, Friendly(error)));
                }
            }
            return results;
        }

        private Dictionary<string, object> Backup(TweakDef t)
        {
            switch (t.Kind)
            {
                case TweakKind.Registry:
                    var entries = new List<object>();
                    foreach (RegistryEntry e in t.Registry)
                    {
                        RegValue current = _p.RegGet(e.Path, e.Name);
                        var entry = new Dictionary<string, object>
                        {
                            { "path", e.Path },
                            { "name", e.Name },
                            { "existed", current != null },
                            { "createdRoot", MissingRoot(e.Path) },
                        };
                        if (current != null)
                        {
                            entry["kind"] = current.Kind.ToString();
                            entry["value"] = Encode(current);
                        }
                        entries.Add(entry);
                    }
                    return new Dictionary<string, object> { { "entries", entries } };
                case TweakKind.Winget:
                    return new Dictionary<string, object> { { "installed", IsOn(t) } };
                case TweakKind.Appx:
                    return new Dictionary<string, object> { { "installed", AppxInstalled(t.PackageName) } };
                default:
                    return Handlers.Get(t.Handler).Backup(_p, t);
            }
        }

        private void ApplyOne(TweakDef t)
        {
            switch (t.Kind)
            {
                case TweakKind.Registry:
                    foreach (RegistryEntry e in t.Registry) _p.RegSet(e.Path, e.Name, e.Kind, e.Value);
                    break;
                case TweakKind.Winget:
                    Require(_p.Run("winget.exe", "install --id " + t.PackageId + " --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", 900000), "The installation");
                    break;
                case TweakKind.Appx:
                    Require(_p.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"Get-AppxPackage -Name '" + t.PackageName + "' | Remove-AppxPackage\"", 180000), "The uninstall");
                    _apps = null;
                    if (AppxInstalled(t.PackageName)) throw new InvalidOperationException("Windows did not remove the app.");
                    break;
                default:
                    Handlers.Get(t.Handler).Apply(_p, t);
                    break;
            }
        }

        private static void Require(ProcessResult r, string what)
        {
            if (!r.Started) throw new InvalidOperationException(what + " could not start. " + r.Output.Trim());
            if (r.ExitCode != 0)
            {
                string last = r.Output.Trim().Split('\n').LastOrDefault() ?? "";
                throw new InvalidOperationException(what + " failed (code " + r.ExitCode + "). " + last.Trim());
            }
        }

        // ---- undoing ------------------------------------------------------------------------

        public List<ChangeResult> Undo(IEnumerable<string> ids)
        {
            var results = new List<ChangeResult>();
            Dictionary<string, AppliedRecord> state = LoadState();
            var known = ids.Where(id => state.ContainsKey(id) && _catalog.Find(id) != null)
                .OrderByDescending(id => state[id].Order).ToList();

            foreach (string id in known)
            {
                try
                {
                    UndoOne(_catalog.Find(id), state[id].Backup);
                    state.Remove(id);
                    SaveState(state);
                    results.Add(new ChangeResult(id, true));
                }
                catch (Exception error)
                {
                    results.Add(new ChangeResult(id, false, Friendly(error)));
                }
            }
            return results;
        }

        private void UndoOne(TweakDef t, Dictionary<string, object> backup)
        {
            switch (t.Kind)
            {
                case TweakKind.Registry:
                    List<object> entries = Json.List(backup, "entries");
                    for (int i = entries.Count - 1; i >= 0; i--)
                    {
                        var e = entries[i] as Dictionary<string, object>;
                        if (e == null) continue;
                        string path = Json.Str(e, "path");
                        string name = Json.Str(e, "name", "");
                        if (Json.Bool(e, "existed"))
                        {
                            RegKind kind;
                            if (!Enum.TryParse(Json.Str(e, "kind", ""), out kind)) continue;
                            object value;
                            e.TryGetValue("value", out value);
                            _p.RegSet(path, name, kind, Decode(kind, value));
                        }
                        else
                        {
                            _p.RegDeleteValue(path, name);
                        }
                        RemoveEmptyKeys(path, Json.Str(e, "createdRoot"));
                    }
                    break;
                case TweakKind.Winget:
                    if (!Json.Bool(backup, "installed"))
                        Require(_p.Run("winget.exe", "uninstall --id " + t.PackageId + " --exact --silent --disable-interactivity", 600000), "The uninstall");
                    break;
                case TweakKind.Appx:
                    break; // Reinstalled from the Microsoft Store; nothing to do here.
                default:
                    Handlers.Get(t.Handler).Undo(_p, t, backup);
                    break;
            }
        }

        // ---- registry helpers ---------------------------------------------------------------

        /// <summary>The first key on the path that does not exist yet (the one OptiWin will create), or null.</summary>
        private string MissingRoot(string path)
        {
            string[] parts = path.Split('\\');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                current += "\\" + parts[i];
                if (!_p.RegKeyExists(current)) return current;
            }
            return null;
        }

        /// <summary>Removes the empty keys OptiWin created, from path up to and including stopAt.</summary>
        private void RemoveEmptyKeys(string path, string stopAt)
        {
            if (string.IsNullOrEmpty(stopAt) || !path.StartsWith(stopAt, StringComparison.OrdinalIgnoreCase)) return;
            string current = path;
            while (current != null && current.Length >= stopAt.Length)
            {
                if (_p.RegKeyExists(current))
                {
                    if (!_p.RegKeyIsEmpty(current)) return;
                    _p.RegDeleteKey(current);
                }
                if (current.Length == stopAt.Length) return;
                current = RegPath.Parent(current);
            }
        }

        private static object Encode(RegValue v)
        {
            switch (v.Kind)
            {
                case RegKind.DWord:
                case RegKind.QWord: return Convert.ToInt64(v.Value);
                case RegKind.MultiString: return new List<object>((string[])v.Value);
                case RegKind.Binary: return Convert.ToBase64String((byte[])v.Value);
                default: return Convert.ToString(v.Value) ?? "";
            }
        }

        private static object Decode(RegKind kind, object value)
        {
            switch (kind)
            {
                case RegKind.DWord:
                case RegKind.QWord: return Convert.ToInt64(value);
                case RegKind.MultiString:
                    var list = value as List<object> ?? new List<object>();
                    return list.Select(x => Convert.ToString(x)).ToArray();
                case RegKind.Binary: return Convert.FromBase64String(Convert.ToString(value) ?? "");
                default: return Convert.ToString(value) ?? "";
            }
        }

        private static string Friendly(Exception error)
        {
            if (error is UnauthorizedAccessException || error is System.Security.SecurityException)
                return "Windows refused access. This setting needs administrator permission.";
            return error.Message;
        }
    }
}
