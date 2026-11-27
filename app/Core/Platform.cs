using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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

    /// <summary>What a program file says about itself.</summary>
    public sealed class AppIdentity
    {
        public string Description;
        public string Company;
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

        /// <summary>Names of the values stored in a registry key (empty when the key does not exist).</summary>
        string[] RegValueNames(string path);

        /// <summary>Files of a folder matching a pattern such as "*.lnk" (empty when the folder does not exist).</summary>
        string[] ListFiles(string directory, string pattern);

        string UserStartupFolder { get; }
        string CommonStartupFolder { get; }

        /// <summary>Where a shortcut (.lnk) points, or null.</summary>
        string ShortcutTarget(string shortcut);

        /// <summary>The name and publisher written inside a program file, or null.</summary>
        AppIdentity Describe(string program);

        /// <summary>Replaces %ProgramFiles%, %USERPROFILE% and the like.</summary>
        string Expand(string text);

        /// <summary>Antivirus programs Windows reports as switched on (empty on Windows Server).</summary>
        string[] ActiveAntivirus();

        string GetWallpaper();
        void SetWallpaper(string path);

        /// <summary>Whether the taskbar hides itself, or null when the taskbar is not available.</summary>
        bool? TaskbarAutoHide();
        void SetTaskbarAutoHide(bool on);

        /// <summary>Width and height of the main screen, in pixels.</summary>
        int[] ScreenSize();

        /// <summary>Starts a program with administrator rights in its own visible window and waits for it. Returns its exit code.</summary>
        int RunElevatedVisible(string exe, string arguments);

        /// <summary>Opens a page of Windows Settings (ms-settings:...) or another address, as a click on a link would.</summary>
        void OpenUri(string uri);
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

        private static bool OnProcessPath(string exe)
        {
            foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try { if (File.Exists(Path.Combine(dir.Trim().Trim('"'), exe))) return true; }
                catch (Exception) { }
            }
            return false;
        }

        public string FindOnPath(string exe)
        {
            // The PATH this process started with, then the one Windows has now: a program installed
            // a moment ago (Git, for example) is found without restarting OptiWin.
            string paths = (Environment.GetEnvironmentVariable("PATH") ?? "") + ";" +
                           Environment.ExpandEnvironmentVariables(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine) ?? "") + ";" +
                           Environment.ExpandEnvironmentVariables(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) ?? "");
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
            // A program installed after OptiWin started is not on this process's PATH yet.
            if (!Path.IsPathRooted(exe) && !OnProcessPath(exe)) exe = FindOnPath(exe) ?? exe;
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

        // ---- startup apps, programs ---------------------------------------------------------

        public string[] RegValueNames(string path)
        {
            string sub;
            using (RegistryKey root = OpenBase(path, out sub))
            using (RegistryKey key = root.OpenSubKey(sub, false))
                return key == null ? new string[0] : key.GetValueNames();
        }

        public string[] ListFiles(string directory, string pattern)
        {
            try { return Directory.Exists(directory) ? Directory.GetFiles(directory, pattern) : new string[0]; }
            catch (Exception) { return new string[0]; }
        }

        public string UserStartupFolder { get { return Environment.GetFolderPath(Environment.SpecialFolder.Startup); } }
        public string CommonStartupFolder { get { return Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup); } }

        public string ShortcutTarget(string shortcut)
        {
            object shell = null, link = null;
            try
            {
                Type type = Type.GetTypeFromProgID("WScript.Shell");
                if (type == null) return null;
                shell = Activator.CreateInstance(type);
                link = type.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { shortcut });
                string target = link.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, link, null) as string;
                return string.IsNullOrEmpty(target) ? null : target;
            }
            catch (Exception) { return null; }
            finally
            {
                if (link != null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
            }
        }

        public AppIdentity Describe(string program)
        {
            try
            {
                if (string.IsNullOrEmpty(program) || !File.Exists(program)) return null;
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(program);
                return new AppIdentity { Description = Clean(info.FileDescription) ?? Clean(info.ProductName), Company = Clean(info.CompanyName) };
            }
            catch (Exception) { return null; }
        }

        private static string Clean(string text)
        {
            string s = (text ?? "").Trim();
            return s.Length == 0 ? null : s;
        }

        public string Expand(string text) { return Environment.ExpandEnvironmentVariables(text ?? ""); }

        public string[] ActiveAntivirus()
        {
            var names = new List<string>();
            try
            {
                using (var searcher = new System.Management.ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct"))
                using (System.Management.ManagementObjectCollection products = searcher.Get())
                {
                    foreach (System.Management.ManagementBaseObject product in products)
                    {
                        using (product)
                        {
                            uint state = Convert.ToUInt32(product["productState"]);
                            string name = Convert.ToString(product["displayName"]);
                            // The middle byte of the state says whether real-time protection is on.
                            if ((state & 0xF000) == 0x1000 && !string.IsNullOrEmpty(name) && !names.Contains(name)) names.Add(name);
                        }
                    }
                }
            }
            catch (Exception) { } // Windows Server has no Security Center.
            return names.ToArray();
        }

        // ---- wallpaper, taskbar, screen -----------------------------------------------------

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(uint action, uint param, StringBuilder value, uint winIni);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SystemParametersInfo")]
        private static extern bool SystemParametersInfoSet(uint action, uint param, string value, uint winIni);

        public string GetWallpaper()
        {
            var path = new StringBuilder(1024);
            return SystemParametersInfo(0x0073 /* SPI_GETDESKWALLPAPER */, (uint)path.Capacity, path, 0) ? path.ToString() : "";
        }

        public void SetWallpaper(string path)
        {
            // Saved in the profile and announced to every window, as the Settings app does.
            if (!SystemParametersInfoSet(0x0014 /* SPI_SETDESKWALLPAPER */, 0, path ?? "", 0x01 | 0x02))
                throw new InvalidOperationException("Windows did not accept the wallpaper.");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AppBarData
        {
            public int Size;
            public IntPtr Window;
            public uint CallbackMessage;
            public uint Edge;
            public int Left, Top, Right, Bottom;
            public IntPtr Param;
        }

        [DllImport("shell32.dll")]
        private static extern IntPtr SHAppBarMessage(uint message, ref AppBarData data);

        private static AppBarData Taskbar()
        {
            return new AppBarData { Size = Marshal.SizeOf(typeof(AppBarData)), Window = FindWindow("Shell_TrayWnd", null) };
        }

        public bool? TaskbarAutoHide()
        {
            AppBarData data = Taskbar();
            if (data.Window == IntPtr.Zero) return null;
            return (SHAppBarMessage(0x4 /* ABM_GETSTATE */, ref data).ToInt64() & 0x1 /* ABS_AUTOHIDE */) != 0;
        }

        public void SetTaskbarAutoHide(bool on)
        {
            AppBarData data = Taskbar();
            if (data.Window == IntPtr.Zero) throw new InvalidOperationException("The taskbar is not available right now. Try again in a moment.");
            // The same switch as Settings > Personalization > Taskbar > Automatically hide the taskbar.
            data.Param = (IntPtr)(on ? 0x1 /* ABS_AUTOHIDE */ : 0x2 /* ABS_ALWAYSONTOP */);
            SHAppBarMessage(0xA /* ABM_SETSTATE */, ref data);
            for (int i = 0; i < 20 && TaskbarAutoHide() != on; i++) System.Threading.Thread.Sleep(100);
            if (TaskbarAutoHide() != on) throw new InvalidOperationException("Windows did not change the taskbar.");

            // File Explorer reads the choice back from here when it starts, so it also survives a
            // restart of File Explorer that comes right after (byte 8, bit 0: hide automatically).
            try
            {
                const string stuck = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3";
                RegValue saved = RegGet(stuck, "Settings");
                var bytes = saved == null ? null : saved.Value as byte[];
                if (bytes != null && bytes.Length > 8)
                {
                    bytes = (byte[])bytes.Clone();
                    bytes[8] = (byte)(on ? bytes[8] | 0x1 : bytes[8] & ~0x1);
                    RegSet(stuck, "Settings", RegKind.Binary, bytes);
                }
            }
            catch (Exception) { } // The live change above is what matters; this only makes it last.
        }

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        public int[] ScreenSize() { return new[] { GetSystemMetrics(0), GetSystemMetrics(1) }; }

        public int RunElevatedVisible(string exe, string arguments)
        {
            var info = new ProcessStartInfo(exe, arguments) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Normal };
            try
            {
                using (Process process = Process.Start(info))
                {
                    if (process == null) throw new InvalidOperationException("Windows could not start " + exe + ".");
                    process.WaitForExit();
                    return process.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                if (error.NativeErrorCode == 1223) throw new InvalidOperationException("Administrator permission was declined.");
                throw new InvalidOperationException(error.Message);
            }
        }

        public void OpenUri(string uri)
        {
            try { using (Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })) { } }
            catch (Exception) { } // Nothing to open it with: the link simply does nothing.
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

        public readonly Dictionary<string, string> Shortcuts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, AppIdentity> Identities = new Dictionary<string, AppIdentity>(StringComparer.OrdinalIgnoreCase);
        public string[] Antivirus = new string[0];
        public string Wallpaper = @"C:\Windows\Web\Wallpaper\Windows\img0.jpg";
        public bool? AutoHide = false;
        public int[] Screen = { 1920, 1080 };
        public Func<string, string, int> ElevatedRunner;

        public string[] RegValueNames(string path)
        {
            Dictionary<string, RegValue> key;
            return _keys.TryGetValue(path, out key) ? key.Keys.ToArray() : new string[0];
        }

        public string[] ListFiles(string directory, string pattern)
        {
            string folder = directory.TrimEnd('\\', '/');
            string suffix = pattern.TrimStart('*');
            return Files.Keys.Where(f =>
            {
                int cut = f.LastIndexOfAny(new[] { '\\', '/' });
                return cut > 0 && string.Equals(f.Substring(0, cut), folder, StringComparison.OrdinalIgnoreCase) &&
                       f.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
            }).ToArray();
        }

        public string UserStartupFolder { get { return @"C:\Users\demo\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup"; } }
        public string CommonStartupFolder { get { return @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\StartUp"; } }

        public string ShortcutTarget(string shortcut)
        {
            string target;
            return Shortcuts.TryGetValue(shortcut, out target) ? target : null;
        }

        public AppIdentity Describe(string program)
        {
            AppIdentity identity;
            return program != null && Identities.TryGetValue(program, out identity) ? identity : null;
        }

        public string Expand(string text)
        {
            string s = text ?? "";
            var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "%ProgramFiles%", @"C:\Program Files" }, { "%ProgramFiles(x86)%", @"C:\Program Files (x86)" },
                { "%LOCALAPPDATA%", LocalAppData }, { "%APPDATA%", @"C:\Users\demo\AppData\Roaming" },
                { "%USERPROFILE%", @"C:\Users\demo" }, { "%windir%", @"C:\Windows" }, { "%SystemRoot%", @"C:\Windows" },
            };
            foreach (var pair in known)
                s = System.Text.RegularExpressions.Regex.Replace(s, System.Text.RegularExpressions.Regex.Escape(pair.Key), pair.Value.Replace("$", "$$"), System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return s;
        }

        public string[] ActiveAntivirus() { return Antivirus; }
        public string GetWallpaper() { return Wallpaper; }
        public void SetWallpaper(string path) { Wallpaper = path ?? ""; }
        public bool? TaskbarAutoHide() { return AutoHide; }

        public void SetTaskbarAutoHide(bool on)
        {
            if (AutoHide == null) throw new InvalidOperationException("The taskbar is not available right now. Try again in a moment.");
            AutoHide = on;
        }

        public int[] ScreenSize() { return Screen; }

        public int RunElevatedVisible(string exe, string arguments)
        {
            Commands.Add("elevated: " + exe + " " + arguments);
            return ElevatedRunner == null ? 0 : ElevatedRunner(exe, arguments);
        }

        public void OpenUri(string uri) { Commands.Add("open: " + uri); }
    }
}
