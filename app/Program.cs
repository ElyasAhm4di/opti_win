using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using OptiWin.Core;
using OptiWin.Ui;

namespace OptiWin
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                // Jobs without a window: the elevated helper, and the tools the build pipeline runs.
                if (args.Length >= 3 && args[0] == "--elevated") return WindowsElevator.RunElevated(args);
                if (args.Length >= 2 && args[0] == "--selftest") return SelfTest.Run(args[1]);
                if (args.Length >= 2 && args[0] == "--selftest-explorer") return SelfTest.RestartExplorer(args[1]);
                if (args.Length >= 2 && args[0] == "--selftest-visual") return VisualTest.Run(args[1]);
                if (args.Length >= 2 && args[0] == "--screenshots") return Screenshots.Run(args[1], args.Contains("--real"));
                return RunApp(args.Contains("--demo"));
            }
            catch (Exception error)
            {
                Log(error.ToString());
                bool tool = args.Length > 0 && args[0].StartsWith("--", StringComparison.Ordinal) && args[0] != "--demo";
                if (!tool)
                    MessageBox.Show("OptiWin ran into a problem and has to close.\n\n" + error.Message + "\n\nDetails were saved to:\n" + LogPath,
                        "OptiWin", MessageBoxButton.OK, MessageBoxImage.Warning);
                return 1;
            }
        }

        private static int RunApp(bool demo)
        {
            // One window is enough: a second launch brings the first one forward.
            bool first;
            using (var mutex = new Mutex(true, demo ? "OptiWin.Demo.SingleInstance" : "OptiWin.SingleInstance", out first))
            {
                if (!first)
                {
                    ActivateOther();
                    return 0;
                }

                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.DispatcherUnhandledException += (s, e) =>
                {
                    Log(e.Exception.ToString());
                    e.Handled = true;
                    MessageBox.Show("Something went wrong, but OptiWin is still running.\n\n" + e.Exception.Message + "\n\nDetails were saved to:\n" + LogPath,
                        "OptiWin", MessageBoxButton.OK, MessageBoxImage.Warning);
                };

                Handlers.WallpaperRenderer = Wallpapers.RenderToFile;
                Operations ops;
                if (demo) ops = Demo.Create(false);
                else
                {
                    var platform = new WindowsPlatform();
                    Catalog catalog = Catalog.LoadEmbedded(Assembly.GetExecutingAssembly());
                    Startup.AddTo(catalog, platform);
                    ops = new Operations(new Engine(platform, catalog), new WindowsElevator(platform));
                }

                Kit.InstallStyles(app.Resources);
                IPlatform real = new WindowsPlatform();
                Theme.Apply(app.Resources, Theme.SystemIsDark(real), Theme.SystemAccent(real), SystemParameters.HighContrast);
                Kit.Motion = SystemParameters.ClientAreaAnimation;

                var state = new AppState(ops);
                state.Load();
                var window = new MainWindow(state, demo ? "OptiWin (demo: nothing is changed on this PC)" : "OptiWin");
                // Asking Windows about antivirus programs takes a moment: done once the window is up.
                window.ContentRendered += async (s, e) => { try { await state.LoadAntivirusAsync(); } catch (Exception) { } };
                return app.Run(window);
            }
        }

        private static void ActivateOther()
        {
            try
            {
                int me = Process.GetCurrentProcess().Id;
                foreach (Process other in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName))
                {
                    if (other.Id == me || other.MainWindowHandle == IntPtr.Zero) continue;
                    ShowWindow(other.MainWindowHandle, 9); // restore if minimised
                    SetForegroundWindow(other.MainWindowHandle);
                    return;
                }
            }
            catch (Exception) { }
        }

        internal static string LogPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OptiWin", "optiwin.log"); }
        }

        internal static void Log(string message)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                File.AppendAllText(LogPath, DateTime.Now.ToString("s") + "  " + message + Environment.NewLine);
            }
            catch (Exception) { }
        }

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr handle);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr handle, int command);
    }
}
