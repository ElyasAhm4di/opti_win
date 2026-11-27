using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using OptiWin.Core;

namespace OptiWin.Ui
{
    internal sealed class Route
    {
        public string Page = "home";   // home, module, history, search
        public string Key;             // section key, for "module"
        public string Focus;           // setting to bring into view
    }

    /// <summary>
    /// The whole interface below the title bar: a rail to move around, the current page, and the
    /// three things that can appear on top of it (restart bar, notification, dialog).
    /// </summary>
    internal sealed partial class Shell : Grid
    {
        private readonly AppState _s;
        private readonly ContentControl _page = new ContentControl { Focusable = false };
        private readonly ScrollViewer _scroll;
        private readonly Grid _main = new Grid();
        private readonly StackPanel _nav = new StackPanel();
        private readonly StackPanel _navFoot = new StackPanel();
        private readonly TextBox _search = new TextBox();
        private readonly Border _bar;
        private readonly Grid _toastHost = new Grid { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(16, 0, 16, 20) };
        private readonly Grid _dialogHost = new Grid { Visibility = Visibility.Collapsed };
        private readonly List<NavEntry> _entries = new List<NavEntry>();
        private readonly List<Action<ICollection<string>>> _live = new List<Action<ICollection<string>>>();
        private readonly DispatcherTimer _toastTimer = new DispatcherTimer();

        private Route _route = new Route();
        private readonly Stack<Route> _back = new Stack<Route>();
        private Route _beforeSearch;
        private string _query = "";
        private bool _syncingNav;
        private string _barDismissed = "";
        private Action _dialogCancel;
        private string _unavailable = "";

        private string UnavailableKey()
        {
            return string.Join(",", _s.Catalog.Tweaks.Where(_s.IsNA).Select(t => t.Id));
        }
        private Button _dialogConfirm;

        private sealed class NavEntry
        {
            public RadioButton Button;
            public TextBlock Count;
            public Border CountPill;
            public Route Route;
        }

        private readonly Border _railBack = new Border();
        private readonly Border _mainBack = new Border { BorderThickness = new Thickness(1, 0, 0, 0) };

        public Shell(AppState state)
        {
            _s = state;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextElement_Defaults();

            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(264) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // The sidebar has its own tone, like the macOS one; on Windows 11 it becomes see-through
            // (Mica) when the window allows it. The page sits on an opaque layer, so text stays crisp.
            _railBack.Paint(Border.BackgroundProperty, "Rail");
            Children.Add(_railBack);
            Children.Add(BuildRail());
            _mainBack.Paint(Border.BackgroundProperty, "Bg").Paint(Border.BorderBrushProperty, "Stroke");
            SetColumn(_mainBack, 1);
            Children.Add(_mainBack);

            _main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Content = _page,
            };
            _main.Children.Add(_scroll);
            _main.Children.Add(_toastHost);
            _bar = new Border { Padding = new Thickness(48, 12, 48, 12), BorderThickness = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed };
            _bar.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "Stroke");
            SetRow(_bar, 1);
            _main.Children.Add(_bar);
            SetColumn(_main, 1);
            Children.Add(_main);

            _dialogHost.Paint(BackgroundProperty, "Scrim");
            SetColumnSpan(_dialogHost, 2);
            Children.Add(_dialogHost);

