using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using OptiWin.Core;

namespace OptiWin.Ui
{
    // The four pages. Each builds its elements once and registers small update callbacks, so a
    // change repaints the affected switch and counters without rebuilding (and without losing
    // keyboard focus or replaying animations).
    internal sealed partial class Shell
    {
        // =====================================================================================
        // Home: the switchboard
        // =====================================================================================

        private FrameworkElement HomePage()
        {
            TextBlock title = Kit.Text("", 36, "Text", true);
            title.LineHeight = 46;
            TextBlock lede = Kit.Text("", 16, "Text2");
            lede.MaxWidth = 600;
            lede.Margin = new Thickness(0, 6, 0, 0);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 22, 0, 0) };
            var antivirus = new ContentControl { Focusable = false };
            var newer = new ContentControl { Focusable = false };
            var notice = new ContentControl { Focusable = false };

            var rows = new StackPanel();
            var board = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = rows };
            board.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "Stroke");

            var minis = new Dictionary<string, MiniSwitch>();
            var miniButtons = new Dictionary<string, Button>();
            var counters = new List<KeyValuePair<ModuleDef, TextBlock>>();
            List<ModuleDef> modules = _s.Catalog.Modules;
            StackPanel startupStrip = null;

            for (int i = 0; i < modules.Count; i++)
            {
                ModuleDef m = modules[i];
                bool first = i == 0, last = i == modules.Count - 1;
                var row = new Grid { MinHeight = 56 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(216) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

                var hover = new Border { Opacity = 0, CornerRadius = new CornerRadius(first ? 9 : 0, first ? 9 : 0, last ? 9 : 0, last ? 9 : 0) }.Paint(Border.BackgroundProperty, "Hover");
                SetColumnSpan(hover, 4);
                row.Children.Add(hover);
                if (!first)
                {
                    var separator = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(52, 0, 0, 0) }.Paint(Border.BackgroundProperty, "Stroke");
                    SetColumnSpan(separator, 4);
                    row.Children.Add(separator);
                }

                var name = new StackPanel { Orientation = Orientation.Horizontal };
                name.Children.Add(Kit.Tile(m.Key, Xaml.ModuleIcons[m.Key], 26));
                TextBlock label = Kit.Text(m.Label, 14, "Text", true);
                label.Margin = new Thickness(12, 0, 0, 1);
                label.VerticalAlignment = VerticalAlignment.Center;
                name.Children.Add(label);
                var open = new Button { Style = Kit.Style("Plain"), Content = name, Padding = new Thickness(14, 8, 8, 8), HorizontalContentAlignment = HorizontalAlignment.Left };
                AutomationProperties.SetName(open, "Open " + m.Label);
                Route target = new Route { Page = "module", Key = m.Key };
                open.Click += (s, e) => Navigate(target);
                row.Children.Add(open);

                List<TweakDef> recommended = _s.Recommended(m);
                FrameworkElement middle;
                if (m.Key == Startup.ModuleKey)
                {
                    startupStrip = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                    middle = startupStrip;
                }
                else if (recommended.Count > 0)
                {
                    var strip = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Opacity = m.OptIn ? 0.75 : 1 };
                    foreach (TweakDef t in recommended)
                    {
                        var mini = new MiniSwitch();
                        var hit = new Button { Style = Kit.Style("Plain"), Content = mini, Padding = new Thickness(3, 6, 3, 6), HorizontalContentAlignment = HorizontalAlignment.Center };
                        TweakDef captured = t;
                        hit.Click += (s, e) => Navigate(new Route { Page = "module", Key = captured.Module, Focus = captured.Id });
                        minis[t.Id] = mini;
                        miniButtons[t.Id] = hit;
                        strip.Children.Add(hit);
                    }
                    middle = strip;
                }
                else
                {
                    int count = m.Tweaks.Count(t => !_s.IsNA(t));
                    bool apps = m.Tweaks.Count > 0 && m.Tweaks.All(t => t.Kind == TweakKind.Appx);
                    TextBlock note = Kit.Text(count + (apps ? Kit.Plural(count, " preinstalled app", " preinstalled apps") : Kit.Plural(count, " setting", " settings")), 14, "Text2");
                    note.VerticalAlignment = VerticalAlignment.Center;
                    middle = note;
                }
                SetColumn(middle, 1);
                row.Children.Add(middle);

                TextBlock counter = Kit.Text("", 14, "Text2");
                counter.VerticalAlignment = VerticalAlignment.Center;
                counter.Margin = new Thickness(12, 0, 0, 0);
                SetColumn(counter, 2);
                row.Children.Add(counter);
                counters.Add(new KeyValuePair<ModuleDef, TextBlock>(m, counter));

                FrameworkElement arrow = Kit.Icon("chevronRight");
                arrow.HorizontalAlignment = HorizontalAlignment.Center;
                arrow.IsHitTestVisible = false;
                SetColumn(arrow, 3);
                row.Children.Add(arrow);

                // The whole row is a target for the mouse; the name is the target for the keyboard.
                row.Background = Brushes.Transparent;
                row.MouseEnter += (s, e) => hover.Opacity = 1;
                row.MouseLeave += (s, e) => hover.Opacity = 0;
                row.MouseLeftButtonUp += (s, e) => { if (!e.Handled) Navigate(target); };
                rows.Children.Add(row);
            }

            string lastKey = null, lastStartup = null, lastAntivirus = null, lastNewer = null;
            Action<ICollection<string>> update = ids =>
            {
                foreach (var pair in minis)
                {
                    TweakDef t = _s.Catalog.Find(pair.Key);
                    bool on = _s.ShownOn(t);
                    int delay;
                    _s.Stagger.TryGetValue(t.Id, out delay);
                    pair.Value.Set(on, delay);
                    string state = on ? "on" : "to turn on";
                    miniButtons[pair.Key].ToolTip = t.Title + ": " + state;
                    AutomationProperties.SetName(miniButtons[pair.Key], t.Title + ": " + state + ". Open this setting.");
                }
                foreach (var pair in counters)
                {
                    if (pair.Key.Key == Startup.ModuleKey)
                    {
                        int starting = _s.StartingWithWindows();
                        pair.Value.Text = starting + " at startup";
                        continue;
                    }
                    List<TweakDef> rec = _s.Recommended(pair.Key);
                    pair.Value.Text = pair.Key.OptIn || rec.Count == 0 ? "Your choice" : rec.Count(_s.ShownOn) + " of " + rec.Count;
                }
                if (startupStrip != null) lastStartup = FillStartupStrip(startupStrip, lastStartup);

                if (_s.Newer != lastNewer)
                {
                    lastNewer = _s.Newer;
                    newer.Content = _s.Newer == null ? null : Notice("OptiWin " + _s.Newer + " is available. Download it, then open it: it replaces this window by itself.",
                        "Download", () => _s.Ops.Platform.OpenUri(_s.NewerUrl));
                }

                string avKey = string.Join("|", _s.Antivirus);
                if (avKey != lastAntivirus)
                {
                    lastAntivirus = avKey;
                    antivirus.Content = _s.Antivirus.Length < 2 ? null : Notice(
                        Kit.Sentence(Kit.List(_s.Antivirus) + (_s.Antivirus.Length == 2 ? " are both" : " are all") +
                        " protecting this PC. Several antivirus programs slow Windows down and get in each other's way: keep one and uninstall the others"),
                        "Open Installed apps", () => _s.Ops.Platform.OpenUri("ms-settings:appsfeatures"), "warning");
                }

                List<TweakDef> wanted = _s.Improvements();
                List<TweakDef> todo = wanted.Where(t => !_s.ShownOn(t)).ToList();
                List<TweakDef> resets = _s.ResetByWindows();
                string key = todo.Count + "/" + wanted.Count + "/" + string.Join(",", resets.Select(t => t.Id));
                if (key == lastKey) return;
                lastKey = key;

                bool hadFocus = actions.IsKeyboardFocusWithin;
                actions.Children.Clear();
                if (todo.Count > 0)
                {
                    title.Text = todo.Count + Kit.Plural(todo.Count, " improvement ready", " improvements ready");
                    lede.Text = "Safer files, fewer ads and nags, a search that stays on your PC, and fewer apps slowing down startup. You see the full list before anything changes.";
                    Button review = Kit.Button("Review and apply", "BtnBig",
                        () => Review(_s.Improvements().Where(t => !_s.ShownOn(t)).Select(t => t.Id).ToList()));
                    actions.Children.Add(review);
                    TextBlock hint = Kit.Text("Untick anything you want to keep. Everything can be undone from History.", 13, "Text2");
                    hint.MaxWidth = 330;
                    hint.Margin = new Thickness(20, 0, 0, 0);
                    hint.VerticalAlignment = VerticalAlignment.Center;
                    actions.Children.Add(hint);
                    if (hadFocus) review.Focus();
                }
                else
                {
                    title.Text = "Everything is in order";
                    lede.Text = "All " + wanted.Count + " improvements are on. The rest is a matter of taste: pick a look below, or browse the sections.";
                }
                actions.Visibility = todo.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

                notice.Content = resets.Count == 0 ? null : Notice(
                    "Windows reset " + resets.Count + Kit.Plural(resets.Count, " setting to its original value", " settings to their original values") + ", probably after an update.",
                    Kit.Plural(resets.Count, "Turn it back on", "Turn them back on"),
                    () => TurnOnMany(_s.ResetByWindows().Select(t => t.Id).ToList()));
            };
            _live.Add(update);
            update(null);

            var page = new StackPanel();
            page.Children.Add(title);
            page.Children.Add(lede);
            page.Children.Add(actions);
            page.Children.Add(newer);
            page.Children.Add(antivirus);
            page.Children.Add(notice);
            page.Children.Add(SectionTitle("Choose a look", "Like a Mac, like a beautiful Linux desktop, or Windows without the clutter. You see each change before it is made."));
            page.Children.Add(StyleGallery());
            page.Children.Add(SectionTitle("Sections", null));
            page.Children.Add(board);
            return page;
        }

        /// <summary>The icons of the apps that start with Windows, at most eight, then "+N".</summary>
        private string FillStartupStrip(StackPanel strip, string lastKey)
        {
            ModuleDef m = _s.Catalog.Module(Startup.ModuleKey);
            List<TweakDef> starting = m.Tweaks.Where(t => !_s.IsNA(t) && t.Inverted && !_s.ShownOn(t)).ToList();
            string key = string.Join(",", starting.Select(t => t.Id));
            if (key == lastKey) return key;
            strip.Children.Clear();
            if (starting.Count == 0)
            {
                strip.Children.Add(Kit.Text(m.Tweaks.Count == 0 ? "No apps start with Windows" : "Only what you chose", 14, "Text2"));
                return key;
            }
            foreach (TweakDef t in starting.Take(8))
            {
                FrameworkElement icon = Picture(t, 20);
                icon.Margin = new Thickness(0, 0, 6, 0);
                strip.Children.Add(icon);
            }
            if (starting.Count > 8)
            {
                TextBlock more = Kit.Text("+" + (starting.Count - 8), 13, "Text2");
                more.VerticalAlignment = VerticalAlignment.Center;
                more.Margin = new Thickness(2, 0, 0, 0);
                strip.Children.Add(more);
            }
            return key;
        }

        private static FrameworkElement SectionTitle(string title, string sub)
        {
            var head = new StackPanel { Margin = new Thickness(2, 34, 0, 12) };
            head.Children.Add(Kit.Text(title, 18, "Text", true));
            if (sub != null)
            {
                TextBlock text = Kit.Text(sub, 13, "Text2");
                text.Margin = new Thickness(0, 2, 0, 0);
                text.MaxWidth = 600;
                head.Children.Add(text);
            }
            return head;
        }

        // =====================================================================================
        // Styles: a whole look in one click
        // =====================================================================================

        private FrameworkElement StyleGallery()
        {
            var grid = new Grid();
            StyleDef[] styles = Catalog.Styles;
            for (int i = 0; i < styles.Length; i++)
            {
                if (i > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            var badges = new List<KeyValuePair<StyleDef, FrameworkElement>>();
            for (int i = 0; i < styles.Length; i++)
            {
                FrameworkElement badge;
                FrameworkElement card = StyleCard(styles[i], out badge);
                SetColumn(card, i * 2);
                grid.Children.Add(card);
                badges.Add(new KeyValuePair<StyleDef, FrameworkElement>(styles[i], badge));
            }

            string lastKey = null;
            Action<ICollection<string>> update = ids =>
            {
                string key = string.Join(",", badges.Select(b => StyleIsOn(b.Key) ? "1" : "0"));
                if (key == lastKey) return;
                lastKey = key;
                foreach (var pair in badges) pair.Value.Visibility = StyleIsOn(pair.Key) ? Visibility.Visible : Visibility.Collapsed;
            };
            _live.Add(update);
            update(null);
            return grid;
        }

        private FrameworkElement StyleCard(StyleDef style, out FrameworkElement badge)
        {
            var preview = new Grid { Height = 128 };
            preview.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9, 9, 0, 0),
                Background = new ImageBrush(Wallpapers.Thumbnail(style.Wallpaper)) { Stretch = Stretch.UniformToFill },
            });
            preview.Children.Add(MockDesktop(style.Key));

            var inUse = new StackPanel { Orientation = Orientation.Horizontal };
            FrameworkElement check = Kit.Icon("check", 12, "Ok");
            check.Margin = new Thickness(0, 0, 5, 0);
            inUse.Children.Add(check);
            inUse.Children.Add(new TextBlock { Text = "In use", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1A)) });
            badge = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 2, 10, 3),
                Margin = new Thickness(8),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)),
                Child = inUse,
                Visibility = Visibility.Collapsed,
            };
            // The check keeps a dark green on the white badge whatever the theme.
            ((FrameworkElement)check).Resources["Ok"] = new SolidColorBrush(Color.FromRgb(0x0F, 0x7B, 0x0F));
            preview.Children.Add(badge);

            var text = new StackPanel { Margin = new Thickness(14, 11, 14, 14) };
            text.Children.Add(Kit.Text(style.Name, 15, "Text", true));
            TextBlock about = Kit.Text(style.Description, 13, "Text2");
            about.Margin = new Thickness(0, 2, 0, 0);
            text.Children.Add(about);

            var layout = new StackPanel();
            layout.Children.Add(preview);
            layout.Children.Add(text);

            var card = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = layout };
            card.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "Stroke");

            var button = new Button { Style = Kit.Style("Plain"), Content = card, VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, Cursor = System.Windows.Input.Cursors.Hand };
            AutomationProperties.SetName(button, "Use the " + style.Name + " look");
            AutomationProperties.SetHelpText(button, style.Description);
            button.Click += (s, e) => ApplyStyle(style);
            button.MouseEnter += (s, e) => card.Paint(Border.BorderBrushProperty, "Accent");
            button.MouseLeave += (s, e) => card.Paint(Border.BorderBrushProperty, "Stroke");
            return button;
        }

        private static readonly string[] MockColours = { "#3B82F6", "#FF9F0A", "#30D158", "#FF375F", "#BF5AF2", "#32ADE6", "#5E5CE6" };

        /// <summary>A sketch of the taskbar each style gives: a floating dock, a panel on the left, or a tidy bar.</summary>
        private static FrameworkElement MockDesktop(string style)
        {
            Func<int, double, FrameworkElement> app = (i, size) => new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.28),
                Margin = new Thickness(1.6, 0, 1.6, 0),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(MockColours[i % MockColours.Length])),
            };
            var icons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            if (style == "mac")
            {
                for (int i = 0; i < 7; i++) icons.Children.Add(app(i, 11));
                return new Border
                {
                    Child = icons,
                    Padding = new Thickness(5, 4, 5, 4),
                    Margin = new Thickness(0, 0, 0, 9),
                    CornerRadius = new CornerRadius(7),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Background = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)),
                    BorderThickness = new Thickness(0.8),
                };
            }

            bool linux = style == "linux";
            if (!linux)
            {
                // A start button, then the apps, all in the middle.
                icons.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Margin = new Thickness(1.6, 0, 3, 0), Background = new SolidColorBrush(Color.FromRgb(0x60, 0xCD, 0xFF)) });
            }
            else
            {
                icons.Margin = new Thickness(6, 0, 0, 0);
                icons.Children.Add(new Ellipse { Width = 9, Height = 9, Margin = new Thickness(0, 0, 4, 0), Fill = new SolidColorBrush(Color.FromRgb(0x88, 0xC0, 0xD0)) });
            }
            for (int i = 0; i < 5; i++) icons.Children.Add(app(i, 9));
            icons.HorizontalAlignment = linux ? HorizontalAlignment.Left : HorizontalAlignment.Center;

            var bar = new Grid { Height = 17, VerticalAlignment = VerticalAlignment.Bottom };
            bar.Children.Add(new Border { Background = new SolidColorBrush(linux ? Color.FromArgb(230, 0x1E, 0x1E, 0x2E) : Color.FromArgb(215, 0x20, 0x20, 0x24)) });
            bar.Children.Add(icons);
            bar.Children.Add(new TextBlock
            {
                Text = "10:24",
                FontSize = 8,
                Foreground = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 1),
            });
            return bar;
        }

        private FrameworkElement Notice(string text, string action, Action onAction, string icon = "info")
        {
            var row = new DockPanel { LastChildFill = true };
            Button button = Kit.Button(action, "Btn", onAction);
            button.Margin = new Thickness(16, 0, 0, 0);
            button.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            FrameworkElement info = Kit.Icon(icon, 16, icon == "warning" ? "Warn" : "Text");
            info.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(info, Dock.Left);
            row.Children.Add(info);
            TextBlock message = Kit.Text(text);
            message.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(message);
            var box = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 26, 0, -8), Child = row };
            return box.Paint(Border.BackgroundProperty, "AccentSoft").Paint(Border.BorderBrushProperty, "Stroke");
        }

        // =====================================================================================
        // A section
        // =====================================================================================

        private FrameworkElement ModulePage(ModuleDef m)
        {
            List<TweakDef> usable = m.Tweaks.Where(t => !_s.IsNA(t)).ToList();
            List<TweakDef> unavailable = m.Tweaks.Where(_s.IsNA).ToList();
            List<TweakDef> regular = usable.Where(t => !t.Advanced).ToList();
            List<TweakDef> advanced = usable.Where(t => t.Advanced).ToList();
            bool startup = m.Key == Startup.ModuleKey;

            var action = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24, 0, 0, 2) };
            var page = new StackPanel();
            page.Children.Add(Header(m.Label, m.Description, action, m.Key));

            if (m.Key == "Look")
            {
                TextBlock styles = Kit.Text("Styles", 14, "Text", true);
                styles.Margin = new Thickness(2, 0, 0, 8);
                page.Children.Add(styles);
                page.Children.Add(StyleGallery());
                page.Children.Add(new Border { Height = 28 });
            }
            if (startup && usable.Count == 0)
                page.Children.Add(Empty("No apps start with Windows", "When an app you install starts with Windows, it appears here with a switch to stop it."));

            var rowsById = new Dictionary<string, SettingRow>();
            // Startup apps first, then what else runs in the background.
            foreach (IGrouping<string, TweakDef> section in regular.GroupBy(t => t.Section ?? "")
                         .OrderBy(g => !startup ? 0 : g.Key == Startup.Later ? 0 : g.Key == Startup.Unsure ? 1 : g.Key == Startup.Keep ? 2 : 3))
                page.Children.Add(Group(section.Key, section.ToList(), rowsById, startup ? StartupNote(section.Key) : null));

            if (advanced.Count > 0)
                page.Children.Add(Fold("Advanced", advanced.Count + Kit.Plural(advanced.Count, " setting", " settings") + ", for when you know you need them",
                    () => RowList(advanced, rowsById)));

            if (unavailable.Count > 0)
                page.Children.Add(Fold("Not relevant on this PC", unavailable.Count + Kit.Plural(unavailable.Count, " setting", " settings"), () =>
                {
                    var list = new StackPanel();
                    for (int i = 0; i < unavailable.Count; i++)
                    {
                        var item = new StackPanel { Margin = new Thickness(16, 10, 16, 10) };
                        item.Children.Add(Kit.Text(unavailable[i].Title));
                        item.Children.Add(Kit.Text(Kit.Sentence(_s.ReasonOf(unavailable[i])), 13, "Text2"));
                        var holder = new Border { BorderThickness = new Thickness(0, i == 0 ? 0 : 1, 0, 0), Child = item }.Paint(Border.BorderBrushProperty, "Stroke");
                        list.Children.Add(holder);
                    }
                    return Surface(list);
                }));

            string lastKey = null;
            Action<ICollection<string>> update = ids =>
            {
                if (ids != null)
                    foreach (string id in ids)
                    {
                        SettingRow row;
                        if (rowsById.TryGetValue(id, out row)) row.Update();
                    }

                List<TweakDef> rec = startup ? _s.StartupLater() : _s.Recommended(m);
                List<TweakDef> todo = rec.Where(t => !_s.ShownOn(t)).ToList();
                string key = todo.Count + "/" + rec.Count;
                if (key == lastKey) return;
                lastKey = key;
                bool hadFocus = action.IsKeyboardFocusWithin;
                if (rec.Count == 0) action.Content = null;
                else if (todo.Count > 0)
                {
                    string label = startup
                        ? "Stop " + todo.Count + Kit.Plural(todo.Count, " app", " apps") + " starting with Windows"
                        : todo.Count == 1 ? "Turn on the recommended setting" : "Turn on the " + todo.Count + " recommended";
                    Button all = Kit.Button(label, "BtnAccent", () => Review((startup ? _s.StartupLater() : _s.Recommended(m))
                        .Where(t => !_s.ShownOn(t)).Select(t => t.Id).ToList()));
                    action.Content = all;
                    if (hadFocus) all.Focus();
                }
                else
                {
                    var done = new StackPanel { Orientation = Orientation.Horizontal };
                    FrameworkElement check = Kit.Icon("check", 16, "Ok");
                    check.Margin = new Thickness(0, 0, 8, 0);
                    done.Children.Add(check);
                    done.Children.Add(Kit.Text(startup ? "Only what is needed starts with Windows" : "Recommended settings are on", 14, "Text2"));
                    action.Content = done;
                }
            };
            _live.Add(update);
            update(null);

            _s.RequestChecks(usable);
            return page;
        }

        private static string StartupNote(string section)
        {
            if (section == Startup.Later) return "Nothing needs these the moment Windows starts. Turned off, they still open when you click them.";
            if (section == Startup.Unsure) return "OptiWin does not know these apps, so it never turns them off for you. Turn one off only if you know what it does.";
            if (section == Startup.Keep) return "Drivers, security, sync and Windows itself. They can be turned off, but you would miss them.";
            return "What Edge keeps running without being asked.";
        }

        private FrameworkElement Header(string title, string lede, FrameworkElement action, string tileKey = null)
        {
            var text = new StackPanel();
            TextBlock heading = Kit.Text(title, 28, "Text", true);
            heading.LineHeight = 36;
            text.Children.Add(heading);
            TextBlock sub = Kit.Text(lede, 15, "Text2");
            sub.Margin = new Thickness(0, 6, 0, 0);
            sub.MaxWidth = 560;
            text.Children.Add(sub);

            var head = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 28) };
            if (action != null)
            {
                DockPanel.SetDock(action, Dock.Right);
                head.Children.Add(action);
            }
            if (tileKey != null && Xaml.ModuleIcons.ContainsKey(tileKey))
            {
                FrameworkElement tile = Kit.Tile(tileKey, Xaml.ModuleIcons[tileKey], 48);
                tile.VerticalAlignment = VerticalAlignment.Top;
                tile.Margin = new Thickness(0, 2, 18, 0);
                DockPanel.SetDock(tile, Dock.Left);
                head.Children.Add(tile);
            }
            head.Children.Add(text);
            return head;
        }

        private FrameworkElement Group(string title, List<TweakDef> tweaks, Dictionary<string, SettingRow> rowsById, string note = null)
        {
            var group = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };
            if (!string.IsNullOrEmpty(title))
            {
                TextBlock heading = Kit.Text(title, 14, "Text", true);
                heading.Margin = new Thickness(2, 0, 0, note == null ? 8 : 0);
                group.Children.Add(heading);
            }
            if (note != null)
            {
                TextBlock aside = Kit.Text(note, 13, "Text2");
                aside.Margin = new Thickness(2, 0, 0, 8);
                group.Children.Add(aside);
            }
            group.Children.Add(RowList(tweaks, rowsById));
            return group;
        }

        private FrameworkElement RowList(List<TweakDef> tweaks, Dictionary<string, SettingRow> rowsById)
        {
            var list = new StackPanel();
            for (int i = 0; i < tweaks.Count; i++)
            {
                var row = new SettingRow(this, _s, tweaks[i], i == 0, i == tweaks.Count - 1);
                rowsById[tweaks[i].Id] = row;
                list.Children.Add(row);
            }
            return Surface(list);
        }

        private static Border Surface(UIElement content)
        {
            var surface = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = content };
            return surface.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "Stroke");
        }

        /// <summary>A folded group: a line to click, its content built only when first opened.</summary>
        private FrameworkElement Fold(string title, string note, Func<FrameworkElement> build)
        {
            var turn = new RotateTransform();
            FrameworkElement arrow = Kit.Icon("chevronRight");
            arrow.RenderTransformOrigin = new Point(0.5, 0.5);
            arrow.RenderTransform = turn;

            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(arrow);
            TextBlock name = Kit.Text(title, 14, "Text", true);
            name.Margin = new Thickness(8, 0, 10, 1);
            label.Children.Add(name);
            TextBlock aside = Kit.Text(note, 13, "Text2");
            aside.VerticalAlignment = VerticalAlignment.Center;
            label.Children.Add(aside);

            var content = new ContentControl { Focusable = false, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
            var toggle = new Button { Style = Kit.Style("Ghost"), Content = label, Padding = new Thickness(6, 6, 10, 6), HorizontalAlignment = HorizontalAlignment.Left, HorizontalContentAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(toggle, title + ", " + note);
            toggle.Click += (s, e) =>
            {
                bool open = content.Visibility != Visibility.Visible;
                if (open && content.Content == null) content.Content = build();
                content.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                Kit.Slide(turn, RotateTransform.AngleProperty, open ? 90 : 0, 160, true);
            };

            var fold = new StackPanel { Margin = new Thickness(-4, 0, 0, 16) };
            fold.Children.Add(toggle);
            fold.Children.Add(content);
            return fold;
        }

        /// <summary>Opens every folded group of the current page (used when a search or a link targets one).</summary>
        internal void OpenFolds()
        {
            foreach (Button b in Descendants<Button>(_page.Content as DependencyObject).ToList())
            {
                var holder = b.Parent as StackPanel;
                if (holder == null || holder.Children.Count != 2) continue;
                var content = holder.Children[1] as ContentControl;
                if (content != null && content.Visibility != Visibility.Visible && ReferenceEquals(holder.Children[0], b))
                    b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }
        }

        // =====================================================================================
        // History
        // =====================================================================================

        private FrameworkElement HistoryPage()
        {
            var action = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24, 0, 0, 2) };
            var body = new ContentControl { Focusable = false };
            var page = new StackPanel();
            page.Children.Add(Header("History", "Everything OptiWin has changed on this PC. Undoing a line gives Windows back the setting it had before.", action));
            page.Children.Add(body);

            string lastKey = null;
            Action<ICollection<string>> update = ids =>
            {
                List<TweakDef> items = _s.Catalog.Tweaks.Where(_s.ByOptiWin)
                    .OrderByDescending(t => _s.Applied[t.Id].Order).ToList();
                string key = string.Join("|", items.Select(t => t.Id + ":" + _s.StateOf(t) + ":" + _s.Busy.Contains(t.Id)));
                if (key == lastKey) return;
                lastKey = key;

                if (items.Count == 0)
                {
                    action.Content = null;
                    body.Content = Empty("OptiWin has not changed anything yet", "Settings you turn on will appear here, each with an Undo button.");
                    return;
                }

                List<TweakDef> undoable = items.Where(t => t.Reversible).ToList();
                action.Content = undoable.Count > 1
                    ? Kit.Button("Undo all", "Btn", () => Dialog("Undo " + undoable.Count + " changes?",
                        "Windows gets back the settings it had before OptiWin. You can turn them on again afterwards.",
                        null, "Undo " + undoable.Count + " changes", "Keep my settings", true, () => UndoMany(undoable.Select(t => t.Id).ToList())))
                    : null;

                var list = new StackPanel();
                for (int i = 0; i < items.Count; i++)
                {
                    TweakDef t = items[i];
                    string name = t.Kind == TweakKind.Appx ? t.Title + " (uninstalled)" : t.Kind == TweakKind.Winget ? t.Title + " (installed)"
                        : t.Inverted ? t.Title + " (does not start with Windows)" : t.Title;
                    string where = _s.Catalog.Module(t.Module).Label + ", " + Kit.When(_s.Applied[t.Id].AppliedAt, _s.Now) + ".";
                    if (!t.Reversible) where += t.Kind == TweakKind.Appx ? " Can be reinstalled from the Microsoft Store." : " Cannot be undone automatically.";
                    else if (_s.IsOff(t)) where += " Windows has reset it since.";

                    var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    text.Children.Add(Kit.Text(name, 14, "Text", true));
                    text.Children.Add(Kit.Text(where, 13, "Text2"));

                    var line = new DockPanel { LastChildFill = true, Margin = new Thickness(16, 10, 16, 10), MinHeight = 40 };
                    FrameworkElement side;
                    if (_s.Busy.Contains(t.Id)) side = Kit.Spinner();
                    else
                    {
                        string verb = t.Reversible ? "Undo" : "Remove from list";
                        Button undo = Kit.Button(verb, "Btn", () => UndoMany(new[] { t.Id }), verb + ": " + t.Title);
                        undo.VerticalAlignment = VerticalAlignment.Center;
                        side = undo;
                    }
                    side.Margin = new Thickness(16, 0, 0, 0);
                    DockPanel.SetDock(side, Dock.Right);
                    line.Children.Add(side);
                    FrameworkElement picture = Picture(t, 28) ?? Kit.Tile(t.Module, Xaml.ModuleIcons[t.Module], 28);
                    picture.Margin = new Thickness(0, 0, 14, 0);
                    DockPanel.SetDock(picture, Dock.Left);
                    line.Children.Add(picture);
                    line.Children.Add(text);
                    list.Children.Add(new Border { BorderThickness = new Thickness(0, i == 0 ? 0 : 1, 0, 0), Child = line }.Paint(Border.BorderBrushProperty, "Stroke"));
                }
                body.Content = Surface(list);
            };
            _live.Add(update);
            update(null);
            return page;
        }

        private static FrameworkElement Empty(string title, string text)
        {
            var content = new StackPanel();
            content.Children.Add(Kit.Text(title, 15, "Text", true));
            TextBlock sub = Kit.Text(text, 14, "Text2");
            sub.Margin = new Thickness(0, 4, 0, 0);
            content.Children.Add(sub);
            var box = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(24, 32, 24, 32), Child = content };
            return box.Paint(Border.BorderBrushProperty, "Stroke");
        }

        // =====================================================================================
        // Search
        // =====================================================================================

        private FrameworkElement SearchPage(string query)
        {
            string[] words = Plain(query).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            List<TweakDef> found = _s.Catalog.Tweaks.Where(t =>
            {
                if (_s.IsNA(t)) return false;
                string haystack = Plain(t.Title + " " + t.Why + " " + (t.Section ?? "") + " " + _s.Catalog.Module(t.Module).Label + " " + t.Keywords);
                return words.All(w => haystack.IndexOf(w, StringComparison.Ordinal) >= 0);
            }).ToList();

            var page = new StackPanel();
            page.Children.Add(Header(
                found.Count == 0 ? "No settings found" : found.Count + Kit.Plural(found.Count, " setting found", " settings found"),
                "Search: \"" + query.Trim() + "\"", null));

            if (found.Count == 0)
            {
                page.Children.Add(Empty("Try another word", "For example \"ads\", \"right-click\", \"keyboard\" or \"start\"."));
                return page;
            }

            var rowsById = new Dictionary<string, SettingRow>();
            foreach (IGrouping<string, TweakDef> group in found.GroupBy(t => t.Module))
                page.Children.Add(Group(_s.Catalog.Module(group.Key).Label, group.ToList(), rowsById));

            _live.Add(ids =>
            {
                if (ids == null) return;
                foreach (string id in ids)
                {
                    SettingRow row;
                    if (rowsById.TryGetValue(id, out row)) row.Update();
                }
            });
            _s.RequestChecks(found);
            return page;
        }

        /// <summary>Lower case, accents removed: "démarrer" finds "demarrer" and the reverse.</summary>
        private static string Plain(string text)
        {
            string decomposed = text.Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                    sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }
    }
}
