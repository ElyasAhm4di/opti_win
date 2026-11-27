using System;
using System.Collections.Generic;
using System.Linq;

namespace OptiWin.Core
{
    /// <summary>
    /// The apps that start with Windows, found where Task Manager finds them, and turned off the
    /// way Task Manager does it: a value under StartupApproved marks them as disabled. Nothing is
    /// deleted, so an app can always be put back, by OptiWin, Task Manager or Settings.
    /// </summary>
    public static class Startup
    {
        public const string ModuleKey = "Startup";
        public const string Later = "Can start later";
        public const string Unsure = "Up to you";
        public const string Keep = "Better left on";

        private const string Approved = @"\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        private sealed class Source
        {
            public string Key;
            public string RunPath;
            public Func<IPlatform, string> Folder;
            public string ApprovedPath;
            public bool Admin;
        }

        private static readonly Source[] Sources =
        {
            new Source { Key = "user", RunPath = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", ApprovedPath = "HKCU" + Approved + "Run" },
            new Source { Key = "machine", RunPath = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run", ApprovedPath = "HKLM" + Approved + "Run", Admin = true },
            new Source { Key = "machine32", RunPath = @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", ApprovedPath = "HKLM" + Approved + "Run32", Admin = true },
            new Source { Key = "userfolder", Folder = p => p.UserStartupFolder, ApprovedPath = "HKCU" + Approved + "StartupFolder" },
            new Source { Key = "commonfolder", Folder = p => p.CommonStartupFolder, ApprovedPath = "HKLM" + Approved + "StartupFolder", Admin = true },
        };

        // Hardware, security, sync and password tools: turning them off can lose sound, touchpad
        // gestures, protection or files. They are listed, but never proposed in bulk.
        private static readonly string[] KeepPublishers =
        {
            "realtek", "intel", "nvidia", "advanced micro devices", "amd", "synaptics", "elan", "alps", "dolby", "waves",
            "conexant", "cirrus logic", "logitech", "razer", "corsair", "steelseries", "lenovo", "dell", "hp inc", "hewlett",
            "asus", "asustek", "acer", "micro-star", "msi", "samsung", "huawei", "toshiba", "dynabook", "mcafee", "avg", "avast",
            "norton", "gen digital", "nortonlifelock", "symantec", "bitdefender", "kaspersky", "eset", "malwarebytes", "sophos",
            "trend micro", "f-secure", "avira", "webroot", "panda security", "bitwarden", "1password", "agilebits", "keepass",
            "dashlane", "lastpass", "dropbox", "google drive", "icloud", "apple", "keepassxc", "nordpass", "proton", "nextcloud",
            "owncloud", "megasync", "syncthing", "pcloud", "backup", "veeam", "acronis", "backblaze", "macrium", "carbonite",
            "nvda", "autohotkey",
            // Tools OptiWin itself installs: they only work while running in the background.
            "voidtools", "quicklook", "powertoys", "flow launcher",
        };

        // Apps known to be fine to start later: chat, games, music, browsers and updaters. Only these
        // are proposed in bulk; an app OptiWin does not know is left to the person.
        private static readonly string[] LaterWords =
        {
            "discord", "steam", "spotify", "teams", "skype", "zoom", "slack", "whatsapp", "telegram", "signal-desktop", "messenger",
            "webex", "epic games", "epicgameslauncher", "eadesktop", "electronic arts", "origin", "ubisoft", "upc", "battle.net",
            "gog galaxy", "galaxyclient", "riot client", "msedge", "microsoftedgeautolaunch", "opera", "brave",
            "googlechromeautolaunch", "agcinvokerutility", "creative cloud", "ccleaner", "jusched", "utorrent", "bittorrent",
            "cortana", "copilot", "clipchamp", "xbox",
        };

        private static readonly string[] KeepPrograms = { "onedrive.exe", "securityhealthsystray.exe", "ctfmon.exe", "googledrivefs.exe", "dropbox.exe" };

        /// <summary>Adds one setting per startup app found on this PC to the "Startup" section.</summary>
        public static void AddTo(Catalog catalog, IPlatform p)
        {
            if (catalog.Module(ModuleKey) == null) return;
            var found = new List<TweakDef>();
            foreach (Source source in Sources)
            {
                try
                {
                    foreach (var item in Items(p, source)) found.Add(Describe(p, source, item.Key, item.Value));
                }
                catch (Exception) { } // A key or folder that cannot be read is simply skipped.
            }
            try { found.AddRange(StoreApps(p)); } catch (Exception) { }
            // Apps that can wait first, then the unknown ones, then those better left alone; alphabetical inside each.
            foreach (TweakDef t in found.OrderBy(t => t.Section == Later ? 0 : t.Section == Unsure ? 1 : 2).ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase))
                catalog.Add(t);
        }

        /// <summary>Name as Windows stores it, and the command it starts.</summary>
        private static IEnumerable<KeyValuePair<string, string>> Items(IPlatform p, Source source)
        {
            if (source.RunPath != null)
            {
                foreach (string name in p.RegValueNames(source.RunPath))
                {
                    if (string.IsNullOrEmpty(name)) continue;
                    RegValue value = p.RegGet(source.RunPath, name);
                    if (value == null || (value.Kind != RegKind.String && value.Kind != RegKind.ExpandString)) continue;
                    string command = Convert.ToString(value.Value);
                    if (!string.IsNullOrWhiteSpace(command)) yield return new KeyValuePair<string, string>(name, command);
                }
                yield break;
            }

            string folder = source.Folder(p);
            if (string.IsNullOrEmpty(folder)) yield break;
            foreach (string file in p.ListFiles(folder, "*"))
            {
                string name = file.Substring(file.LastIndexOfAny(new[] { '\\', '/' }) + 1);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                string target = name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? p.ShortcutTarget(file) : file;
                yield return new KeyValuePair<string, string>(name, target ?? file);
            }
        }

        private static TweakDef Describe(IPlatform p, Source source, string name, string command)
        {
            string program = p.Expand(ProgramOf(command));
            AppIdentity identity = p.Describe(program);
            string fallback = name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
            string title = identity != null && !string.IsNullOrEmpty(identity.Description) ? identity.Description : fallback;
            if (title.Length > 60) title = title.Substring(0, 57) + "...";
            string section = Essential(program, identity) ? Keep
                : KnownLater(name + " " + command + " " + (identity == null ? "" : identity.Description + " " + identity.Company)) ? Later : Unsure;

            var t = new TweakDef
            {
                Id = "startup." + source.Key + "." + Hash(name),
                Module = ModuleKey,
                Section = section,
                Title = title,
                Why = identity != null && !string.IsNullOrEmpty(identity.Company) ? "By " + identity.Company.TrimEnd('.') + "." : "Starts with Windows.",
                Kind = TweakKind.Custom,
                Handler = "startup-entry",
                Admin = source.Admin,
                Inverted = true,
                Reversible = true,
                IconPath = program,
                Keywords = "startup boot background " + fallback,
                Detail = "Starts: " + command + ". Turning it off marks it as disabled under " + source.ApprovedPath +
                         ", the same way Task Manager does. Nothing is deleted, and the app still opens normally when you click it.",
            };
            t.Data["approvedPath"] = source.ApprovedPath;
            t.Data["approvedName"] = name;
            return t;
        }

        // ---- Store apps ---------------------------------------------------------------------

        public const string StoreTasks = @"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

        private static readonly Dictionary<string, string> StoreNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "MSTeams", "Microsoft Teams" }, { "MicrosoftTeams", "Microsoft Teams (classic)" }, { "SpotifyAB.SpotifyMusic", "Spotify" },
            { "5319275A.WhatsAppDesktop", "WhatsApp" }, { "Microsoft.YourPhone", "Phone Link" }, { "Microsoft.Copilot", "Copilot" },
            { "Microsoft.OutlookForWindows", "Outlook" }, { "Microsoft.549981C3F5F10", "Cortana" }, { "Microsoft.SkypeApp", "Skype" },
            { "Microsoft.GamingApp", "Xbox" }, { "Microsoft.XboxGamingOverlay", "Xbox Game Bar" }, { "Microsoft.Todos", "Microsoft To Do" },
            { "Microsoft.WindowsTerminal", "Windows Terminal" }, { "Microsoft.PowerAutomateDesktop", "Power Automate" },
            { "Microsoft.DevHome", "Dev Home" }, { "Clipchamp.Clipchamp", "Clipchamp" }, { "Microsoft.SecHealthUI", "Windows Security" },
            { "NVIDIACorp.NVIDIAControlPanel", "NVIDIA Control Panel" }, { "RealtekSemiconductorCorp.RealtekAudioControl", "Realtek Audio Console" },
            { "DolbyLaboratories.DolbyAccess", "Dolby Access" }, { "AppUp.IntelGraphicsExperience", "Intel Graphics Command Center" },
            { "AdvancedMicroDevicesInc-2.AMDRadeonSoftware", "AMD Software" }, { "Microsoft.ZuneMusic", "Media Player" },
        };

