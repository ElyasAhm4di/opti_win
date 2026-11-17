using System;
using System.Collections.Generic;
using System.IO;

namespace OptiWin.Core
{
    /// <summary>The block OptiWin adds to a PowerShell profile, and the text surgery to add or remove it.</summary>
    public static class ProfileBlock
    {
        public const string Begin = "# >>> OptiWin >>>";
        public const string End = "# <<< OptiWin <<<";

        // Plain ASCII on purpose: a profile must read correctly whatever its encoding.
        private const string Body = @"# Managed by OptiWin. To remove it, use History in OptiWin.

# UTF-8 for external programs (correct accents in git, python, node...).
try {
    $__owUtf8 = New-Object System.Text.UTF8Encoding $false
    [Console]::OutputEncoding = $__owUtf8
    $OutputEncoding = $__owUtf8
} catch { }
Remove-Variable -Name __owUtf8 -ErrorAction SilentlyContinue

# Windows PowerShell 5.1: write files as UTF-8 instead of UTF-16/ANSI, and use the real curl/wget.
if ($PSVersionTable.PSVersion.Major -lt 6) {
    $PSDefaultParameterValues['Out-File:Encoding'] = 'utf8'
    $PSDefaultParameterValues['Set-Content:Encoding'] = 'utf8'
    $PSDefaultParameterValues['Add-Content:Encoding'] = 'utf8'
    Remove-Item -Path Alias:curl, Alias:wget -Force -ErrorAction SilentlyContinue
}

# Typing: completion menu on Tab, history search with the arrow keys,
# greyed-out suggestions from history (PSReadLine 2.1+).
$__owPsrl = Get-Module -Name PSReadLine | Select-Object -First 1
if ($__owPsrl) {
    Set-PSReadLineKeyHandler -Key Tab -Function MenuComplete
    Set-PSReadLineKeyHandler -Key UpArrow -Function HistorySearchBackward
    Set-PSReadLineKeyHandler -Key DownArrow -Function HistorySearchForward
    if ($__owPsrl.Version -ge [version]'2.1.0') {
        try { Set-PSReadLineOption -PredictionSource History -ErrorAction Stop } catch { }
    }
}
Remove-Variable -Name __owPsrl -ErrorAction SilentlyContinue

# Reload PATH after installing something, without reopening the terminal.
function Update-SessionPath {
    $machine = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $user = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = (@($machine, $user) | Where-Object { $_ }) -join ';'
    Write-Host 'PATH reloaded.'
}

# A ""which"" for Windows.
if (-not (Get-Command -Name which -ErrorAction SilentlyContinue)) {
    function which([string]$Name) { (Get-Command -Name $Name -ErrorAction Stop).Source }
}";

        public static string Text
        {
            get { return Begin + "\r\n" + Body.Replace("\r\n", "\n").Replace("\n", "\r\n").Trim() + "\r\n" + End; }
        }

        public static string AddTo(string profile, string block)
        {
            profile = profile ?? "";
            int begin = profile.IndexOf(Begin, StringComparison.Ordinal);
            if (begin >= 0)
            {
                int end = profile.IndexOf(End, begin, StringComparison.Ordinal);
                if (end >= 0) return profile.Substring(0, begin) + block + profile.Substring(end + End.Length);
            }
            if (profile.Length == 0) return block + "\r\n";
            return profile + (profile.EndsWith("\n", StringComparison.Ordinal) ? "\r\n" : "\r\n\r\n") + block + "\r\n";
        }

        public static string RemoveFrom(string profile)
        {
            if (profile == null) return "";
            int begin = profile.IndexOf(Begin, StringComparison.Ordinal);
            if (begin < 0) return profile;
            int end = profile.IndexOf(End, begin, StringComparison.Ordinal);
            if (end < 0) return profile;
            end += End.Length;
            if (string.CompareOrdinal(profile, end, "\r\n", 0, 2) == 0) end += 2;
            else if (end < profile.Length && profile[end] == '\n') end += 1;
            return profile.Substring(0, begin) + profile.Substring(end);
        }
    }

    /// <summary>A setting that is more than registry values.</summary>
    internal interface IHandler
    {
        bool IsOn(IPlatform p, TweakDef t);
        Dictionary<string, object> Backup(IPlatform p, TweakDef t);
        void Apply(IPlatform p, TweakDef t);
        void Undo(IPlatform p, TweakDef t, Dictionary<string, object> backup);
    }

