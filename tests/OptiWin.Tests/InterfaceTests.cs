using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using OptiWin.Core;
using OptiWin.Ui;

namespace OptiWin.Tests
{
    // Parts of the interface are text that the compiler cannot check: control templates, icon
    // outlines, and the colour, style and icon names used from C#. A typo there would only show
    // when the app runs, so these tests catch it here.
    internal static partial class Tests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static string RepoRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (Directory.Exists(Path.Combine(dir.FullName, "app", "Ui"))) return dir.FullName;
            throw new Exception("Could not find the repository root.");
        }

        private static HashSet<string> StyleKeys()
        {
            return new HashSet<string>(XDocument.Parse(Xaml.Styles).Root.Elements()
                .Select(e => e.Attribute(X + "Key")).Where(a => a != null).Select(a => a.Value));
        }

        private static void TestControlTemplatesAreWellFormed()
        {
            var seen = new HashSet<string>();
            foreach (XElement element in XDocument.Parse(Xaml.Styles).Root.Elements())
            {
                string text = element.ToString();
                foreach (Match m in Regex.Matches(text, @"\{StaticResource (\w+)\}"))
                    Check(seen.Contains(m.Groups[1].Value), "style " + m.Groups[1].Value + " is defined before it is used");
                foreach (Match m in Regex.Matches(text, @"\{DynamicResource (\w+)\}"))
                    Check(Xaml.ThemeKeys.Contains(m.Groups[1].Value), "colour " + m.Groups[1].Value + " exists in the theme");
                XAttribute key = element.Attribute(X + "Key");
                if (key != null) Check(seen.Add(key.Value), "style key " + key.Value + " is unique");
            }
            foreach (string needed in new[] { "Btn", "BtnAccent", "BtnBig", "Ghost", "Plain", "Link", "Nav", "Switch", "Check", "Search" })
                Check(seen.Contains(needed), "style " + needed + " exists");
        }

        private static void TestIconsAreValidOutlines()
        {
            foreach (KeyValuePair<string, string> icon in Xaml.Icons)
            {
                Check(icon.Value.StartsWith("M ", StringComparison.Ordinal), icon.Key + " starts with a move");
                foreach (string token in icon.Value.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    double number;
                    bool command = token.Length == 1 && "MLHVCAZmlhvcaz".IndexOf(token[0]) >= 0;
                    bool numeric = double.TryParse(token, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number);
                    Check(command || numeric, icon.Key + ": '" + token + "' is a command or a number");
                }
            }
            foreach (string key in Catalog.ModuleKeys)
                Check(Xaml.ModuleIcons.ContainsKey(key) && Xaml.Icons.ContainsKey(Xaml.ModuleIcons[key]), key + " has an icon");
        }

        private static void TestNamesUsedFromCodeExist()
        {
            HashSet<string> styles = StyleKeys();
            string code = string.Join("\n", Directory.GetFiles(Path.Combine(RepoRoot(), "app"), "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
                .Select(File.ReadAllText));

            int checkedNames = 0;
            Action<string, Func<string, bool>, string> each = (pattern, valid, what) =>
            {
                foreach (Match m in Regex.Matches(code, pattern))
                {
                    checkedNames++;
                    Check(valid(m.Groups[1].Value), what + " '" + m.Groups[1].Value + "' exists");
                }
            };
            const string Q = "\"";
            each(@"\.Paint\([\w.]+, " + Q + @"(\w+)" + Q + @"\)", Xaml.ThemeKeys.Contains, "colour");
            each(@"SetResourceReference\([\w.]+, " + Q + @"(\w+)" + Q + @"\)", Xaml.ThemeKeys.Contains, "colour");
            each(@"Kit\.Text\([^;\n]*?, \d+, " + Q + @"(\w+)" + Q, Xaml.ThemeKeys.Contains, "colour");
            each(@"Kit\.Icon\(" + Q + @"\w+" + Q + @", \d+, " + Q + @"(\w+)" + Q + @"\)", Xaml.ThemeKeys.Contains, "colour");
            each(@"Kit\.Icon\(" + Q + @"(\w+)" + Q, Xaml.Icons.ContainsKey, "icon");
            each(@"Kit\.Style\(" + Q + @"(\w+)" + Q + @"\)", styles.Contains, "style");
            each(@"Kit\.Button\([^;\n]*?, " + Q + @"(Btn\w*|Link|Ghost|Plain)" + Q + ",", styles.Contains, "style");
            Check(checkedNames > 100, "the patterns still match the code (" + checkedNames + " names checked)");

            string previews = File.ReadAllText(Path.Combine(RepoRoot(), "app", "Ui", "Previews.cs"));
            foreach (TweakDef t in Catalog.Tweaks.Where(t => t.Preview != null))
                Check(previews.Contains("{ " + Q + t.Preview + Q + ","), t.Id + ": sketch '" + t.Preview + "' is drawn");
        }
    }
}