        // Package names of drivers' companions, security and sync: listed, never proposed in bulk.
        private static readonly string[] StoreKeep =
        {
            "realtek", "nvidia", "intel", "dolby", "advancedmicrodevices", "synaptics", "elantech", "lenovo", "dellinc", "ad2f1837",
            "asus", "sechealthui", "waves", "logitech", "razer", "corsair", "samsung", "bitwarden", "1password", "agilebits",
            "dropbox", "icloud", "appleinc", "mcafee", "nortonlifelock", "avast", "avg", "vpn", "protonag", "bitdefender",
        };

        /// <summary>Store apps that start with Windows (Teams, Spotify, WhatsApp...), as Task Manager lists them.</summary>
        private static IEnumerable<TweakDef> StoreApps(IPlatform p)
        {
            var list = new List<TweakDef>();
            foreach (string family in p.RegSubKeyNames(StoreTasks))
                foreach (string task in p.RegSubKeyNames(StoreTasks + "\\" + family))
                {
                    string path = StoreTasks + "\\" + family + "\\" + task;
                    RegValue state = p.RegGet(path, "State");
                    long value;
                    if (state == null || state.Kind != RegKind.DWord || !long.TryParse(Convert.ToString(state.Value), out value)) continue;
                    // 2: may start, 1: turned off by the person. 0 means the app never asked to start; 3 and 4 come from a policy.
                    if (value != 1 && value != 2) continue;
                    list.Add(DescribeStoreApp(family, task, path));
                }
            return list;
        }