    /// <summary>The behaviours named in data/*.json: "handler", "precondition" and "satisfied".</summary>
    public static class Handlers
    {
        private static readonly Dictionary<string, IHandler> All = new Dictionary<string, IHandler>
        {
            { "powershell-profile", new PowerShellProfile() },
            { "python-alias", new PythonAlias() },
            { "git-long-paths", new GitLongPaths() },
            { "desktop-icons", new DesktopIcons() },
        };

        private static readonly Dictionary<string, Func<IPlatform, TweakDef, string>> Preconditions =
            new Dictionary<string, Func<IPlatform, TweakDef, string>>
        {
            { "windows-terminal", (p, t) => p.FindOnPath("wt.exe") == null ? "Windows Terminal is not installed" : null },
            { "git", (p, t) => p.FindOnPath("git.exe") == null ? "Git is not installed" : null },
            { "python-store-absent", (p, t) =>
                p.Directories(PythonAlias.Folder(p), "PythonSoftwareFoundation.Python*").Length > 0
                    ? "Python comes from the Microsoft Store, so these shortcuts are the right ones" : null },
            { "accessibility-off", (p, t) =>
                {
                    foreach (RegistryEntry e in t.Registry)
                    {
                        RegValue current = p.RegGet(e.Path, e.Name);
                        long flags;
                        if (current != null && long.TryParse(Convert.ToString(current.Value), out flags) && (flags & 1) == 1)
                            return "A keyboard accessibility feature is in use on this PC, so OptiWin leaves it alone";
                    }
                    return null;
                } },
        };

        private static readonly Dictionary<string, Func<IPlatform, TweakDef, bool>> SatisfiedChecks =
            new Dictionary<string, Func<IPlatform, TweakDef, bool>>
        {
            // Since Windows 11 22H2, "Let Windows decide" already picks Windows Terminal.
            { "terminal-auto", (p, t) =>
                {
                    if (p.Build < 22621) return false;
                    RegValue v = p.RegGet(@"HKCU\Console\%%Startup", "DelegationTerminal");
                    return v == null || Convert.ToString(v.Value) == "{00000000-0000-0000-0000-000000000000}";
                } },
        };

        public static bool Exists(string name) { return name != null && All.ContainsKey(name); }
        public static bool PreconditionExists(string name) { return name != null && Preconditions.ContainsKey(name); }
        public static bool SatisfiedExists(string name) { return name != null && SatisfiedChecks.ContainsKey(name); }

        internal static IHandler Get(string name) { return All[name]; }

        /// <summary>Why this setting does not apply to this PC, or null when it does.</summary>
        public static string Precondition(IPlatform p, TweakDef t)
        {
            return t.Precondition == null ? null : Preconditions[t.Precondition](p, t);
        }

        public static bool Satisfied(IPlatform p, TweakDef t)
        {
            return t.Satisfied != null && SatisfiedChecks[t.Satisfied](p, t);
        }

        // ---- PowerShell profile -------------------------------------------------------------

        private sealed class PowerShellProfile : IHandler
        {
            private static string[] Paths(IPlatform p)
            {
                return new[]
                {
                    Path.Combine(p.Documents, "WindowsPowerShell", "profile.ps1"),
                    Path.Combine(p.Documents, "PowerShell", "profile.ps1"),
                };
            }

            public bool IsOn(IPlatform p, TweakDef t)
            {
                string block = ProfileBlock.Text;
                foreach (string path in Paths(p))
                {
                    string text = p.ReadFile(path);
                    if (text == null || text.IndexOf(block, StringComparison.Ordinal) < 0) return false;
                }
                return true;
            }

            public Dictionary<string, object> Backup(IPlatform p, TweakDef t)
            {
                var files = new List<object>();
                foreach (string path in Paths(p))
                    files.Add(new Dictionary<string, object> { { "path", path }, { "existed", p.FileExists(path) } });
                return new Dictionary<string, object> { { "files", files } };
            }

