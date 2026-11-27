using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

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
            { "startup-entry", new StartupEntry() },
            { "startup-task", new StartupTask() },
            { "wallpaper", new Wallpaper() },
            { "taskbar-autohide", new TaskbarAutoHide() },
            { "linux-terminal", new LinuxTerminal() },
            { "wsl-install", new WslInstall() },
        };

        private static readonly Dictionary<string, Func<IPlatform, TweakDef, string>> Preconditions =
            new Dictionary<string, Func<IPlatform, TweakDef, string>>
        {
            { "windows-terminal", (p, t) => p.FindOnPath("wt.exe") == null ? "Windows Terminal is not installed" : null },
            { "git", (p, t) => p.FindOnPath("git.exe") == null ? "Git is not installed" : null },
            { "python-store-absent", (p, t) =>
                p.Directories(PythonAlias.Folder(p), "PythonSoftwareFoundation.Python*").Length > 0
                    ? "Python comes from the Microsoft Store, so these shortcuts are the right ones" : null },
            { "linux-terminal", (p, t) => LinuxTerminal.Unavailable(p) },
            { "sudo", (p, t) =>
                p.FileExists(p.Expand(@"%windir%\System32\sudo.exe")) || p.FileExists(p.Expand(@"%windir%\Sysnative\sudo.exe"))
                    ? null : "Needs Windows 11 version 24H2 or later" },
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

        /// <summary>Draws a wallpaper design into a PNG file. Set by the interface, which can draw.</summary>
        public static Action<string, int, int, string> WallpaperRenderer;

        // ---- startup apps -------------------------------------------------------------------

        /// <summary>Marks a startup app as disabled under StartupApproved, exactly as Task Manager does.</summary>
        private sealed class StartupEntry : IHandler
        {
            private static RegValue Current(IPlatform p, TweakDef t) { return p.RegGet(t.Data["approvedPath"], t.Data["approvedName"]); }

            /// <summary>Windows writes 02 (or 06) when an app may start, 03 (or 07) followed by a date when it may not.</summary>
            public static bool Disabled(RegValue v)
            {
                var bytes = v == null ? null : v.Value as byte[];
                return bytes != null && bytes.Length > 0 && (bytes[0] & 1) == 1;
            }

            public bool IsOn(IPlatform p, TweakDef t) { return Disabled(Current(p, t)); }

            public Dictionary<string, object> Backup(IPlatform p, TweakDef t)
            {
                RegValue v = Current(p, t);
                var backup = new Dictionary<string, object> { { "existed", v != null } };
                if (v != null)
                {
                    backup["kind"] = v.Kind.ToString();
                    backup["value"] = v.Value is byte[] ? Convert.ToBase64String((byte[])v.Value) : Convert.ToString(v.Value);
                }
                return backup;
            }

            public void Apply(IPlatform p, TweakDef t)
            {
                var value = new byte[12];
                value[0] = 3;
                BitConverter.GetBytes(p.Now.ToFileTimeUtc()).CopyTo(value, 4);
                p.RegSet(t.Data["approvedPath"], t.Data["approvedName"], RegKind.Binary, value);
            }

            public void Undo(IPlatform p, TweakDef t, Dictionary<string, object> backup)
            {
                if (!Json.Bool(backup, "existed"))
                {
                    p.RegDeleteValue(t.Data["approvedPath"], t.Data["approvedName"]);
                    return;
                }
                RegKind kind;
                if (!Enum.TryParse(Json.Str(backup, "kind", "Binary"), out kind)) kind = RegKind.Binary;
                string value = Json.Str(backup, "value", "");
                p.RegSet(t.Data["approvedPath"], t.Data["approvedName"], kind, kind == RegKind.Binary ? (object)Convert.FromBase64String(value) : value);
            }
        }

        /// <summary>
        /// Store apps start through a startup task whose state Windows keeps per person: 2 when it
        /// may start, 1 when the person turned it off (what Task Manager and Settings write).
        /// </summary>
        private sealed class StartupTask : IHandler
        {
            private static long State(IPlatform p, TweakDef t)
            {
                RegValue v = p.RegGet(t.Data["taskPath"], "State");
                long state;
                return v != null && long.TryParse(Convert.ToString(v.Value), out state) ? state : 0;
            }

            public bool IsOn(IPlatform p, TweakDef t)
            {
                long state = State(p, t);
                return state != 2 && state != 4;
            }

            public Dictionary<string, object> Backup(IPlatform p, TweakDef t)
            {
                return new Dictionary<string, object> { { "state", State(p, t).ToString(System.Globalization.CultureInfo.InvariantCulture) } };
            }

            public void Apply(IPlatform p, TweakDef t)
            {
                if (!p.RegKeyExists(t.Data["taskPath"])) throw new InvalidOperationException("This app no longer starts with Windows.");
                p.RegSet(t.Data["taskPath"], "State", RegKind.DWord, 1);
            }

            public void Undo(IPlatform p, TweakDef t, Dictionary<string, object> backup)
            {
                long state;
                if (!long.TryParse(Json.Str(backup, "state", "2"), out state)) state = 2;
                if (p.RegKeyExists(t.Data["taskPath"])) p.RegSet(t.Data["taskPath"], "State", RegKind.DWord, state);
            }
        }

        // ---- wallpaper ----------------------------------------------------------------------

        private sealed class Wallpaper : IHandler
        {
            private const string Desktop = @"HKCU\Control Panel\Desktop";

            public static string Folder(IPlatform p) { return Path.Combine(p.StateDirectory, "Wallpapers"); }

            public bool IsOn(IPlatform p, TweakDef t)
            {
                string current = p.GetWallpaper() ?? "";
                string name = current.Substring(current.LastIndexOfAny(new[] { '\\', '/' }) + 1);
                return current.StartsWith(Folder(p), StringComparison.OrdinalIgnoreCase) &&
                       name.StartsWith(t.Data["design"] + "-", StringComparison.OrdinalIgnoreCase);
            }

            public Dictionary<string, object> Backup(IPlatform p, TweakDef t)
            {
                var backup = new Dictionary<string, object> { { "path", p.GetWallpaper() ?? "" } };
                foreach (string name in new[] { "WallpaperStyle", "TileWallpaper" })
                {
                    RegValue v = p.RegGet(Desktop, name);
                    if (v != null) backup[name] = Convert.ToString(v.Value);
                }
                return backup;
            }

            public void Apply(IPlatform p, TweakDef t)
            {
                // Drawn at the screen's exact size, so it is shown pixel for pixel (an odd answer gets full HD).
                int[] size = p.ScreenSize();
                bool usable = size != null && size.Length == 2 && size[0] >= 640 && size[1] >= 480;
                int width = usable ? size[0] : 1920, height = usable ? size[1] : 1080;
                string file = Path.Combine(Folder(p), t.Data["design"] + "-" + width + "x" + height + ".png");
                if (!p.FileExists(file))
                {
                    if (WallpaperRenderer == null) throw new InvalidOperationException("Wallpapers can only be drawn by the OptiWin window.");
                    WallpaperRenderer(t.Data["design"], width, height, file);
                }
                p.RegSet(Desktop, "WallpaperStyle", RegKind.String, "10"); // Fill the screen
                p.RegSet(Desktop, "TileWallpaper", RegKind.String, "0");
                p.SetWallpaper(file);
            }

            public void Undo(IPlatform p, TweakDef t, Dictionary<string, object> backup)
            {
                foreach (string name in new[] { "WallpaperStyle", "TileWallpaper" })
                {
                    string value = Json.Str(backup, name);
                    if (value != null) p.RegSet(Desktop, name, RegKind.String, value);
                    else p.RegDeleteValue(Desktop, name);
                }
                p.SetWallpaper(Json.Str(backup, "path", ""));
            }
        }

        // ---- taskbar that hides itself ------------------------------------------------------

        private sealed class TaskbarAutoHide : IHandler
        {
            private static bool Current(IPlatform p)
            {
                bool? on = p.TaskbarAutoHide();
                if (on == null) throw new InvalidOperationException("The taskbar is not available right now.");
                return on.Value;
            }

            public bool IsOn(IPlatform p, TweakDef t) { return Current(p); }

            public Dictionary<string, object> Backup(IPlatform p, TweakDef t)
            {
                return new Dictionary<string, object> { { "on", Current(p) } };
            }

            public void Apply(IPlatform p, TweakDef t) { p.SetTaskbarAutoHide(true); }

            public void Undo(IPlatform p, TweakDef t, Dictionary<string, object> backup)
            {
                if (!Json.Bool(backup, "on")) p.SetTaskbarAutoHide(false);
            }
        }

        // ---- Linux and Mac-style terminal ---------------------------------------------------

        /// <summary>
        /// Windows Terminal reads extra profiles and colour schemes from "fragment" files, so the
        /// look is added without rewriting the person's settings; only the default profile line is
        /// changed in settings.json, and put back on undo. Bash gets Linux-style aliases.
        /// </summary>
        internal sealed class LinuxTerminal : IHandler
        {
            public const string ProfileName = "Bash (OptiWin)";
            public const string BashBegin = "# >>> OptiWin >>>";
            public const string BashEnd = "# <<< OptiWin <<<";

            public static string Fragment(IPlatform p)
            {
                return Path.Combine(p.LocalAppData, "Microsoft", "Windows Terminal", "Fragments", "OptiWin", "optiwin.json");
            }

            public static string Settings(IPlatform p)
            {
                foreach (string candidate in new[]
                {
                    Path.Combine(p.LocalAppData, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState", "settings.json"),
                    Path.Combine(p.LocalAppData, "Packages", "Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe", "LocalState", "settings.json"),
                    Path.Combine(p.LocalAppData, "Microsoft", "Windows Terminal", "settings.json"),
                })
                    if (p.FileExists(candidate)) return candidate;
                return null;
            }

            public static string GitBash(IPlatform p)
            {
                RegValue install = p.RegGet(@"HKLM\SOFTWARE\GitForWindows", "InstallPath");
                foreach (string root in new[] { install == null ? null : Convert.ToString(install.Value), p.Expand(@"%ProgramFiles%\Git") })
                {
                    if (string.IsNullOrEmpty(root)) continue;
                    string bash = Path.Combine(root, "bin", "bash.exe");
                    if (p.FileExists(bash)) return bash;
                }
                return null;
            }

            /// <summary>The installed Linux distribution to open by default, or null.</summary>
            public static string Distribution(IPlatform p)
            {
                const string lxss = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Lxss";
                var names = new List<string>();
                foreach (string id in p.RegSubKeyNames(lxss))
                {
                    RegValue name = p.RegGet(lxss + "\\" + id, "DistributionName");
                    if (name != null && !string.IsNullOrEmpty(Convert.ToString(name.Value))) names.Add(Convert.ToString(name.Value));
                }
                return names.FirstOrDefault(n => n.StartsWith("Ubuntu", StringComparison.OrdinalIgnoreCase)) ?? names.FirstOrDefault();
            }

            /// <summary>What is missing and cannot be installed here. Anything winget can install is installed by Apply.</summary>
            public static string Unavailable(IPlatform p)
            {
                if (p.FindOnPath("winget.exe") != null) return null;
                if (p.FindOnPath("wt.exe") == null) return "Windows Terminal is not installed";
                if (GitBash(p) == null && Distribution(p) == null) return "Install Git for Windows or Ubuntu first";
                return null;
            }

            /// <summary>Where Windows Terminal keeps its settings once it has been opened.</summary>
            private static string DefaultSettings(IPlatform p)
            {
                return Path.Combine(p.LocalAppData, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState", "settings.json");
            }

            private const string PowerShellProfile = "{61c54bbd-c2c6-5271-96e7-009a87ff44bf}";

            private static void Install(IPlatform p, string id, string name)
            {
                ProcessResult r = p.Run("winget.exe", "install --id " + id + " --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", 900000);
                if (!r.Started || r.ExitCode != 0) throw new InvalidOperationException(name + " could not be installed (code " + r.ExitCode + "). Check the internet connection and try again.");
            }

            private static string Shell(IPlatform p) { return Distribution(p) ?? ProfileName; }

            private static string Home(IPlatform p) { return p.Expand("%USERPROFILE%"); }

            private static string Bashrc(IPlatform p) { return Path.Combine(Home(p), ".bashrc"); }

            private static readonly System.Text.RegularExpressions.Regex DefaultLine =
                new System.Text.RegularExpressions.Regex("\"defaultProfile\"\\s*:\\s*\"([^\"]*)\"");

            public bool IsOn(IPlatform p, TweakDef t)
            {
                string settings = Settings(p);
                string fragment = p.ReadFile(Fragment(p));
                if (settings == null || fragment == null || fragment.IndexOf("OptiWin Mocha", StringComparison.Ordinal) < 0) return false;
                System.Text.RegularExpressions.Match m = DefaultLine.Match(p.ReadFile(settings) ?? "");
                if (!m.Success) return false;
                string current = m.Groups[1].Value;
                return current == Shell(p) || current == GuidOf(p.ReadFile(settings), Shell(p));
            }

            /// <summary>Windows Terminal may rewrite a default given by name as the profile's id.</summary>
            private static string GuidOf(string settings, string profile)
            {
                try
                {
                    object root = Json.ParseLenient(settings);
                    var profiles = Json.Obj(root as Dictionary<string, object>, "profiles");
                    List<object> list = profiles != null ? Json.List(profiles, "list") : Json.List(root as Dictionary<string, object>, "profiles");
                    foreach (object item in list)
                    {
                        var entry = item as Dictionary<string, object>;
                        if (Json.Str(entry, "name") == profile) return Json.Str(entry, "guid");
                    }
                }
                catch (FormatException) { }
                return null;
            }

            public Dictionary<string, object> Backup(IPlatform p, TweakDef t)
            {
                string settings = Settings(p);
                System.Text.RegularExpressions.Match m = DefaultLine.Match(settings == null ? "" : p.ReadFile(settings) ?? "");
                return new Dictionary<string, object>
                {
                    { "settings", settings },
                    { "settingsExisted", settings != null },
                    { "default", m.Success ? m.Groups[1].Value : null },
                    { "fragment", p.FileExists(Fragment(p)) },
                    { "bashrc", p.FileExists(Bashrc(p)) },
                };
            }

            public void Apply(IPlatform p, TweakDef t)
            {
                // One click does it all: what is missing is installed first.
                if (p.FindOnPath("wt.exe") == null) Install(p, "Microsoft.WindowsTerminal", "Windows Terminal");
                if (GitBash(p) == null && Distribution(p) == null)
                {
                    Install(p, "Git.Git", "Git for Windows");
                    if (GitBash(p) == null) throw new InvalidOperationException("Git for Windows was installed, but its Bash was not found.");
                }

                // Never opened: Windows Terminal reads a settings file that only says which profile opens first.
                string settings = Settings(p);
                if (settings == null)
                {
                    settings = DefaultSettings(p);
                    p.WriteFile(settings, "{\n    \"defaultProfile\": \"" + PowerShellProfile + "\"\n}\n", false);
                }
                string text = p.ReadFile(settings);
                if (!DefaultLine.IsMatch(text)) throw new InvalidOperationException("Windows Terminal's settings have no default profile line.");

                p.WriteFile(Fragment(p), FragmentText(GitBash(p)), false);
                if (GitBash(p) != null) p.WriteFile(Bashrc(p), AddBlock(p.ReadFile(Bashrc(p)), BashBlock), false);
                p.WriteFile(settings, DefaultLine.Replace(text, "\"defaultProfile\": \"" + Escape(Shell(p)) + "\"", 1), false);
            }

            public void Undo(IPlatform p, TweakDef t, Dictionary<string, object> backup)
            {
                string settings = Json.Str(backup, "settings") ?? Settings(p);
                // When OptiWin wrote the first settings file, Windows PowerShell opens first again, as by default.
                string previous = Json.Str(backup, "default") ?? (Json.Bool(backup, "settingsExisted", true) ? null : PowerShellProfile);
                string text = settings == null ? null : p.ReadFile(settings);
                if (text != null && previous != null)
                    p.WriteFile(settings, DefaultLine.Replace(text, "\"defaultProfile\": \"" + Escape(previous) + "\"", 1), false);

                if (!Json.Bool(backup, "fragment")) p.DeleteFile(Fragment(p));

                string bashrc = p.ReadFile(Bashrc(p));
                if (bashrc != null)
                {
                    string without = RemoveBlock(bashrc);
                    if (!Json.Bool(backup, "bashrc") && without.Trim().Length == 0) p.DeleteFile(Bashrc(p));
                    else if (without != bashrc) p.WriteFile(Bashrc(p), without, false);
                }
            }

            private static string Escape(string s) { return s.Replace("\\", "\\\\").Replace("\"", "\\\""); }

            public const string BashBlock = BashBegin + "\n" +
                "# Managed by OptiWin. To remove it, use History in OptiWin.\n" +
                "alias ls='ls --color=auto'\n" +
                "alias ll='ls -alF --color=auto'\n" +
                "alias la='ls -A --color=auto'\n" +
                "alias grep='grep --color=auto'\n" +
                "command -v starship >/dev/null 2>&1 && eval \"$(starship init bash)\"\n" +
                BashEnd;

            public static string AddBlock(string text, string block)
            {
                text = text ?? "";
                int begin = text.IndexOf(BashBegin, StringComparison.Ordinal);
                if (begin >= 0)
                {
                    int end = text.IndexOf(BashEnd, begin, StringComparison.Ordinal);
                    if (end >= 0) return text.Substring(0, begin) + block + text.Substring(end + BashEnd.Length);
                }
                if (text.Length == 0) return block + "\n";
                return text + (text.EndsWith("\n", StringComparison.Ordinal) ? "\n" : "\n\n") + block + "\n";
            }

            public static string RemoveBlock(string text)
            {
                int begin = text.IndexOf(BashBegin, StringComparison.Ordinal);
                if (begin < 0) return text;
                int end = text.IndexOf(BashEnd, begin, StringComparison.Ordinal);
                if (end < 0) return text;
                end += BashEnd.Length;
                if (end < text.Length && text[end] == '\n') end++;
                // AddBlock leaves a blank line before the block: it goes with it.
                if (begin >= 2 && text[begin - 1] == '\n' && text[begin - 2] == '\n') begin--;
                return text.Substring(0, begin) + text.Substring(end);
            }

            /// <summary>Two colour schemes (Catppuccin Mocha and Nord, both MIT-licensed palettes) and the profiles that use them.</summary>
            public static string FragmentText(string gitBash)
            {
                var look = new Dictionary<string, object>
                {
                    { "colorScheme", "OptiWin Mocha" },
                    { "font", new Dictionary<string, object> { { "face", "Cascadia Code" }, { "size", 12L } } },
                    { "padding", "14" },
                    { "cursorShape", "bar" },
                    { "opacity", 94L },
                    { "useAcrylic", true },
                };
                var profiles = new List<object>();
                if (gitBash != null)
                {
                    var bash = new Dictionary<string, object>
                    {
                        { "name", ProfileName },
                        { "commandline", "\"" + gitBash + "\" --login -i" },
                        { "startingDirectory", "%USERPROFILE%" },
                        { "icon", Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(gitBash)) ?? "", "mingw64", "share", "git", "git-for-windows.ico") },
                    };
                    foreach (var pair in look) bash[pair.Key] = pair.Value;
                    profiles.Add(bash);
                }
                // Windows PowerShell, PowerShell 7 and Command Prompt get the same look.
                foreach (string guid in new[] { "{61c54bbd-c2c6-5271-96e7-009a87ff44bf}", "{574e775e-4f2a-5b96-ac1e-a2962a402336}", "{0caa0dad-35be-5f56-a8ff-afceeeaa6101}" })
                {
                    var update = new Dictionary<string, object> { { "updates", guid } };
                    foreach (var pair in look) update[pair.Key] = pair.Value;
                    profiles.Add(update);
                }
                var schemes = new List<object>
                {
                    Scheme("OptiWin Mocha", "#1E1E2E", "#CDD6F4", "#F5E0DC", "#585B70",
                        new[] { "#45475A", "#F38BA8", "#A6E3A1", "#F9E2AF", "#89B4FA", "#F5C2E7", "#94E2D5", "#BAC2DE" },
                        new[] { "#585B70", "#F38BA8", "#A6E3A1", "#F9E2AF", "#89B4FA", "#F5C2E7", "#94E2D5", "#A6ADC8" }),
                    Scheme("OptiWin Nord", "#2E3440", "#D8DEE9", "#D8DEE9", "#434C5E",
                        new[] { "#3B4252", "#BF616A", "#A3BE8C", "#EBCB8B", "#81A1C1", "#B48EAD", "#88C0D0", "#E5E9F0" },
                        new[] { "#4C566A", "#BF616A", "#A3BE8C", "#EBCB8B", "#81A1C1", "#B48EAD", "#8FBCBB", "#ECEFF4" }),
                };
                return Json.Write(new Dictionary<string, object> { { "profiles", profiles }, { "schemes", schemes } });
            }

            private static Dictionary<string, object> Scheme(string name, string background, string foreground, string cursor, string selection, string[] normal, string[] bright)
            {
                string[] colours = { "black", "red", "green", "yellow", "blue", "purple", "cyan", "white" };
                var scheme = new Dictionary<string, object>
                {
                    { "name", name }, { "background", background }, { "foreground", foreground },
                    { "cursorColor", cursor }, { "selectionBackground", selection },
                };
                for (int i = 0; i < 8; i++)
                {
                    scheme[colours[i]] = normal[i];
                    scheme["bright" + char.ToUpperInvariant(colours[i][0]) + colours[i].Substring(1)] = bright[i];
                }
                return scheme;
            }
        }

        // ---- Ubuntu through WSL -------------------------------------------------------------

        private sealed class WslInstall : IHandler
        {
            public bool IsOn(IPlatform p, TweakDef t) { return LinuxTerminal.Distribution(p) != null; }

            public Dictionary<string, object> Backup(IPlatform p, TweakDef t) { return new Dictionary<string, object>(); }

            public void Apply(IPlatform p, TweakDef t)
            {
                int code = p.RunElevatedVisible("wsl.exe", "--install -d Ubuntu");
                if (code != 0) throw new InvalidOperationException("The Ubuntu installation stopped (code " + code + "). The window it opened explains why.");
            }

            public void Undo(IPlatform p, TweakDef t, Dictionary<string, object> backup) { }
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
