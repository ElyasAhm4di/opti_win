using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace OptiWin.Core
{
    public enum RegKind { String, ExpandString, DWord, QWord, MultiString, Binary, Unknown }

    /// <summary>A registry value. DWord and QWord are held as long, MultiString as string[], Binary as byte[].</summary>
    public sealed class RegValue
    {
        public RegKind Kind;
        public object Value;

        public RegValue(RegKind kind, object value) { Kind = kind; Value = value; }
    }

    public sealed class ProcessResult
    {
        public int ExitCode;
        public string Output = "";
        public bool Started;
    }

    /// <summary>
    /// Everything the engine needs from the machine. The real implementation talks to Windows;
    /// the in-memory one backs the tests and the demo mode, so neither can touch a real PC.
    /// Registry paths look like "HKCU\Software\..." or "HKLM\SOFTWARE\...".
    /// </summary>
    public interface IPlatform
    {
        RegValue RegGet(string path, string name);
        void RegSet(string path, string name, RegKind kind, object value);
        void RegDeleteValue(string path, string name);
        bool RegKeyExists(string path);
        bool RegKeyIsEmpty(string path);
        void RegDeleteKey(string path);
        string[] RegSubKeyNames(string path);

        int Build { get; }
        bool IsAdmin { get; }
        string LocalAppData { get; }
        string Documents { get; }
        string StateDirectory { get; }
        DateTime Now { get; }

        bool FileExists(string path);
        string ReadFile(string path);
        void WriteFile(string path, string text, bool withBom);
        void DeleteFile(string path);
        string[] Directories(string path, string pattern);

        string FindOnPath(string exe);
        ProcessResult Run(string exe, string arguments, int timeoutMs);
        void RestartExplorer();

        /// <summary>Whether the desktop shows its icons, or null when the desktop is not available.</summary>
        bool? DesktopIconsVisible();

        /// <summary>The same command as right-click on the desktop &gt; View &gt; Show desktop icons.</summary>
        void ToggleDesktopIcons();
    }

    public static class RegPath
    {
        public static string Parent(string path)
        {
            int i = path.LastIndexOf('\\');
            return i < 0 ? null : path.Substring(0, i);
        }

        public static string Hive(string path)
        {
            int i = path.IndexOf('\\');
            return i < 0 ? path : path.Substring(0, i);
        }

        public static string SubKey(string path)
        {
            int i = path.IndexOf('\\');
            return i < 0 ? "" : path.Substring(i + 1);
        }
    }

    // =========================================================================================
    // Windows
    // =========================================================================================

    public sealed class WindowsPlatform : IPlatform
    {
        /// <summary>
        /// When OptiWin relaunches itself as administrator, "HKCU" must stay the hive of the person
        /// who started it, even if the elevation used another account. This is that person's SID.
        /// </summary>
        public string TargetSid;

        private string _stateDirectory;
        private int _build;

        private RegistryKey OpenBase(string path, out string subKey)
        {
            string hive = RegPath.Hive(path);
            subKey = RegPath.SubKey(path);
            if (hive == "HKLM") return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            if (hive != "HKCU") throw new ArgumentException("Unsupported registry hive: " + hive);
            if (string.IsNullOrEmpty(TargetSid)) return RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            subKey = TargetSid + "\\" + subKey;
            return RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64);
        }

        public RegValue RegGet(string path, string name)
        {
            string sub;
            using (RegistryKey root = OpenBase(path, out sub))
            using (RegistryKey key = root.OpenSubKey(sub, false))
            {
                if (key == null) return null;
                bool found = false;
                foreach (string existing in key.GetValueNames())
                    if (string.Equals(existing, name, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
                if (!found) return null;

                object raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                switch (key.GetValueKind(name))
                {
                    case RegistryValueKind.String: return new RegValue(RegKind.String, raw as string ?? "");
                    case RegistryValueKind.ExpandString: return new RegValue(RegKind.ExpandString, raw as string ?? "");
                    case RegistryValueKind.DWord: return new RegValue(RegKind.DWord, (long)Convert.ToInt32(raw));
                    case RegistryValueKind.QWord: return new RegValue(RegKind.QWord, Convert.ToInt64(raw));
                    case RegistryValueKind.MultiString: return new RegValue(RegKind.MultiString, raw as string[] ?? new string[0]);
                    case RegistryValueKind.Binary: return new RegValue(RegKind.Binary, raw as byte[] ?? new byte[0]);
                    default: return new RegValue(RegKind.Unknown, raw);
                }
            }
        }

        public void RegSet(string path, string name, RegKind kind, object value)
        {
            string sub;
            using (RegistryKey root = OpenBase(path, out sub))
            using (RegistryKey key = root.CreateSubKey(sub))
            {
                if (key == null) throw new InvalidOperationException("Could not open " + path);
                switch (kind)
                {
                    case RegKind.String: key.SetValue(name, Convert.ToString(value) ?? "", RegistryValueKind.String); break;
                    case RegKind.ExpandString: key.SetValue(name, Convert.ToString(value) ?? "", RegistryValueKind.ExpandString); break;
                    case RegKind.DWord: key.SetValue(name, unchecked((int)Convert.ToInt64(value)), RegistryValueKind.DWord); break;
                    case RegKind.QWord: key.SetValue(name, Convert.ToInt64(value), RegistryValueKind.QWord); break;
                    case RegKind.MultiString: key.SetValue(name, (string[])value, RegistryValueKind.MultiString); break;
                    case RegKind.Binary: key.SetValue(name, (byte[])value, RegistryValueKind.Binary); break;
                    default: throw new NotSupportedException("Cannot write a registry value of this type.");
                }
            }
        }

        public void RegDeleteValue(string path, string name)
        {
            string sub;
            using (RegistryKey root = OpenBase(path, out sub))
            using (RegistryKey key = root.OpenSubKey(sub, true))
            {
                if (key != null) key.DeleteValue(name, false);
            }
        }

        public bool RegKeyExists(string path)
        {
            string sub;
            using (RegistryKey root = OpenBase(path, out sub))
            using (RegistryKey key = root.OpenSubKey(sub, false))
                return key != null;
        }

        public bool RegKeyIsEmpty(string path)
        {
            string sub;
            using (RegistryKey root = OpenBase(path, out sub))
            using (RegistryKey key = root.OpenSubKey(sub, false))
                return key == null || (key.SubKeyCount == 0 && key.ValueCount == 0);
        }

        public void RegDeleteKey(string path)
        {
            string sub;
            using (RegistryKey root = OpenBase(path, out sub))
                root.DeleteSubKeyTree(sub, false);
        }

        public string[] RegSubKeyNames(string path)
        {
            string sub;
            using (RegistryKey root = OpenBase(path, out sub))
            using (RegistryKey key = root.OpenSubKey(sub, false))
                return key == null ? new string[0] : key.GetSubKeyNames();
        }

        public int Build
        {
            get
            {
                if (_build != 0) return _build;
                RegValue v = RegGet(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber");
                int parsed;
                _build = v != null && int.TryParse(Convert.ToString(v.Value), out parsed) ? parsed : Environment.OSVersion.Version.Build;
                return _build;
            }
        }

        public bool IsAdmin
        {
            get
            {
                using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
                    return new System.Security.Principal.WindowsPrincipal(identity)
                        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
        }

        public string LocalAppData { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        public string Documents { get { return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); } }
        public DateTime Now { get { return DateTime.Now; } }

        public string StateDirectory
        {
            get { return _stateDirectory ?? Path.Combine(LocalAppData, "OptiWin"); }
            set { _stateDirectory = value; }
        }

        public bool FileExists(string path) { return File.Exists(path); }
        public string ReadFile(string path) { return File.Exists(path) ? File.ReadAllText(path) : null; }

        public void WriteFile(string path, string text, bool withBom)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, text, new UTF8Encoding(withBom));
        }

        public void DeleteFile(string path) { if (File.Exists(path)) File.Delete(path); }

        public string[] Directories(string path, string pattern)
        {
            try { return Directory.Exists(path) ? Directory.GetDirectories(path, pattern) : new string[0]; }
            catch (Exception) { return new string[0]; }
        }

        public string FindOnPath(string exe)
        {
            string paths = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in paths.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string candidate = Path.Combine(dir.Trim().Trim('"'), exe);
                    if (File.Exists(candidate)) return candidate;
                }
                catch (Exception) { }
            }
            return null;
        }

        public ProcessResult Run(string exe, string arguments, int timeoutMs)
        {
            var result = new ProcessResult();
            var info = new ProcessStartInfo(exe, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            try
            {
                using (Process process = Process.Start(info))
                {
                    if (process == null) return result;
                    result.Started = true;
                    var output = new StringBuilder();
                    process.OutputDataReceived += (s, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                    process.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (!process.WaitForExit(timeoutMs))
                    {
                        try { process.Kill(); } catch (Exception) { }
                        result.ExitCode = -1;
                        result.Output = "Timed out.";
                        return result;
                    }
                    process.WaitForExit();
                    result.ExitCode = process.ExitCode;
                    lock (output) result.Output = output.ToString();
                }
            }
            catch (Exception error)
            {
                result.ExitCode = -1;
                result.Output = error.Message;
            }
            return result;
        }

        // ---- desktop icons --------------------------------------------------------------------

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string title);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        /// <summary>The window that holds the desktop icons, under Progman or, with some wallpapers, a WorkerW.</summary>
        private static IntPtr DesktopView()
        {
            IntPtr view = FindWindowEx(FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null);
            IntPtr worker = IntPtr.Zero;
            while (view == IntPtr.Zero && (worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
                view = FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
            return view;
        }

        public bool? DesktopIconsVisible()
        {
            IntPtr view = DesktopView();
            if (view == IntPtr.Zero) return null;
            IntPtr list = FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
            return list == IntPtr.Zero ? (bool?)null : IsWindowVisible(list);
        }

        public void ToggleDesktopIcons()
        {
            IntPtr view = DesktopView();
            if (view == IntPtr.Zero) throw new InvalidOperationException("The desktop is not available right now. Try again in a moment.");
            bool? before = DesktopIconsVisible();
            SendMessage(view, 0x0111 /* WM_COMMAND */, (IntPtr)0x7402 /* Show desktop icons */, IntPtr.Zero);
            for (int i = 0; i < 30 && DesktopIconsVisible() == before; i++) System.Threading.Thread.Sleep(100);
            if (DesktopIconsVisible() == before) throw new InvalidOperationException("Windows did not show or hide the desktop icons.");
        }

        public void RestartExplorer()
        {
            foreach (Process p in Process.GetProcessesByName("explorer"))
            {
                try { p.Kill(); } catch (Exception) { }
                p.Dispose();
            }
            // Windows restarts the shell by itself; only step in if it has not after a moment.
            for (int i = 0; i < 30; i++)
            {
                System.Threading.Thread.Sleep(100);
                if (Process.GetProcessesByName("explorer").Length > 0) return;
            }
            try { Process.Start("explorer.exe"); } catch (Exception) { }
        }
    }

    // =========================================================================================
    // In memory (tests and demo mode)
    // =========================================================================================

    public sealed class MemoryPlatform : IPlatform
    {
        private readonly Dictionary<string, Dictionary<string, RegValue>> _keys =
            new Dictionary<string, Dictionary<string, RegValue>>(StringComparer.OrdinalIgnoreCase);

        public readonly Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> OnPath = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Commands = new List<string>();

        /// <summary>Stands in for running a program: receives "exe arguments", returns its result.</summary>
        public Func<string, string, ProcessResult> Runner;

        /// <summary>Lets a test make a registry write fail, as Windows does without the right permission.</summary>
        public Func<string, string, bool> DenyWrite;

        public int BuildNumber = 22631;
        public bool Admin;
        public int ExplorerRestarts;
        public DateTime Clock = new DateTime(2026, 11, 15, 9, 30, 0);

        public MemoryPlatform()
        {
            // Hives always exist.
            _keys["HKCU"] = NewKey();
            _keys["HKLM"] = NewKey();
        }

        private static Dictionary<string, RegValue> NewKey()
        {
            return new Dictionary<string, RegValue>(StringComparer.OrdinalIgnoreCase);
        }

        private void EnsureKey(string path)
        {
            for (string p = path; p != null && !_keys.ContainsKey(p); p = RegPath.Parent(p)) _keys[p] = NewKey();
        }

        public RegValue RegGet(string path, string name)
        {
            Dictionary<string, RegValue> key;
            RegValue value;
            return _keys.TryGetValue(path, out key) && key.TryGetValue(name, out value) ? value : null;
        }

        public void RegSet(string path, string name, RegKind kind, object value)
        {
            if (DenyWrite != null && DenyWrite(path, name)) throw new UnauthorizedAccessException("Access to the registry key is denied.");
            EnsureKey(path);
            if (kind == RegKind.DWord || kind == RegKind.QWord) value = Convert.ToInt64(value);
            _keys[path][name] = new RegValue(kind, value);
        }

        public void RegDeleteValue(string path, string name)
        {
            Dictionary<string, RegValue> key;
            if (_keys.TryGetValue(path, out key)) key.Remove(name);
        }

        public bool RegKeyExists(string path) { return _keys.ContainsKey(path); }

        public bool RegKeyIsEmpty(string path)
        {
            Dictionary<string, RegValue> key;
            if (!_keys.TryGetValue(path, out key)) return true;
            return key.Count == 0 && RegSubKeyNames(path).Length == 0;
        }

        public void RegDeleteKey(string path)
        {
            string prefix = path + "\\";
            foreach (string existing in _keys.Keys.ToList())
                if (string.Equals(existing, path, StringComparison.OrdinalIgnoreCase) ||
                    existing.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    _keys.Remove(existing);
        }

        public string[] RegSubKeyNames(string path)
        {
            string prefix = path + "\\";
            return _keys.Keys
                .Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && k.IndexOf('\\', prefix.Length) < 0)
                .Select(k => k.Substring(prefix.Length))
                .ToArray();
        }

        public int Build { get { return BuildNumber; } }
        public bool IsAdmin { get { return Admin; } }
        public string LocalAppData { get { return @"C:\Users\demo\AppData\Local"; } }
        public string Documents { get { return @"C:\Users\demo\Documents"; } }
        public string StateDirectory { get { return @"C:\Users\demo\AppData\Local\OptiWin"; } }
        public DateTime Now { get { return Clock; } }

        public bool FileExists(string path) { return Files.ContainsKey(path); }

        public string ReadFile(string path)
        {
            string text;
            return Files.TryGetValue(path, out text) ? text : null;
        }

        public void WriteFile(string path, string text, bool withBom) { Files[path] = text; }
        public void DeleteFile(string path) { Files.Remove(path); }

        public string[] Directories(string path, string pattern)
        {
            string prefix = Path.Combine(path, pattern.TrimEnd('*'));
            return Folders.Where(f => f.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
        }

        public string FindOnPath(string exe) { return OnPath.Contains(exe) ? @"C:\Tools\" + exe : null; }

        public ProcessResult Run(string exe, string arguments, int timeoutMs)
        {
            Commands.Add(exe + " " + arguments);
            if (Runner != null) return Runner(exe, arguments);
            return new ProcessResult { Started = true, ExitCode = 0 };
        }

        public void RestartExplorer() { ExplorerRestarts++; }

        /// <summary>Null stands for "no desktop" (for example, File Explorer restarting).</summary>
        public bool? DesktopIcons = true;

        public bool? DesktopIconsVisible() { return DesktopIcons; }

        public void ToggleDesktopIcons()
        {
            if (DesktopIcons == null) throw new InvalidOperationException("The desktop is not available right now. Try again in a moment.");
            DesktopIcons = !DesktopIcons;
        }
    }
}