            public void Apply(IPlatform p, TweakDef t)
            {
                string block = ProfileBlock.Text;
                foreach (string path in Paths(p)) p.WriteFile(path, ProfileBlock.AddTo(p.ReadFile(path), block), true);
            }

            public void Undo(IPlatform p, TweakDef t, Dictionary<string, object> backup)
            {
                foreach (object raw in Json.List(backup, "files"))
                {
                    var file = raw as Dictionary<string, object>;
                    string path = Json.Str(file, "path");
                    string text = path == null ? null : p.ReadFile(path);
                    if (text == null) continue;
                    string without = ProfileBlock.RemoveFrom(text);
                    if (!Json.Bool(file, "existed") && without.Trim().Length == 0) p.DeleteFile(path);
                    else p.WriteFile(path, without, true);
                }
            }
        }

        // ---- "python" opening the Microsoft Store -------------------------------------------

        private sealed class PythonAlias : IHandler
        {
            public static string Folder(IPlatform p) { return Path.Combine(p.LocalAppData, "Microsoft", "WindowsApps"); }

            private static List<string> Stubs(IPlatform p)
            {
                var found = new List<string>();
                foreach (string name in new[] { "python.exe", "python3.exe" })
                {
                    string path = Path.Combine(Folder(p), name);
                    if (p.FileExists(path)) found.Add(path);
                }
                return found;
            }

            public bool IsOn(IPlatform p, TweakDef t) { return Stubs(p).Count == 0; }

            public Dictionary<string, object> Backup(IPlatform p, TweakDef t)
            {
                var removed = new List<object>();
                foreach (string path in Stubs(p)) removed.Add(path);
                return new Dictionary<string, object> { { "removed", removed } };
            }

            public void Apply(IPlatform p, TweakDef t) { foreach (string path in Stubs(p)) p.DeleteFile(path); }

            // Windows recreates these from Settings > Apps > Advanced app settings > App execution aliases.
            public void Undo(IPlatform p, TweakDef t, Dictionary<string, object> backup) { }
        }

        // ---- desktop icons ------------------------------------------------------------------

        /// <summary>
        /// Uses the desktop's own Show desktop icons command rather than the registry: File Explorer
        /// keeps its own copy of that choice and would not bring the icons back from a registry change.
        /// </summary>
        private sealed class DesktopIcons : IHandler
        {
            private static bool Hidden(IPlatform p)
            {
                bool? visible = p.DesktopIconsVisible();
                if (visible != null) return !visible.Value;
                RegValue v = p.RegGet(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideIcons");
                return v != null && Convert.ToString(v.Value) == "1";
            }

            public bool IsOn(IPlatform p, TweakDef t) { return Hidden(p); }

            public Dictionary<string, object> Backup(IPlatform p, TweakDef t)
            {
                return new Dictionary<string, object> { { "hidden", Hidden(p) } };
            }

            public void Apply(IPlatform p, TweakDef t) { if (!Hidden(p)) p.ToggleDesktopIcons(); }

            public void Undo(IPlatform p, TweakDef t, Dictionary<string, object> backup)
            {
                if (Hidden(p) != Json.Bool(backup, "hidden")) p.ToggleDesktopIcons();
            }
        }

        // ---- Git and long paths -------------------------------------------------------------

        private sealed class GitLongPaths : IHandler
        {
            private static string Current(IPlatform p)
            {
                return p.Run("git.exe", "config --global --get core.longpaths", 15000).Output.Trim();
            }

            public bool IsOn(IPlatform p, TweakDef t) { return Current(p) == "true"; }

            public Dictionary<string, object> Backup(IPlatform p, TweakDef t)
            {
                return new Dictionary<string, object> { { "previous", Current(p) } };
            }

            public void Apply(IPlatform p, TweakDef t)
            {
                ProcessResult r = p.Run("git.exe", "config --global core.longpaths true", 15000);
                if (r.ExitCode != 0) throw new InvalidOperationException("git config failed. " + r.Output.Trim());
            }

            public void Undo(IPlatform p, TweakDef t, Dictionary<string, object> backup)
            {
                string previous = Json.Str(backup, "previous", "");
                if (previous == "true" || previous == "false") p.Run("git.exe", "config --global core.longpaths " + previous, 15000);
                else p.Run("git.exe", "config --global --unset core.longpaths", 15000);
            }
        }
    }
}
