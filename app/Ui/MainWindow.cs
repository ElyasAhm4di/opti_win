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
            UseLayoutRounding = true;
            SetResourceReference(BackgroundProperty, "Bg");
            Content = new Shell(state);

            SourceInitialized += (s, e) => ApplyTitleBar();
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
                Theme.Apply(Application.Current.Resources, Theme.SystemIsDark(_state.Ops.Platform), Theme.SystemAccent(_state.Ops.Platform));
                Kit.Motion = SystemParameters.ClientAreaAnimation;
                ApplyTitleBar();
            }));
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

        public void BringToFront()
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
