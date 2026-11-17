using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace OptiWin.Core
{
    public enum TweakKind { Registry, Custom, Winget, Appx }

    public enum RestartKind { None, Explorer, SignIn, Reboot, Terminal }

    public sealed class RegistryEntry
    {
        public string Path;
        public string Name;
        public RegKind Kind;
        public object Value;
    }

    /// <summary>One setting OptiWin can turn on, as described in data/&lt;Module&gt;.json.</summary>
    public sealed class TweakDef
    {
        public string Id;
        public string Module;
        public string Section;
        public string Title;
        public string Why;
        public bool Recommended;
        public bool Advanced;
        public bool Admin;
        public bool Reversible = true;
        public int MinBuild;
        public RestartKind Restart;
        public string Warning;
        public string Preview;
        public TweakKind Kind;
        public List<RegistryEntry> Registry = new List<RegistryEntry>();
        public string Handler;
        public string Precondition;
        public string Satisfied;
        public string Detail;
        public string PackageId;
        public string PackageName;
        /// <summary>Extra words people might search for.</summary>
        public string Keywords = "";
        /// <summary>Settings of the same group exclude each other (one wallpaper, one taskbar alignment).</summary>
        public string Group;
        /// <summary>For handlers: what this particular setting works on.</summary>
        public Dictionary<string, string> Data = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>The switch shows the opposite of the setting (startup apps: on means "starts with Windows").</summary>
        public bool Inverted;
        /// <summary>A program whose icon stands for this setting.</summary>
        public string IconPath;

        /// <summary>What the setting does, in concrete terms, for the detail panel.</summary>
        public List<string> TechLines()
        {
            var lines = new List<string>();
            switch (Kind)
            {
                case TweakKind.Registry:
                    foreach (RegistryEntry e in Registry)
                    {
                        string name = e.Name.Length == 0 ? "(Default)" : e.Name;
                        string value = Convert.ToString(e.Value, System.Globalization.CultureInfo.InvariantCulture);
                        lines.Add(e.Path + "\\" + name + " = " + (value.Length == 0 ? "\"\"" : value));
                    }
                    break;
                case TweakKind.Winget:
                    lines.Add("Installs the package \"" + PackageId + "\" with winget, the Windows package manager.");
                    break;
                case TweakKind.Appx:
                    lines.Add("Uninstalls the package \"" + PackageName + "\" for your account only.");
                    break;
                default:
                    lines.Add(Detail ?? "");
                    break;
            }
            return lines;
        }
    }

    public sealed class ModuleDef
    {
        public string Key;
        public string Label;
        public string Description;
        public bool OptIn;
        public List<TweakDef> Tweaks = new List<TweakDef>();
    }

    public sealed class StyleDef
    {
        public string Key;
        public string Name;
        public string Description;
        public string Wallpaper;
        public string[] Settings = new string[0];
        public string[] Off = new string[0];
    }

    public sealed class Catalog
    {
        /// <summary>The sections of the app, in display order. Each has a data/&lt;Key&gt;.json file.</summary>
        public static readonly string[] ModuleKeys = { "Explorer", "Desktop", "Look", "Search", "Quiet", "Startup", "Developer", "Apps" };

        /// <summary>
        /// Looks you choose in one click. Each lists its settings; a review shows them before
        /// anything changes. "Off" are settings this style puts back as they were, when OptiWin
        /// had turned them on for another style.
        /// </summary>
        public static readonly StyleDef[] Styles =
        {
            new StyleDef
            {
                Key = "mac", Name = "Mac", Wallpaper = "dusk",
                Description = "A centred dock that hides itself, no search box, an empty desktop and a dusk wallpaper.",
                Settings = new[] { "look.taskbar-center", "look.taskbar-autohide", "look.search-hidden", "desktop.task-view-button",
                                   "desktop.widgets", "desktop.copilot-button", "look.clean-desktop", "look.wallpaper-dusk" },
            },
            new StyleDef
            {
                Key = "linux", Name = "Linux", Wallpaper = "aurora",
                Description = "Dark mode, everything on the left, an empty desktop and northern lights.",
                Settings = new[] { "desktop.taskbar-left", "look.search-hidden", "desktop.task-view-button", "desktop.widgets",
                                   "desktop.copilot-button", "look.dark-mode", "look.clean-desktop", "look.wallpaper-aurora" },
                Off = new[] { "look.taskbar-autohide" },
            },
            new StyleDef
            {
                Key = "clean", Name = "Clean Windows", Wallpaper = "pastel",
                Description = "Windows as you know it, without widgets, Copilot or the search box, on a pastel wallpaper.",
                Settings = new[] { "desktop.search-icon", "desktop.task-view-button", "desktop.widgets", "desktop.copilot-button", "look.wallpaper-pastel" },
                Off = new[] { "look.taskbar-autohide" },
            },
        };

        public static StyleDef Style(string key)
        {
            foreach (StyleDef style in Styles) if (style.Key == key) return style;
            return null;
        }

        /// <summary>Adds a setting found on this PC (a startup app) to its section, after the ones read from data.</summary>
        public void Add(TweakDef t)
        {
            if (_byId.ContainsKey(t.Id)) return;
            ModuleDef module = Module(t.Module);
            if (module == null) throw new InvalidOperationException("Unknown section " + t.Module + ".");
            _byId[t.Id] = t;
            module.Tweaks.Add(t);
            Tweaks.Add(t);
        }

        public readonly List<ModuleDef> Modules = new List<ModuleDef>();
        public readonly List<TweakDef> Tweaks = new List<TweakDef>();
        private readonly Dictionary<string, TweakDef> _byId = new Dictionary<string, TweakDef>(StringComparer.Ordinal);

        public TweakDef Find(string id)
        {
            TweakDef t;
            return id != null && _byId.TryGetValue(id, out t) ? t : null;
        }

        public ModuleDef Module(string key)
        {
            foreach (ModuleDef m in Modules) if (m.Key == key) return m;
            return null;
        }

        /// <summary>Loads the definitions embedded in the executable.</summary>
        public static Catalog LoadEmbedded(Assembly assembly)
        {
            var documents = new List<string>();
            foreach (string key in ModuleKeys)
            {
                using (Stream stream = assembly.GetManifestResourceStream("data." + key + ".json"))
                {
                    if (stream == null) throw new InvalidOperationException("Missing embedded data for " + key + ".");
                    using (var reader = new StreamReader(stream)) documents.Add(reader.ReadToEnd());
                }
            }
            return Parse(documents);
        }

        public static Catalog Parse(IEnumerable<string> documents)
        {
            var catalog = new Catalog();
            foreach (string document in documents)
            {
                Dictionary<string, object> doc = Json.ParseObject(document);
                var module = new ModuleDef
                {
                    Key = Require(doc, "key", "module"),
                    Label = Require(doc, "label", "module"),
                    Description = Require(doc, "description", "module"),
                    OptIn = Json.Bool(doc, "optIn"),
                };
                foreach (object raw in Json.List(doc, "tweaks"))
                {
                    TweakDef tweak = ParseTweak(raw as Dictionary<string, object>, module.Key);
                    if (catalog._byId.ContainsKey(tweak.Id)) throw new FormatException("Duplicate setting id: " + tweak.Id);
                    catalog._byId[tweak.Id] = tweak;
                    module.Tweaks.Add(tweak);
                    catalog.Tweaks.Add(tweak);
                }
                catalog.Modules.Add(module);
            }
            return catalog;
        }

        private static TweakDef ParseTweak(Dictionary<string, object> o, string module)
        {
            if (o == null) throw new FormatException(module + ": a setting is not an object.");
            string id = Require(o, "id", module);
            var t = new TweakDef
            {
                Id = id,
                Module = module,
                Section = Json.Str(o, "section"),
                Title = Require(o, "title", id),
                Why = Require(o, "why", id),
                Recommended = Json.Bool(o, "recommended"),
                Advanced = Json.Bool(o, "advanced"),
                Admin = Json.Bool(o, "admin"),
                MinBuild = (int)Json.Long(o, "minBuild"),
                Warning = Json.Str(o, "warning"),
                Preview = Json.Str(o, "preview"),
                Handler = Json.Str(o, "handler"),
                Precondition = Json.Str(o, "precondition"),
                Satisfied = Json.Str(o, "satisfied"),
                Detail = Json.Str(o, "detail"),
                PackageId = Json.Str(o, "packageId"),
                PackageName = Json.Str(o, "packageName"),
                Keywords = Json.Str(o, "keywords", ""),
                Group = Json.Str(o, "group"),
            };
            Dictionary<string, object> data = Json.Obj(o, "data");
            if (data != null)
                foreach (var pair in data) t.Data[pair.Key] = Convert.ToString(pair.Value, System.Globalization.CultureInfo.InvariantCulture);

            string kind = Json.Str(o, "kind", "Registry");
            if (!Enum.TryParse(kind, out t.Kind)) throw new FormatException(id + ": unknown kind \"" + kind + "\".");

            string restart = Json.Str(o, "restart");
            if (restart != null && !Enum.TryParse(restart, out t.Restart))
                throw new FormatException(id + ": unknown restart \"" + restart + "\".");

            t.Reversible = o.ContainsKey("reversible") ? Json.Bool(o, "reversible") : t.Kind != TweakKind.Appx;

            foreach (object raw in Json.List(o, "registry"))
            {
                var e = raw as Dictionary<string, object>;
                if (e == null) throw new FormatException(id + ": a registry entry is not an object.");
                var entry = new RegistryEntry { Path = Require(e, "path", id), Name = Json.Str(e, "name", "") };
                string type = Require(e, "type", id);
                object value;
                e.TryGetValue("value", out value);
                if (type == "DWord" && value is long) { entry.Kind = RegKind.DWord; entry.Value = value; }
                else if (type == "String" && value is string) { entry.Kind = RegKind.String; entry.Value = value; }
                else throw new FormatException(id + ": registry value \"" + entry.Name + "\" must be a DWord number or a String.");
                string hive = RegPath.Hive(entry.Path);
                if (hive != "HKCU" && hive != "HKLM") throw new FormatException(id + ": registry path must start with HKCU or HKLM.");
                t.Registry.Add(entry);
            }

            switch (t.Kind)
            {
                case TweakKind.Registry:
                    if (t.Registry.Count == 0) throw new FormatException(id + ": no registry value defined.");
                    break;
                case TweakKind.Custom:
                    if (!Handlers.Exists(t.Handler)) throw new FormatException(id + ": unknown handler \"" + t.Handler + "\".");
                    if (string.IsNullOrEmpty(t.Detail)) throw new FormatException(id + ": a custom setting needs a \"detail\" text.");
                    break;
                case TweakKind.Winget:
                    if (string.IsNullOrEmpty(t.PackageId)) throw new FormatException(id + ": packageId is missing.");
                    break;
                case TweakKind.Appx:
                    if (string.IsNullOrEmpty(t.PackageName)) throw new FormatException(id + ": packageName is missing.");
                    break;
            }
            if (t.Precondition != null && !Handlers.PreconditionExists(t.Precondition))
                throw new FormatException(id + ": unknown precondition \"" + t.Precondition + "\".");
            if (t.Satisfied != null && !Handlers.SatisfiedExists(t.Satisfied))
                throw new FormatException(id + ": unknown check \"" + t.Satisfied + "\".");
            return t;
        }

        private static string Require(Dictionary<string, object> o, string key, string owner)
        {
            string value = Json.Str(o, key);
            if (string.IsNullOrEmpty(value)) throw new FormatException(owner + ": \"" + key + "\" is missing.");
            return value;
        }
    }
}