        private static TweakDef DescribeStoreApp(string family, string task, string path)
        {
            string package = family.Contains("_") ? family.Substring(0, family.LastIndexOf('_')) : family;
            string lower = package.ToLowerInvariant();
            var t = new TweakDef
            {
                Id = "startup.store." + Hash(family + "\\" + task),
                Module = ModuleKey,
                Section = StoreKeep.Any(k => lower.Contains(k)) ? Keep : KnownLater(package + " " + StoreName(package)) ? Later : Unsure,
                Title = StoreName(package),
                Why = "An app from the Microsoft Store.",
                Kind = TweakKind.Custom,
                Handler = "startup-task",
                Inverted = true,
                Reversible = true,
                Keywords = "startup boot background store " + package,
                Detail = "Windows starts this app's startup task (" + task + ") when you sign in. Turning it off marks the task as turned off by you, " +
                         "the same way Task Manager and Settings > Apps > Startup do. The app still opens normally when you click it.",
            };
            t.Data["taskPath"] = path;
            return t;
        }

        /// <summary>A readable name for a package: "SpotifyAB.SpotifyMusic" gives "Spotify", "Contoso.PhotoEditor" gives "Photo Editor".</summary>
        public static string StoreName(string package)
        {
            string known;
            if (StoreNames.TryGetValue(package, out known)) return known;
            string last = package.Substring(package.LastIndexOf('.') + 1);
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < last.Length; i++)
            {
                char c = last[i];
                bool startsWord = i > 0 && char.IsUpper(c) && (char.IsLower(last[i - 1]) || (i + 1 < last.Length && char.IsLower(last[i + 1]) && char.IsUpper(last[i - 1])));
                if (startsWord) sb.Append(' ');
                sb.Append(c);
            }
            string name = sb.ToString().Trim();
            return name.Length == 0 ? package : name;
        }

        /// <summary>The program a startup command runs: the quoted part, or up to ".exe".</summary>
        public static string ProgramOf(string command)
        {
            string c = (command ?? "").Trim();
            if (c.StartsWith("\"", StringComparison.Ordinal))
            {
                int end = c.IndexOf('"', 1);
                return end > 1 ? c.Substring(1, end - 1) : c.Trim('"');
            }
            int exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe > 0) return c.Substring(0, exe + 4);
            int space = c.IndexOf(' ');
            return space > 0 ? c.Substring(0, space) : c;
        }

        /// <summary>True for apps known to be fine to start later (chat, games, music, browsers, updaters).</summary>
        public static bool KnownLater(string about)
        {
            string text = " " + (about ?? "").ToLowerInvariant() + " ";
            return LaterWords.Any(word => ContainsWord(text, word));
        }

        public static bool Essential(string program, AppIdentity identity)
        {
            string path = (program ?? "").Replace('/', '\\').ToLowerInvariant();
            if (path.Contains(@"\windows\system32\") || path.Contains(@"\windows\syswow64\") || path.StartsWith(@"c:\windows\", StringComparison.Ordinal)) return true;
            string file = path.Substring(path.LastIndexOf('\\') + 1);
            if (KeepPrograms.Any(k => file == k)) return true;
            string about = " " + ((identity == null ? "" : identity.Company + " " + identity.Description) ?? "").ToLowerInvariant() + " ";
            return KeepPublishers.Any(word => ContainsWord(about, word)) || about.Contains("vpn");
        }

        private static bool ContainsWord(string text, string word)
        {
            int at = 0;
            while ((at = text.IndexOf(word, at, StringComparison.Ordinal)) >= 0)
            {
                bool before = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
                bool after = at + word.Length >= text.Length || !char.IsLetterOrDigit(text[at + word.Length]);
                if (before && after) return true;
                at += word.Length;
            }
            return false;
        }

        /// <summary>A short, stable fingerprint of a name, so ids stay the same from one run to the next.</summary>
        private static string Hash(string name)
        {
            uint hash = 2166136261;
            foreach (char c in name.ToLowerInvariant())
            {
                hash ^= c;
                hash *= 16777619;
            }
            return hash.ToString("x8");
        }
    }
}
