using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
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
            var notice = new ContentControl { Focusable = false };

            var rows = new StackPanel();
            var board = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = rows, Margin = new Thickness(0, 30, 0, 0) };
            board.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "Stroke");

            var minis = new Dictionary<string, MiniSwitch>();
            var miniButtons = new Dictionary<string, Button>();
            var counters = new List<KeyValuePair<ModuleDef, TextBlock>>();
            List<ModuleDef> modules = _s.Catalog.Modules;

            for (int i = 0; i < modules.Count; i++)
            {
                ModuleDef m = modules[i];
                bool first = i == 0, last = i == modules.Count - 1;
                var row = new Grid { MinHeight = 56 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(216) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

                var hover = new Border { Opacity = 0, CornerRadius = new CornerRadius(first ? 7 : 0, first ? 7 : 0, last ? 7 : 0, last ? 7 : 0) }.Paint(Border.BackgroundProperty, "Hover");
                SetColumnSpan(hover, 4);
                row.Children.Add(hover);
                if (!first)
                {
                    var separator = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Top }.Paint(Border.BackgroundProperty, "Stroke");
                    SetColumnSpan(separator, 4);
                    row.Children.Add(separator);
                }

                var name = new StackPanel { Orientation = Orientation.Horizontal };
                name.Children.Add(Kit.Icon(Xaml.ModuleIcons[m.Key]));
                TextBlock label = Kit.Text(m.Label, 14, "Text", true);
                label.Margin = new Thickness(12, 0, 0, 1);
                name.Children.Add(label);
                var open = new Button { Style = Kit.Style("Plain"), Content = name, Padding = new Thickness(16, 8, 8, 8), HorizontalContentAlignment = HorizontalAlignment.Left };
                AutomationProperties.SetName(open, "Open " + m.Label);
                Route target = new Route { Page = "module", Key = m.Key };
                open.Click += (s, e) => Navigate(target);
                row.Children.Add(open);

                List<TweakDef> recommended = _s.Recommended(m);
                FrameworkElement middle;
                if (recommended.Count > 0)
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
                    bool apps = m.Tweaks.All(t => t.Kind == TweakKind.Appx);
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

            string lastKey = null;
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
                    List<TweakDef> rec = _s.Recommended(pair.Key);
                    pair.Value.Text = pair.Key.OptIn || rec.Count == 0 ? "Your choice" : rec.Count(_s.ShownOn) + " of " + rec.Count;
                }

                List<TweakDef> wanted = _s.RecommendedEverywhere();
                List<TweakDef> todo = wanted.Where(t => !_s.ShownOn(t)).ToList();
                List<TweakDef> resets = _s.ResetByWindows();
                string key = todo.Count + "/" + wanted.Count + "/" + string.Join(",", resets.Select(t => t.Id));
                if (key == lastKey) return;
                lastKey = key;

                bool hadFocus = actions.IsKeyboardFocusWithin;
                actions.Children.Clear();
                if (todo.Count > 0)
                {
                    title.Text = todo.Count + Kit.Plural(todo.Count, " setting to improve", " settings to improve");
                    lede.Text = "Each switch below is a recommended setting for this PC. Turn them all on at once, or one by one.";
                    Button review = Kit.Button("Review and turn on", "BtnBig",
                        () => Review(_s.RecommendedEverywhere().Where(t => !_s.ShownOn(t)).Select(t => t.Id).ToList()));
                    actions.Children.Add(review);
                    TextBlock hint = Kit.Text("Nothing changes without your say-so. Everything can be undone from History.", 13, "Text2");
                    hint.MaxWidth = 330;
                    hint.Margin = new Thickness(20, 0, 0, 0);
                    hint.VerticalAlignment = VerticalAlignment.Center;
                    actions.Children.Add(hint);
                    if (hadFocus) review.Focus();
                }
                else
                {
                    title.Text = "Everything is in order";
                    lede.Text = "All " + wanted.Count + " recommended settings are on. The rest is a matter of taste: browse the sections to choose.";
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
            page.Children.Add(notice);
            page.Children.Add(LookCard());
            page.Children.Add(board);
            return page;
        }

        /// <summary>The one-click makeover: what you look at all day, cleaned up, after a review.</summary>
        private FrameworkElement LookCard()
        {
            var host = new ContentControl { Focusable = false };
            Action<ICollection<string>> update = ids =>
            {
                List<TweakDef> parts = Catalog.CleanLook.Select(_s.Catalog.Find).Where(t => t != null && !_s.IsNA(t)).ToList();
                List<TweakDef> todo = parts.Where(t => !_s.ShownOn(t)).ToList();
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(Kit.Text("Clean look", 16, "Text", true));
                TextBlock sub = Kit.Text(todo.Count == 0
                    ? "Your taskbar and desktop are already clean."
                    : "Taskbar on the left, no widgets, no Copilot button, a search icon instead of a box, and an empty desktop. You review each part first.", 14, "Text2");
                sub.Margin = new Thickness(0, 4, 0, 0);
                sub.MaxWidth = 470;
                text.Children.Add(sub);

                var line = new DockPanel { LastChildFill = true, Margin = new Thickness(20, 16, 20, 16) };
                if (todo.Count > 0)
                {
                    Button go = Kit.Button("See what changes", "BtnAccent", () => Review(Catalog.CleanLook.Select(_s.Catalog.Find)
                        .Where(t => t != null && !_s.IsNA(t) && !_s.ShownOn(t)).Select(t => t.Id).ToList()));
                    go.VerticalAlignment = VerticalAlignment.Center;
                    go.Margin = new Thickness(20, 0, 0, 0);
                    DockPanel.SetDock(go, Dock.Right);
                    line.Children.Add(go);
                }
                else
                {
                    FrameworkElement check = Kit.Icon("check", 18, "Ok");
                    check.Margin = new Thickness(0, 0, 14, 0);
                    DockPanel.SetDock(check, Dock.Left);
                    line.Children.Add(check);
                }
                line.Children.Add(text);
                var card = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(0, 26, 0, 0), Child = line };
                host.Content = card.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "Stroke");
            };
            _live.Add(update);
            update(null);
            return host;
        }

        private FrameworkElement Notice(string text, string action, Action onAction)
        {
            var row = new DockPanel { LastChildFill = true };
            Button button = Kit.Button(action, "Btn", onAction);
            button.Margin = new Thickness(16, 0, 0, 0);
            button.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            FrameworkElement info = Kit.Icon("info", 16, "Text");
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

            var action = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24, 0, 0, 2) };
            var page = new StackPanel();
            page.Children.Add(Header(m.Label, m.Description, action));

            var rowsById = new Dictionary<string, SettingRow>();
            foreach (IGrouping<string, TweakDef> section in regular.GroupBy(t => t.Section ?? ""))
                page.Children.Add(Group(section.Key, section.ToList(), rowsById));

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

                List<TweakDef> rec = _s.Recommended(m);
                List<TweakDef> todo = rec.Where(t => !_s.ShownOn(t)).ToList();
                string key = todo.Count + "/" + rec.Count;
                if (key == lastKey) return;
                lastKey = key;
                bool hadFocus = action.IsKeyboardFocusWithin;
                if (rec.Count == 0) action.Content = null;
                else if (todo.Count > 0)
                {
                    Button all = Kit.Button(todo.Count == 1 ? "Turn on the recommended setting" : "Turn on the " + todo.Count + " recommended",
                        "BtnAccent", () => Review(_s.Recommended(m).Where(t => !_s.ShownOn(t)).Select(t => t.Id).ToList()));
                    action.Content = all;
                    if (hadFocus) all.Focus();
                }
                else
                {
                    var done = new StackPanel { Orientation = Orientation.Horizontal };
                    FrameworkElement check = Kit.Icon("check", 16, "Ok");
                    check.Margin = new Thickness(0, 0, 8, 0);
                    done.Children.Add(check);
                    done.Children.Add(Kit.Text("Recommended settings are on", 14, "Text2"));
                    action.Content = done;
                }
            };
            _live.Add(update);
            update(null);

            _s.RequestChecks(usable);
            return page;
        }

        private FrameworkElement Header(string title, string lede, FrameworkElement action)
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
            head.Children.Add(text);
            return head;
        }

        private FrameworkElement Group(string title, List<TweakDef> tweaks, Dictionary<string, SettingRow> rowsById)
        {
            var group = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };
            if (!string.IsNullOrEmpty(title))
            {
                TextBlock heading = Kit.Text(title, 14, "Text", true);
                heading.Margin = new Thickness(2, 0, 0, 8);
                group.Children.Add(heading);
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
            var surface = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = content };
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
                        null, "Undo all", "Keep my settings", true, () => UndoMany(undoable.Select(t => t.Id).ToList())))
                    : null;

                var list = new StackPanel();
                for (int i = 0; i < items.Count; i++)
                {
                    TweakDef t = items[i];
                    string name = t.Kind == TweakKind.Appx ? t.Title + " (uninstalled)" : t.Kind == TweakKind.Winget ? t.Title + " (installed)" : t.Title;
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
            var box = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(24, 32, 24, 32), Child = content };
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
