using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace OptiWin.Ui
{
    /// <summary>The window. It follows the Windows theme and accent live, and re-reads settings when it regains focus.</summary>
    internal sealed class MainWindow : Window
    {
        private readonly AppState _state;
        private readonly Shell _shell;
        private DateTime _lastRefresh = DateTime.MinValue;

        public MainWindow(AppState state, string title)
        {
            _state = state;
            Title = title;
            // Comfortable by default, but never larger than the screen it opens on.
            Rect area = SystemParameters.WorkArea;
            Width = Math.Min(1120, Math.Max(760, area.Width - 32));
            Height = Math.Min(780, Math.Max(520, area.Height - 32));
            MinWidth = Math.Min(900, Width);
            MinHeight = Math.Min(560, Height);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            RestorePlacement();
            Closing += (s, e) => SavePlacement();
            UseLayoutRounding = true;
            SetResourceReference(BackgroundProperty, "Bg");
            _shell = new Shell(state);
            Content = _shell;

            SourceInitialized += (s, e) => { ApplyTitleBar(); ApplyBackdrop(); };
            Activated += OnActivated;
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
            Closed += (s, e) => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        }

        // Someone may have changed a setting in Windows itself while OptiWin was in the background.
        private async void OnActivated(object sender, EventArgs e)
        {
            if ((DateTime.UtcNow - _lastRefresh).TotalSeconds < 3) return;
            _lastRefresh = DateTime.UtcNow;
            try { await _state.RefreshAsync(); } catch (Exception) { }
        }

        private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color &&
                e.Category != UserPreferenceCategory.VisualStyle) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var windows = new OptiWin.Core.WindowsPlatform();
                Theme.Apply(Application.Current.Resources, Theme.SystemIsDark(windows), Theme.SystemAccent(windows), SystemParameters.HighContrast);
                Kit.Motion = SystemParameters.ClientAreaAnimation;
                ApplyTitleBar();
                ApplyBackdrop();
            }));
        }

        /// <summary>
        /// Windows 11 (22H2 and later): the window gets the Mica material, which picks up the
        /// colours of the wallpaper; the sidebar lets it show through, as in the Settings app.
        /// Anywhere else, or if Windows refuses, everything stays opaque.
        /// </summary>
        private void ApplyBackdrop()
        {
            bool mica = false;
            IntPtr handle = IntPtr.Zero;
            try
            {
                handle = new WindowInteropHelper(this).Handle;
                if (handle != IntPtr.Zero && !SystemParameters.HighContrast && new OptiWin.Core.WindowsPlatform().Build >= 22621)
                {
                    var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                    int backdrop = 2; // DWMSBT_MAINWINDOW: Mica
                    if (DwmExtendFrameIntoClientArea(handle, ref margins) == 0)
                    {
                        mica = DwmSetWindowAttribute(handle, 38 /* DWMWA_SYSTEMBACKDROP_TYPE */, ref backdrop, sizeof(int)) == 0;
                        if (!mica)
                        {
                            var none = new Margins();
                            DwmExtendFrameIntoClientArea(handle, ref none);
                        }
                    }
                }
            }
            catch (Exception) { mica = false; }

            try
            {
                HwndSource source = handle == IntPtr.Zero ? null : HwndSource.FromHwnd(handle);
                if (mica && source != null && source.CompositionTarget != null)
                    source.CompositionTarget.BackgroundColor = Colors.Transparent;
            }
            catch (Exception) { }

            if (mica) Background = Brushes.Transparent;
            else SetResourceReference(BackgroundProperty, "Bg");
            _shell.SeeThroughRail(mica);
        }

        private void ApplyTitleBar()
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                if (handle == IntPtr.Zero) return;
                int dark = Theme.Dark ? 1 : 0;
                // 20 on current Windows, 19 on the first Windows 10 builds that had it.
                if (DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
            }
            catch (Exception) { }
        }

        // ---- the window comes back where it was left ---------------------------------------

        private static string PlacementFile
        {
            get { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Program.LogPath), "window.json"); }
        }

        private void RestorePlacement()
        {
            try
            {
                if (!System.IO.File.Exists(PlacementFile)) return;
                var saved = OptiWin.Core.Json.ParseObject(System.IO.File.ReadAllText(PlacementFile));
                double left = Number(saved, "left"), top = Number(saved, "top"), width = Number(saved, "width"), height = Number(saved, "height");
                // Only if it is still on a screen: monitors get unplugged.
                var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                if (width < 400 || height < 300 || !screens.Contains(new Rect(left, top, Math.Min(width, 200), 40))) return;
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = left; Top = top;
                Width = Math.Min(width, screens.Width); Height = Math.Min(height, screens.Height);
                if (OptiWin.Core.Json.Bool(saved, "maximized")) WindowState = WindowState.Maximized;
            }
            catch (Exception) { }
        }

        private void SavePlacement()
        {
            try
            {
                Rect bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
                if (bounds.IsEmpty) return;
                var data = new System.Collections.Generic.Dictionary<string, object>
                {
                    { "left", bounds.Left }, { "top", bounds.Top }, { "width", bounds.Width }, { "height", bounds.Height },
                    { "maximized", WindowState == WindowState.Maximized },
                };
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PlacementFile));
                System.IO.File.WriteAllText(PlacementFile, OptiWin.Core.Json.Write(data));
            }
            catch (Exception) { }
        }

        private static double Number(System.Collections.Generic.Dictionary<string, object> o, string key)
        {
            object v;
            return o.TryGetValue(key, out v) ? Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture) : 0;
        }

        public void BringToFront()
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct Margins
        {
            public int Left, Right, Top, Bottom;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
    }
}