            _toastTimer.Tick += (s, e) => HideToast();
            _s.Changed += OnStateChanged;
            PreviewKeyDown += OnKey;
            PreviewMouseDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.XButton1 && _dialogCancel == null) { GoBack(); e.Handled = true; }
            };

            Navigate(new Route());
            UpdateBar();
        }

        private void TextElement_Defaults()
        {
            SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, Kit.Font);
            SetValue(System.Windows.Documents.TextElement.FontSizeProperty, 14.0);
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        }

        /// <summary>Lets the window's backdrop (Mica) show through the sidebar, or not.</summary>
        public void SeeThroughRail(bool on)
        {
            if (on)
            {
                _railBack.Background = Brushes.Transparent;
                _mainBack.CornerRadius = new CornerRadius(8, 0, 0, 0);
                _mainBack.BorderThickness = new Thickness(1, 1, 0, 0);
            }
            else
            {
                _railBack.Paint(Border.BackgroundProperty, "Rail");
                _mainBack.CornerRadius = new CornerRadius(0);
                _mainBack.BorderThickness = new Thickness(1, 0, 0, 0);
            }
        }

        // ---- rail ---------------------------------------------------------------------------

        private FrameworkElement BuildRail()
        {
            var rail = new Grid { Margin = new Thickness(8, 16, 8, 12) };
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var top = new StackPanel();

            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 2, 12, 14) };
            var logo = new MiniSwitch { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 10, 0) };
            logo.Set(true);
            brand.Children.Add(logo);
            brand.Children.Add(Kit.Text("OptiWin", 16, "Text", true));
            top.Children.Add(brand);

            top.Children.Add(BuildSearch());

            _nav.Children.Add(NavItem("Home", "home", "Home", new Route()));
            foreach (ModuleDef m in _s.Catalog.Modules)
                _nav.Children.Add(NavItem(m.Key, Xaml.ModuleIcons[m.Key], m.Label, new Route { Page = "module", Key = m.Key }));
            top.Children.Add(_nav);
            rail.Children.Add(top);

            _navFoot.Children.Add(NavItem("History", "history", "History", new Route { Page = "history" }));
            IPlatform p = _s.Ops.Platform;
            TextBlock version = Kit.Text("OptiWin " + typeof(Shell).Assembly.GetName().Version.ToString(3), 12, "Text2");
            version.Margin = new Thickness(12, 10, 12, 0);
            _navFoot.Children.Add(version);
            TextBlock system = Kit.Text((p.Build >= 22000 ? "Windows 11" : "Windows 10") + ", build " + p.Build, 12, "Text2");
            system.Margin = new Thickness(12, 0, 12, 0);
            _navFoot.Children.Add(system);
            SetRow(_navFoot, 2);
            rail.Children.Add(_navFoot);
            return rail;
        }

        private FrameworkElement BuildSearch()
        {
            _search.Style = Kit.Style("Search");
            AutomationProperties.SetName(_search, "Search settings");
            _search.ToolTip = "Search settings (Ctrl+K)";

            FrameworkElement glass = Kit.Icon("search");
            glass.HorizontalAlignment = HorizontalAlignment.Left;
            glass.Margin = new Thickness(10, 0, 0, 0);
            glass.IsHitTestVisible = false;

            TextBlock hint = Kit.Text("Search settings", 14, "Text2");
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.Margin = new Thickness(34, 0, 0, 1);
            hint.IsHitTestVisible = false;

            _search.TextChanged += (s, e) =>
            {
                hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                OnSearchChanged(_search.Text);
            };

            var box = new Grid { Margin = new Thickness(4, 0, 4, 10) };
            box.Children.Add(_search);
            box.Children.Add(glass);
            box.Children.Add(hint);
            return box;
        }

        private RadioButton NavItem(string tileKey, string glyph, string label, Route route)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            grid.Children.Add(Kit.Tile(tileKey, glyph, 22));
            TextBlock text = Kit.Text(label);
            text.Margin = new Thickness(10, 0, 8, 1);
            text.VerticalAlignment = VerticalAlignment.Center;
            text.TextWrapping = TextWrapping.NoWrap;
            SetColumn(text, 1);
            grid.Children.Add(text);

            TextBlock count = Kit.Text("", 12);
            count.HorizontalAlignment = HorizontalAlignment.Center;
            var pill = new Border { MinWidth = 20, Height = 20, CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 0, 6, 0), Child = count, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
            pill.Paint(Border.BackgroundProperty, "AccentSoft");
            SetColumn(pill, 2);
            grid.Children.Add(pill);

            var button = new RadioButton { Style = Kit.Style("Nav"), GroupName = "OptiWinNav", Content = grid };
            AutomationProperties.SetName(button, label);
            button.Checked += (s, e) => { if (!_syncingNav) Navigate(route); };
            button.Click += (s, e) => { if (_query.Length > 0) { ClearSearch(); Navigate(route); } };
            _entries.Add(new NavEntry { Button = button, Count = count, CountPill = pill, Route = route });
            return button;
        }

        private void UpdateRail()
        {
            _syncingNav = true;
            foreach (NavEntry entry in _entries)
            {
                bool current = _route.Page != "search" && entry.Route.Page == _route.Page && entry.Route.Key == _route.Key;
                entry.Button.IsChecked = current;

                int todo = 0;
                string help = "";
                if (entry.Route.Page == "module")
                {
                    ModuleDef m = _s.Catalog.Module(entry.Route.Key);
                    if (m.Key == Startup.ModuleKey)
                    {
                        todo = _s.StartupLater().Count(t => !_s.ShownOn(t));
                        help = todo + Kit.Plural(todo, " app can start later", " apps can start later");
                    }
                    else if (!m.OptIn)
                    {
                        todo = _s.Recommended(m).Count(t => !_s.ShownOn(t));
                        help = todo + Kit.Plural(todo, " recommended setting to turn on", " recommended settings to turn on");
                    }
                }
                entry.CountPill.Visibility = todo > 0 ? Visibility.Visible : Visibility.Collapsed;
                entry.Count.Text = todo.ToString();
                AutomationProperties.SetHelpText(entry.Button, todo > 0 ? help : "");
            }
            _syncingNav = false;
        }

        // ---- navigation ---------------------------------------------------------------------

        public Route Current { get { return _route; } }

        public void Navigate(Route route, bool remember = true)
        {
            bool samePlace = route.Page == _route.Page && route.Key == _route.Key;
            if (remember && !samePlace && _route.Page != "search") _back.Push(_route);
            _route = route;
            _live.Clear();
            _unavailable = UnavailableKey();

            FrameworkElement page;
            if (route.Page == "search") page = SearchPage(_query);
            else if (route.Page == "module" && _s.Catalog.Module(route.Key) != null) page = ModulePage(_s.Catalog.Module(route.Key));
            else if (route.Page == "history") page = HistoryPage();
            else page = HomePage();

            // The page uses the width available, up to a comfortable reading width, aligned left.
            var holder = new Grid { Margin = new Thickness(48, 36, 34, 48) };
            holder.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 800 });
            holder.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
            holder.Children.Add(page);
            _page.Content = holder;
            _scroll.ScrollToTop();
            UpdateRail();

            if (route.Focus != null)
            {
                string id = route.Focus;
                route.Focus = null;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => FocusRow(page, id)));
            }
        }

        private static void FocusRow(DependencyObject root, string id)
        {
            foreach (SettingRow row in Descendants<SettingRow>(root))
                if (row.Id == id) { row.Flash(); return; }
        }

        internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) yield break;
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                var d = child as DependencyObject;
                if (d == null) continue;
                var match = d as T;
                if (match != null) yield return match;
                foreach (T deeper in Descendants<T>(d)) yield return deeper;
            }
        }

        private void OnSearchChanged(string text)
        {
            bool was = _query.Trim().Length > 0;
            _query = text;
            bool now = text.Trim().Length > 0;
            if (now)
            {
                if (!was) _beforeSearch = _route;
                Navigate(new Route { Page = "search" });
            }
            else if (was) Navigate(_beforeSearch ?? new Route());
        }

        private void ClearSearch()
        {
            _query = "";
            _beforeSearch = null;
            _search.Text = "";
        }

        /// <summary>Returns to the previous page (Alt+Left, or the back button of the mouse).</summary>
        public void GoBack()
        {
            if (_route.Page == "search") { ClearSearch(); Navigate(_back.Count > 0 ? _back.Pop() : new Route(), false); return; }
            if (_back.Count > 0) Navigate(_back.Pop(), false);
        }

        /// <summary>Ctrl+Z: undoes the most recent change OptiWin made.</summary>
        public async void UndoLast()
        {
            TweakDef last = _s.Applied.OrderByDescending(pair => pair.Value.Order).Select(pair => _s.Catalog.Find(pair.Key))
                .FirstOrDefault(t => t != null && t.Reversible && !_s.Busy.Contains(t.Id));
            if (last == null) { Toast("Nothing to undo."); return; }
            Outcome outcome = await _s.SetAsync(new[] { last.Id }, false);
            if (outcome != null && outcome.Results.All(r => r.Ok)) Toast("Undone: " + last.Title);
            else Toast("The change could not be undone.", null, null, true);
        }

        public void FocusSearch()
        {
            _search.Focus();
            _search.SelectAll();
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (_dialogCancel != null) { _dialogCancel(); e.Handled = true; }
                else if (_search.Text.Length > 0) { _search.Text = ""; e.Handled = true; }
                return;
            }
            if (_dialogCancel != null) return;
            bool typing = e.OriginalSource is TextBox;
            bool control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool altLeft = e.Key == Key.System && e.SystemKey == Key.Left && (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
            if (altLeft || e.Key == Key.BrowserBack) { GoBack(); e.Handled = true; return; }
            if (e.Key == Key.Z && control && !typing) { UndoLast(); e.Handled = true; return; }
            bool ctrlK = e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool slash = (e.Key == Key.OemQuestion || e.Key == Key.Divide) && Keyboard.Modifiers == ModifierKeys.None && !typing;
            if (ctrlK || slash)
            {
                FocusSearch();
                e.Handled = true;
            }
        }

        private void OnStateChanged(ICollection<string> ids)
        {
            // A setting that became possible (or impossible) changes the layout of its page: rebuild it, keeping the place.
            string unavailable = UnavailableKey();
            if (unavailable != _unavailable && _route.Page != "home")
            {
                double offset = _scroll.VerticalOffset;
                Navigate(_route, false);
                _scroll.ScrollToVerticalOffset(offset);
                UpdateBar();
                return;
            }
            foreach (Action<ICollection<string>> update in _live.ToList()) update(ids);
            UpdateRail();
            UpdateBar();
        }

        // ---- actions ------------------------------------------------------------------------

        public async void Toggle(TweakDef t, bool on)
        {
            await _s.SetAsync(new[] { t.Id }, on);
        }

        public async void Install(TweakDef t)
        {
            Outcome outcome = await _s.SetAsync(new[] { t.Id }, true);
            if (outcome != null && outcome.Results.All(r => r.Ok)) Toast("Installation finished.");
        }

        public void Uninstall(TweakDef t)
        {
            Dialog("Uninstall " + t.Title + "?",
                "The app is removed from your account. You can reinstall it from the Microsoft Store.",
                null, "Uninstall", "Cancel", true, async () =>
                {
                    Outcome outcome = await _s.SetAsync(new[] { t.Id }, true);
                    if (outcome != null && outcome.Results.All(r => r.Ok)) Toast(t.Title + " was uninstalled.");
                });
        }

        public async void TurnOnMany(IList<string> ids)
        {
            await TurnOn(ids, null);
        }

        /// <summary>Turns settings on, then says what happened, with a way back. Returns those that worked.</summary>
        private async Task<List<string>> TurnOn(IList<string> ids, string doneMessage)
        {
            for (int i = 0; i < ids.Count; i++) _s.Stagger[ids[i]] = i * 45;
            Outcome outcome = await _s.SetAsync(ids, true);
            _s.Stagger.Clear();
            if (outcome == null) return new List<string>();
            List<string> done = outcome.Results.Where(r => r.Ok).Select(r => r.Id).ToList();
            int failed = outcome.Results.Count - done.Count;
            if (done.Count == 0) { Toast(ids.Count == 1 ? "The change could not be made." : "None of the changes could be made.", null, null, true); return done; }
            string message = doneMessage ?? done.Count + Kit.Plural(done.Count, " change applied", " changes applied");
            if (failed > 0)
                message += message.EndsWith(".", StringComparison.Ordinal) ? " " + failed + Kit.Plural(failed, " change failed.", " changes failed.") : ", " + failed + " failed";
            Toast(message, "Undo", () => UndoMany(done));
            return done;
        }

        public async void UndoMany(IList<string> ids)
        {
            Outcome outcome = await _s.SetAsync(ids, false);
            if (outcome == null) return;
            int done = outcome.Results.Count(r => r.Ok);
            if (done > 0) Toast(done + Kit.Plural(done, " change undone", " changes undone"));
            else Toast("The changes could not be undone.", null, null, true);
        }

        /// <summary>Shows what is about to change, so nothing changes unseen.</summary>
        public void Review(IList<string> ids)
        {
            ReviewChanges(null, ids, new string[0]);
        }

        /// <summary>
        /// A style is a set of settings applied together. Its review lists them; once applied,
        /// File Explorer restarts by itself so the new look shows at once.
        /// </summary>
        public void ApplyStyle(StyleDef style)
        {
            List<string> on = style.Settings.Select(_s.Catalog.Find)
                .Where(t => t != null && !_s.IsNA(t) && !_s.ShownOn(t) && !_s.Busy.Contains(t.Id)).Select(t => t.Id).ToList();
            List<string> off = style.Off.Select(_s.Catalog.Find)
                .Where(t => t != null && _s.ByOptiWin(t) && _s.ShownOn(t) && !_s.Busy.Contains(t.Id)).Select(t => t.Id).ToList();
            if (on.Count == 0 && off.Count == 0) { Toast("The " + style.Name + " look is already on."); return; }
            ReviewChanges(style, on, off);
        }

        /// <summary>True when every setting of a style that concerns this PC is on.</summary>
        public bool StyleIsOn(StyleDef style)
        {
            List<TweakDef> settings = style.Settings.Select(_s.Catalog.Find).Where(t => t != null && !_s.IsNA(t)).ToList();
            return settings.Count > 0 && settings.All(_s.ShownOn) &&
                   !style.Off.Select(_s.Catalog.Find).Any(t => t != null && _s.ByOptiWin(t) && _s.ShownOn(t));
        }

        private void ReviewChanges(StyleDef style, IList<string> on, IList<string> off)
        {
            int total = on.Count + off.Count;
            if (total == 0) return;
            var boxes = new List<KeyValuePair<string, CheckBox>>();
            var offBoxes = new List<KeyValuePair<string, CheckBox>>();
            var body = new StackPanel();
            foreach (IGrouping<string, TweakDef> group in on.Select(id => _s.Catalog.Find(id)).GroupBy(t => t.Module))
            {
                ModuleDef m = _s.Catalog.Module(group.Key);
                body.Children.Add(ReviewHeading(m.Key, Xaml.ModuleIcons[m.Key], m.Key == Startup.ModuleKey ? "Stop starting with Windows" : m.Label));
                foreach (TweakDef t in group) body.Children.Add(ReviewBox(t, boxes));
            }
            if (off.Count > 0)
            {
                body.Children.Add(ReviewHeading("History", "history", "Put back as before"));
                foreach (string id in off) body.Children.Add(ReviewBox(_s.Catalog.Find(id), offBoxes));
            }

            int admin = on.Concat(off).Count(id => _s.Catalog.Find(id).Admin && !_s.IsAdmin);
            string text = "Untick anything you would rather keep as it is.";
            if (admin > 0)
                text += " Windows will ask for administrator permission for " + admin +
                        Kit.Plural(admin, " change, marked with a shield.", " changes, marked with a shield.");
            bool explorer = on.Concat(off).Any(id => _s.Catalog.Find(id).Restart == RestartKind.Explorer);
            if (style != null && explorer) text += " The taskbar then restarts for a second to show the new look. Your apps stay open; open File Explorer windows close.";

            Func<List<KeyValuePair<string, CheckBox>>, List<string>> chosen = list => list.Where(b => b.Value.IsChecked == true).Select(b => b.Key).ToList();
            string title = style != null ? "Apply the " + style.Name + " look" : "Apply " + total + Kit.Plural(total, " change", " changes");
            Button confirm = Dialog(title, text, body, "Apply (" + total + ")", "Cancel", false,
                () => ApplyReviewed(chosen(boxes), chosen(offBoxes), style));
            RoutedEventHandler recount = (s, e) =>
            {
                int n = chosen(boxes).Count + chosen(offBoxes).Count;
                confirm.Content = "Apply (" + n + ")";
                confirm.IsEnabled = n > 0;
            };
            foreach (var pair in boxes.Concat(offBoxes)) { pair.Value.Checked += recount; pair.Value.Unchecked += recount; }
        }

        private static FrameworkElement ReviewHeading(string tileKey, string glyph, string label)
        {
            var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 14, 0, 4) };
            heading.Children.Add(Kit.Tile(tileKey, glyph, 18));
            TextBlock text = Kit.Text(label, 13, "Text2", true);
            text.Margin = new Thickness(8, 0, 0, 1);
            text.VerticalAlignment = VerticalAlignment.Center;
            heading.Children.Add(text);
            return heading;
        }

        private CheckBox ReviewBox(TweakDef t, List<KeyValuePair<string, CheckBox>> into)
        {
            var line = new DockPanel { LastChildFill = true };
            if (t.Admin && !_s.IsAdmin)
            {
                FrameworkElement shield = Kit.Icon("shield");
                shield.Margin = new Thickness(12, 0, 0, 0);
                DockPanel.SetDock(shield, Dock.Right);
                line.Children.Add(shield);
            }
            FrameworkElement picture = Picture(t, 20);
            if (picture != null)
            {
                picture.Margin = new Thickness(0, 0, 10, 0);
                DockPanel.SetDock(picture, Dock.Left);
                line.Children.Add(picture);
            }
            TextBlock title = Kit.Text(t.Title);
            title.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(title);
            var box = new CheckBox { Style = Kit.Style("Check"), IsChecked = true, Content = line };
            AutomationProperties.SetName(box, t.Title);
            into.Add(new KeyValuePair<string, CheckBox>(t.Id, box));
            return box;
        }

        /// <summary>
        /// What a setting looks like at a glance: an app's own icon, or a wallpaper (square to line
        /// up with icons, or wide). Null for the others.
        /// </summary>
        internal static FrameworkElement Picture(TweakDef t, double height, bool wide = false)
        {
            if (t.IconPath != null) return Kit.ProgramIcon(t.IconPath, t.Title, height);
            if (t.Handler == "startup-task") return Kit.LetterTile(t.Title, height);
            string design;
            if (t.Handler == "wallpaper" && t.Data.TryGetValue("design", out design))
                return Kit.Picture(Wallpapers.Thumbnail(design), wide ? Math.Round(height * 16 / 9) : height, height, Math.Max(3, height / 4));
            return null;
        }

        /// <summary>A startup app, from the Run keys, a Startup folder or the Store.</summary>
        internal static bool IsApp(TweakDef t) { return t.IconPath != null || t.Handler == "startup-task"; }

        private async void ApplyReviewed(List<string> on, List<string> off, StyleDef style)
        {
            if (off.Count > 0)
            {
                Outcome undone = await _s.SetAsync(off, false);
                int n = undone == null ? 0 : undone.Results.Count(r => r.Ok);
                if (on.Count == 0 && undone != null) Toast(n + Kit.Plural(n, " change undone", " changes undone"));
            }
            string message = style == null ? null : "The " + style.Name + " look is on.";
            if (message != null && on.Contains("look.taskbar-autohide"))
                message += " The taskbar now hides: move the pointer to the bottom edge of the screen to bring it back.";
            if (on.Count > 0) await TurnOn(on, message);
            if (style != null && _s.PendingExplorer > 0)
            {
                try { await _s.RestartExplorerAsync(); }
                catch (Exception) { Toast("File Explorer could not be restarted. Use the button at the bottom of the window to try again.", null, null, true); }
            }
        }

        // ---- restart bar --------------------------------------------------------------------

        private void UpdateBar()
        {
            string key = _s.PendingExplorer + "|" + _s.PendingSignIn + "|" + _s.PendingReboot + "|" + _s.PendingTerminal;
            if ((string)_bar.Tag == key) return;
            _bar.Tag = key;

            var row = new DockPanel { LastChildFill = true };
            if (_s.PendingExplorer > 0)
            {
                Button restart = null;
                restart = Kit.Button("Restart File Explorer", "Btn", async () =>
                {
                    restart.IsEnabled = false;
                    await _s.RestartExplorerAsync();
                });
                restart.Margin = new Thickness(16, 0, 0, 0);
                restart.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(restart, Dock.Right);
                row.Children.Add(restart);
                row.Children.Add(BarText("Restart File Explorer to see " + _s.PendingExplorer + Kit.Plural(_s.PendingExplorer, " change", " changes") +
                    ". The taskbar disappears for a second. Your apps stay open; open File Explorer windows close."));
            }
            else if ((_s.PendingSignIn || _s.PendingReboot || _s.PendingTerminal) && _barDismissed != key)
            {
                Button ok = Kit.Button("Got it", "Btn", () => { _barDismissed = key; _bar.Tag = null; UpdateBar(); });
                ok.Margin = new Thickness(16, 0, 0, 0);
                ok.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(ok, Dock.Right);
                row.Children.Add(ok);
                row.Children.Add(BarText(_s.PendingReboot ? "Some changes will appear after you restart the PC."
                    : _s.PendingSignIn ? "Some changes will appear the next time you sign in."
                    : "Close Windows Terminal and open it again to see its new look."));
            }
            _bar.Child = row.Children.Count > 0 ? row : null;
            _bar.Visibility = row.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static TextBlock BarText(string text)
        {
            TextBlock block = Kit.Text(text);
            block.VerticalAlignment = VerticalAlignment.Center;
            block.MaxWidth = 620;
            AutomationProperties.SetLiveSetting(block, AutomationLiveSetting.Polite);
            return block;
        }

        // ---- notification -------------------------------------------------------------------

        public void Toast(string message, string action = null, Action onAction = null, bool bad = false)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            TextBlock text = Kit.Text(message);
            text.VerticalAlignment = VerticalAlignment.Center;
            text.MaxWidth = 380;
            AutomationProperties.SetLiveSetting(text, bad ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
            row.Children.Add(text);
            if (action != null)
            {
                Button link = Kit.Button(action, "Link", () => { HideToast(); onAction(); });
                link.Margin = new Thickness(10, 0, 0, 0);
                link.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(link);
            }
            var close = new Button { Style = Kit.Style("Ghost"), Content = Kit.Icon("close"), Width = 28, Height = 28, Margin = new Thickness(8, 0, 0, 0) };
            AutomationProperties.SetName(close, "Close");
            close.Click += (s, e) => HideToast();
            row.Children.Add(close);

            var card = new Border
            {
                Padding = new Thickness(16, 8, 8, 8),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Child = row,
                Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Direction = 270, Opacity = 0.22, Color = Colors.Black },
            };
            card.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, bad ? "Bad" : "Stroke");
            card.MouseEnter += (s, e) => _toastTimer.Stop();
            card.MouseLeave += (s, e) => _toastTimer.Start();

            _toastHost.Children.Clear();
            _toastHost.Children.Add(card);
            _toastTimer.Stop();
            _toastTimer.Interval = TimeSpan.FromSeconds(action != null ? 9 : 5);
            _toastTimer.Start();
        }

        private void HideToast()
        {
            _toastTimer.Stop();
            _toastHost.Children.Clear();
        }

        // ---- dialog -------------------------------------------------------------------------

        /// <summary>A dialog inside the window. Returns its confirm button, so callers can update it.</summary>
        public Button Dialog(string title, string text, FrameworkElement body, string confirm, string cancel, bool danger, Action onConfirm)
        {
            IInputElement opener = Keyboard.FocusedElement;
            Action close = () =>
            {
                _dialogHost.Children.Clear();
                _dialogHost.Visibility = Visibility.Collapsed;
                _dialogCancel = null;
                KeyboardNavigation.SetTabNavigation(_main, KeyboardNavigationMode.Continue);
                var back = opener as UIElement;
                if (back != null && back.IsVisible) back.Focus();
            };

            Button ok = Kit.Button(confirm, "BtnAccent", () => { close(); onConfirm(); });
            Button no = Kit.Button(cancel, "Btn", close);
            ok.IsDefault = !danger;
            no.Margin = new Thickness(8, 0, 0, 0);

            var head = new StackPanel { Margin = new Thickness(24, 22, 24, 10) };
            head.Children.Add(Kit.Text(title, 20, "Text", true));
            if (text != null)
            {
                TextBlock lede = Kit.Text(text, 14, "Text2");
                lede.Margin = new Thickness(0, 8, 0, 0);
                head.Children.Add(lede);
            }

            var foot = new Grid();
            foot.ColumnDefinitions.Add(new ColumnDefinition());
            foot.ColumnDefinitions.Add(new ColumnDefinition());
            SetColumn(no, 1);
            foot.Children.Add(ok);
            foot.Children.Add(no);
            var footBand = new Border { Padding = new Thickness(24, 16, 24, 16), BorderThickness = new Thickness(0, 1, 0, 0), CornerRadius = new CornerRadius(0, 0, 7, 7), Child = foot };
            footBand.Paint(Border.BackgroundProperty, "Layer2").Paint(Border.BorderBrushProperty, "Stroke");

            var layout = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(head, Dock.Top);
            DockPanel.SetDock(footBand, Dock.Bottom);
            layout.Children.Add(head);
            layout.Children.Add(footBand);
            if (body != null)
            {
                body.Margin = new Thickness(16, 0, 16, 16);
                layout.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = body });
            }
            else layout.Children.Add(new Border { Height = 8 });

            var card = new Border
            {
                Width = 540,
                MaxHeight = 620,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Child = layout,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(24),
                Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 12, Direction = 270, Opacity = 0.3, Color = Colors.Black },
            };
            card.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "Stroke");
            KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
            AutomationProperties.SetName(card, title);

            _dialogHost.Children.Clear();
            _dialogHost.Children.Add(card);
            _dialogHost.Visibility = Visibility.Visible;
            _dialogCancel = close;
            _dialogConfirm = ok;
            KeyboardNavigation.SetTabNavigation(_main, KeyboardNavigationMode.None);
            HideToast();
            // A destructive dialog starts on Cancel; the others on their first control.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (danger) no.Focus();
                else card.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            }));
            return ok;
        }

        public bool DialogOpen { get { return _dialogCancel != null; } }

        public void CloseDialog()
        {
            if (_dialogCancel != null) _dialogCancel();
        }

        /// <summary>Presses the dialog's main button, as a click would (used to render screenshots).</summary>
        public void ConfirmDialog()
        {
            if (_dialogCancel != null && _dialogConfirm != null && _dialogConfirm.IsEnabled)
                _dialogConfirm.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }

        /// <summary>The row of a setting on the current page, or null.</summary>
        public SettingRow Row(string id)
        {
            return Descendants<SettingRow>(_page.Content as DependencyObject).FirstOrDefault(r => r.Id == id);
        }

        public void SearchFor(string text)
        {
            _search.Text = text;
        }
    }
}
