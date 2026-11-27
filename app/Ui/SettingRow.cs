using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using OptiWin.Core;

namespace OptiWin.Ui
{
    /// <summary>
    /// One setting: what you gain, a control that acts at once, and a panel that unfolds to show
    /// exactly what is changed. The control depends on the kind of setting: a switch when it can
    /// be undone, a button when it installs, uninstalls or fixes something.
    /// </summary>
    internal sealed class SettingRow : Grid
    {
        private readonly Shell _shell;
        private readonly AppState _s;
        private readonly TweakDef _t;
        private readonly bool _last;

        private readonly Button _main;
        private readonly StackPanel _control = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0) };
        private readonly ToggleSwitch _switch = new ToggleSwitch { VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _switchLabel;
        private readonly TextBlock _error;
        private readonly Border _detailHost = new Border { ClipToBounds = true, Visibility = Visibility.Collapsed };
        private readonly Border _flash;
        private readonly RotateTransform _chevronTurn = new RotateTransform();
        private string _controlKind;
        private bool _open;
        private bool _syncing;
        private bool _detailWide;
        private const double WideFrom = 680;

        public string Id { get { return _t.Id; } }

        public SettingRow(Shell shell, AppState state, TweakDef tweak, bool first, bool last)
        {
            _shell = shell;
            _s = state;
            _t = tweak;
            _last = last;

            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // The line: text on the left, control, then the chevron.
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

            _flash = new Border { Opacity = 0, IsHitTestVisible = false, CornerRadius = new CornerRadius(first ? 9 : 0, first ? 9 : 0, 0, 0) }.Paint(Border.BackgroundProperty, "AccentSoft");
            SetColumnSpan(_flash, 3);
            line.Children.Add(_flash);

            if (!first)
            {
                var separator = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false }.Paint(Border.BackgroundProperty, "Stroke");
                SetColumnSpan(separator, 3);
                line.Children.Add(separator);
            }

            var titleLine = new WrapPanel();
            TextBlock title = Kit.Text(tweak.Title, 14, "Text", true);
            title.Margin = new Thickness(0, 0, 10, 0);
            titleLine.Children.Add(title);
            if (tweak.Recommended)
            {
                var badge = new Border { CornerRadius = new CornerRadius(3), Padding = new Thickness(7, 0, 7, 1), VerticalAlignment = VerticalAlignment.Center }.Paint(Border.BackgroundProperty, "AccentSoft");
                badge.Child = Kit.Text("Recommended", 12);
                titleLine.Children.Add(badge);
            }
            TextBlock why = Kit.Text(tweak.Why, 13, "Text2");
            why.MaxWidth = 560;
            why.Margin = new Thickness(0, 2, 0, 0);

            var text = new StackPanel { Margin = new Thickness(16, 12, 8, 12), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(titleLine);
            text.Children.Add(why);

            // Apps show their own icon, wallpapers a small picture of themselves.
            object content = text;
            FrameworkElement picture = Shell.Picture(tweak, Shell.IsApp(tweak) ? 28 : 36, true);
            if (picture != null)
            {
                var withPicture = new DockPanel { LastChildFill = true };
                picture.Margin = new Thickness(16, 0, 0, 0);
                DockPanel.SetDock(picture, Dock.Left);
                withPicture.Children.Add(picture);
                text.Margin = new Thickness(12, 12, 8, 12);
                withPicture.Children.Add(text);
                content = withPicture;
            }

            _main = new Button { Style = Kit.Style("Plain"), Content = content, MinHeight = 64 };
            AutomationProperties.SetName(_main, tweak.Title);
            AutomationProperties.SetHelpText(_main, tweak.Why);
            _main.Click += (s, e) => SetOpen(!_open, true);
            line.Children.Add(_main);

            SetColumn(_control, 1);
            line.Children.Add(_control);

            FrameworkElement arrow = Kit.Icon("chevronDown");
            arrow.RenderTransformOrigin = new Point(0.5, 0.5);
            arrow.RenderTransform = _chevronTurn;
            var chevron = new Button { Style = Kit.Style("Ghost"), Content = arrow, Width = 28, Height = 28, Focusable = false, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(chevron, "Details");
            chevron.Click += (s, e) => SetOpen(!_open, true);
            SetColumn(chevron, 2);
            line.Children.Add(chevron);

            Children.Add(line);

            _error = Kit.Text("", 13, "Bad");
            _error.Margin = new Thickness(16, -4, 16, 12);
            _error.Visibility = Visibility.Collapsed;
            AutomationProperties.SetLiveSetting(_error, AutomationLiveSetting.Assertive);
            SetRow(_error, 1);
            Children.Add(_error);

            SetRow(_detailHost, 2);
            Children.Add(_detailHost);

            _switchLabel = Kit.Text("", 13, "Text2");
            _switchLabel.VerticalAlignment = VerticalAlignment.Center;
            _switchLabel.Margin = new Thickness(0, 0, 10, 0);
            AutomationProperties.SetName(_switch, tweak.Title + (tweak.Inverted ? ", starts with Windows" : "") + (NeedsShield ? " (asks for administrator permission)" : ""));
            ToolTipService.SetShowOnDisabled(_switch, true);
            // Checked/Unchecked rather than Click: screen readers and voice control flip the switch
            // without a click, and the setting must follow in that case too.
            RoutedEventHandler flipped = (s, e) =>
            {
                if (_syncing) return;
                // A startup app's switch says whether it starts; the setting is "kept from starting".
                bool wanted = (_switch.IsChecked == true) != _t.Inverted;
                if (_s.Busy.Contains(_t.Id)) { SetSwitch(_s.ShownOn(_t)); return; }
                _shell.Toggle(_t, wanted);
            };
            _switch.Checked += flipped;
            _switch.Unchecked += flipped;
            SizeChanged += (s, e) =>
            {
                if (_open && e.WidthChanged && (ActualWidth >= WideFrom) != _detailWide) _detailHost.Child = BuildDetail();
            };

            Update();
            if (_s.Expanded.Contains(tweak.Id)) SetOpen(true, false);
        }

        private bool NeedsShield { get { return _t.Admin && !_s.IsAdmin; } }

        private string ControlKind(TweakState state)
        {
            if (state == TweakState.Checking) return "checking";
            if (state == TweakState.Error) return "error";
            if (_t.Kind == TweakKind.Winget || _t.Handler == "wsl-install") return "install";
            if (_t.Kind == TweakKind.Appx) return "uninstall";
            return _t.Reversible ? "switch" : "fix";
        }

        // ---- keeping in step with the state -------------------------------------------------

        public void Update()
        {
            TweakState state = _s.StateOf(_t);
            bool busy = _s.Busy.Contains(_t.Id);
            bool on = _s.ShownOn(_t);
            bool byOptiWin = _s.ByOptiWin(_t);
            string kind = ControlKind(state);
            bool hadFocus = _control.IsKeyboardFocusWithin;

            if (kind == "switch")
            {
                if (_controlKind != "switch")
                {
                    _control.Children.Clear();
                    _control.Children.Add(_switchLabel);
                    if (NeedsShield) _control.Children.Add(Shield());
                    _control.Children.Add(_switch);
                }
                bool locked = !busy && state == TweakState.On && !byOptiWin;
                SetSwitch(on);
                _switch.IsEnabled = !locked;
                if (_t.Inverted)
                {
                    _switch.ToolTip = locked ? "Turned off in Task Manager or in Settings. To let it start again, use Task Manager > Startup apps."
                                             : on ? "Does not start with Windows" : "Starts with Windows";
                    _switchLabel.Text = on ? "Off" : "On";
                }
                else
                {
                    _switch.ToolTip = locked ? "This was already set before OptiWin. To change it, use Windows Settings." : null;
                    _switchLabel.Text = locked ? "Already set" : on ? "On" : "Off";
                }
                // Some switches install things first (the terminal): say that it is working.
                if (busy) _switchLabel.Text = "Working…";
            }
            else
            {
                _control.Children.Clear();
                foreach (UIElement element in BuildControl(kind, state, busy, byOptiWin)) _control.Children.Add(element);
                if (hadFocus && !_control.IsKeyboardFocusWithin) _main.Focus();
            }
            _controlKind = kind;

            string message;
            bool failed = _s.Errors.TryGetValue(_t.Id, out message);
            _error.Text = failed ? message : "";
            _error.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;

            if (_open) _detailHost.Child = BuildDetail();
        }

        /// <summary>Moves the switch to match the state, without that counting as a request.</summary>
        private void SetSwitch(bool on)
        {
            _syncing = true;
            _switch.IsChecked = on != _t.Inverted;
            _syncing = false;
        }

        private IEnumerable<UIElement> BuildControl(string kind, TweakState state, bool busy, bool byOptiWin)
        {
            bool on = state == TweakState.On;
            switch (kind)
            {
                case "checking":
                    return Working("Checking…");
                case "error":
                    return new UIElement[] { Label("Could not check") };
                case "install":
                    if (busy) return Working("Installing…");
                    if (on) return new UIElement[] { Done(byOptiWin ? "Installed" : "Already installed") };
                    if (byOptiWin && _t.Handler == "wsl-install") return new UIElement[] { Label("Restart the PC to finish") };
                    return WithShield(Kit.Button("Install", "Btn", () => _shell.Install(_t), "Install: " + _t.Title));
                case "uninstall":
                    if (busy) return Working("Uninstalling…");
                    if (on) return new UIElement[] { Label(byOptiWin ? "Uninstalled" : "Not on this PC") };
                    return new UIElement[] { Kit.Button("Uninstall", "Btn", () => _shell.Uninstall(_t), "Uninstall: " + _t.Title) };
                default:
                    if (busy) return Working("Fixing…");
                    if (on) return new UIElement[] { Done(byOptiWin ? "Fixed" : "Already set") };
                    return WithShield(Kit.Button("Fix", "Btn", () => _shell.Toggle(_t, true), "Fix: " + _t.Title));
            }
        }

        private UIElement[] WithShield(UIElement control)
        {
            return NeedsShield ? new[] { Shield(), control } : new[] { control };
        }

        private static UIElement[] Working(string label)
        {
            FrameworkElement spinner = Kit.Spinner();
            spinner.Margin = new Thickness(0, 0, 8, 0);
            return new UIElement[] { spinner, Label(label) };
        }

        private static TextBlock Label(string text)
        {
            TextBlock label = Kit.Text(text, 13, "Text2");
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(0, 0, 6, 0);
            return label;
        }

        private static UIElement Done(string text)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            FrameworkElement check = Kit.Icon("check", 16, "Ok");
            check.Margin = new Thickness(0, 0, 6, 0);
            panel.Children.Add(check);
            panel.Children.Add(Label(text));
            return panel;
        }

        private static UIElement Shield()
        {
            FrameworkElement shield = Kit.Icon("shield");
            shield.Margin = new Thickness(0, 0, 10, 0);
            var holder = new Border { Background = Brushes.Transparent, Child = shield, ToolTip = "Windows will ask for administrator permission" };
            return holder;
        }

        // ---- the detail panel ---------------------------------------------------------------

        public void SetOpen(bool open, bool animate)
        {
            if (open == _open && _detailHost.Child != null == open) return;
            _open = open;
            if (open) _s.Expanded.Add(_t.Id); else _s.Expanded.Remove(_t.Id);
            AutomationProperties.SetItemStatus(_main, open ? "Expanded" : "Collapsed");
            Kit.Slide(_chevronTurn, RotateTransform.AngleProperty, open ? 180 : 0, 180, animate);

            bool moving = animate && Kit.Motion && ActualWidth > 0;
            if (open)
            {
                _detailHost.Child = BuildDetail();
                _detailHost.Visibility = Visibility.Visible;
                if (!moving) { _detailHost.BeginAnimation(HeightProperty, null); _detailHost.Height = double.NaN; return; }
                _detailHost.Child.Measure(new Size(ActualWidth, double.PositiveInfinity));
                var grow = new DoubleAnimation(0, _detailHost.Child.DesiredSize.Height, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                grow.Completed += (s, e) => { if (_open) { _detailHost.BeginAnimation(HeightProperty, null); _detailHost.Height = double.NaN; } };
                _detailHost.BeginAnimation(HeightProperty, grow);
            }
            else
            {
                if (!moving) { _detailHost.BeginAnimation(HeightProperty, null); _detailHost.Visibility = Visibility.Collapsed; _detailHost.Child = null; return; }
                var shrink = new DoubleAnimation(_detailHost.ActualHeight, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                shrink.Completed += (s, e) => { if (!_open) { _detailHost.Visibility = Visibility.Collapsed; _detailHost.Child = null; } };
                _detailHost.BeginAnimation(HeightProperty, shrink);
            }
        }

        private FrameworkElement BuildDetail()
        {
            var facts = new StackPanel();
            TweakState state = _s.StateOf(_t);

            if (_t.Warning != null)
            {
                var caution = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                FrameworkElement sign = Kit.Icon("warning", 16, "Warn");
                sign.Margin = new Thickness(0, 2, 8, 0);
                sign.VerticalAlignment = VerticalAlignment.Top;
                caution.Children.Add(sign);
                caution.Children.Add(Kit.Text(_t.Warning, 13));
                facts.Children.Add(caution);
            }
            if (state == TweakState.Error && _s.ReasonOf(_t) != null)
            {
                TextBlock reason = Kit.Text(Kit.Sentence(_s.ReasonOf(_t)), 13, "Bad");
                reason.Margin = new Thickness(0, 0, 0, 10);
                facts.Children.Add(reason);
            }

            facts.Children.Add(Kit.Text(_t.Kind == TweakKind.Registry ? "In the Windows registry" : "What OptiWin does", 13, "Text", true));
            foreach (string lineText in _t.TechLines())
            {
                bool code = _t.Kind == TweakKind.Registry;
                // A zero-width space after each backslash lets long registry paths wrap.
                TextBlock tech = Kit.Text(code ? lineText.Replace("\\", "\\​") : lineText, code ? 12 : 13, "Text2");
                if (code) tech.FontFamily = Kit.Mono;
                tech.Margin = new Thickness(0, 6, 0, 0);
                facts.Children.Add(tech);
            }

            var notes = new List<string>();
            if (NeedsShield) notes.Add("Windows will ask for administrator permission.");
            if (_t.Restart == RestartKind.Explorer) notes.Add("Visible after File Explorer restarts, which is offered at the bottom of the window.");
            if (_t.Restart == RestartKind.SignIn) notes.Add("Visible the next time you sign in.");
            if (_t.Restart == RestartKind.Reboot) notes.Add("Visible after restarting the PC.");
            if (_t.Restart == RestartKind.Terminal) notes.Add("Visible the next time you open Windows Terminal.");
            if (_t.Kind == TweakKind.Appx) notes.Add("Can be reinstalled from the Microsoft Store at any time.");
            else if (!_t.Reversible) notes.Add("Cannot be undone automatically.");
            AppliedRecord record;
            if (_s.Applied.TryGetValue(_t.Id, out record)) notes.Add("Changed by OptiWin " + Kit.When(record.AppliedAt, _s.Now) + ".");
            if (notes.Count > 0)
            {
                TextBlock note = Kit.Text(string.Join(" ", notes), 13, "Text2");
                note.Margin = new Thickness(0, 10, 0, 0);
                facts.Children.Add(note);
            }

            // Side by side when there is room, stacked otherwise.
            FrameworkElement body;
            if (Previews.Exists(_t.Preview))
            {
                FrameworkElement preview = Previews.Build(_t.Preview);
                _detailWide = ActualWidth == 0 || ActualWidth >= WideFrom;
                var layout = new Grid();
                if (_detailWide)
                {
                    layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    SetColumn(facts, 1);
                }
                else
                {
                    layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    SetRow(facts, 1);
                    facts.Margin = new Thickness(0, 14, 0, 0);
                }
                layout.Children.Add(preview);
                layout.Children.Add(facts);
                body = layout;
            }
            else body = facts;

            var panel = new Border
            {
                Padding = new Thickness(16),
                BorderThickness = new Thickness(0, 1, 0, 0),
                CornerRadius = new CornerRadius(0, 0, _last ? 9 : 0, _last ? 9 : 0),
                Child = body,
            };
            return panel.Paint(Border.BackgroundProperty, "Layer2").Paint(Border.BorderBrushProperty, "Stroke");
        }

        /// <summary>Draws the eye to this row, after arriving from the home board.</summary>
        public void Flash()
        {
            BringIntoView();
            _main.Focus();
            if (!Kit.Motion) return;
            _flash.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(1600)) { BeginTime = TimeSpan.FromMilliseconds(250) });
            _flash.Opacity = 1;
        }
    }
}
