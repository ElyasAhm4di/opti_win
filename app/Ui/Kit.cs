using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using OptiWin.Core;

namespace OptiWin.Ui
{
    /// <summary>
    /// Colours. Neutrals are those of Windows 11; the only colour is the accent the person chose
    /// in Windows, adjusted when needed so text on it stays readable.
    /// </summary>
    internal static class Theme
    {
        public static bool Dark { get; private set; }
        public static bool HighContrast { get; private set; }

        private static readonly Color DefaultLightAccent = Color.FromRgb(0x00, 0x5F, 0xB8);
        private static readonly Color DefaultDarkAccent = Color.FromRgb(0x60, 0xCD, 0xFF);

        public static void Apply(ResourceDictionary target, bool dark, Color? systemAccent, bool highContrast = false)
        {
            HighContrast = highContrast;
            if (highContrast)
            {
                // The person chose their own colours in Windows: use exactly those.
                Color window = SystemColors.WindowColor, text = SystemColors.WindowTextColor, pick = SystemColors.HighlightColor;
                Dark = Contrast(window, Colors.White) > Contrast(window, Colors.Black);
                foreach (string key in new[] { "Bg", "Layer", "Layer2", "Rail" }) Set(target, key, window);
                foreach (string key in new[] { "Stroke", "StrokeControl", "Text", "Text2", "Ok", "Warn", "Bad" }) Set(target, key, text);
                Set(target, "Text3", SystemColors.GrayTextColor);
                Set(target, "Hover", Color.FromArgb(64, pick.R, pick.G, pick.B));
                Set(target, "AccentSoft", Color.FromArgb(64, pick.R, pick.G, pick.B));
                Set(target, "Accent", pick);
                Set(target, "OnAccent", SystemColors.HighlightTextColor);
                Set(target, "Scrim", "#A0000000");
                return;
            }
            Dark = dark;
            Color accent = Readable(systemAccent ?? (dark ? DefaultDarkAccent : DefaultLightAccent), dark);

            Set(target, "Bg", dark ? "#202020" : "#F3F3F3");
            Set(target, "Rail", dark ? "#1A1A1A" : "#E9E9EB");
            Set(target, "Layer", dark ? "#2B2B2B" : "#FBFBFB");
            Set(target, "Layer2", dark ? "#262626" : "#F5F5F5");
            Set(target, "Hover", dark ? "#0FFFFFFF" : "#0C000000");
            Set(target, "Stroke", dark ? "#3B3B3B" : "#E3E3E3");
            Set(target, "StrokeControl", dark ? "#9C9C9C" : "#868686");
            Set(target, "Text", dark ? "#FFFFFF" : "#1A1A1A");
            Set(target, "Text2", dark ? "#CDCDCD" : "#5C5C5C");
            Set(target, "Text3", dark ? "#969696" : "#8A8A8A");
            Set(target, "Ok", dark ? "#6CCB5F" : "#0F7B0F");
            Set(target, "Warn", dark ? "#FCE100" : "#8A5100");
            Set(target, "Bad", dark ? "#FF99A4" : "#C42B1C");
            Set(target, "Scrim", dark ? "#80000000" : "#52000000");
            Set(target, "Accent", accent);
            Set(target, "OnAccent", dark ? Colors.Black : Colors.White);
            Set(target, "AccentSoft", Color.FromArgb((byte)(dark ? 46 : 26), accent.R, accent.G, accent.B));
        }

        private static void Set(ResourceDictionary target, string key, string hex)
        {
            Set(target, key, (Color)ColorConverter.ConvertFromString(hex));
        }

        private static void Set(ResourceDictionary target, string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            target[key] = brush;
        }

        /// <summary>Darkens (light theme) or lightens (dark theme) the accent until text on it reads well.</summary>
        internal static Color Readable(Color accent, bool dark)
        {
            Color against = dark ? Color.FromRgb(43, 43, 43) : Colors.White;
            Color toward = dark ? Colors.White : Colors.Black;
            double wanted = dark ? 6 : 5;
            for (int i = 0; i < 24 && Contrast(accent, against) < wanted; i++) accent = Mix(accent, toward, 0.1);
            return accent;
        }

        internal static double Contrast(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        private static double Luminance(Color c)
        {
            return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        }

        private static double Linear(byte channel)
        {
            double v = channel / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        private static Color Mix(Color a, Color b, double t)
        {
            return Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static bool SystemIsDark(IPlatform p)
        {
            RegValue v = p.RegGet(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme");
            return v != null && Convert.ToString(v.Value) == "0";
        }

        /// <summary>The Windows accent colour, stored as 0xAABBGGRR.</summary>
        public static Color? SystemAccent(IPlatform p)
        {
            RegValue v = p.RegGet(@"HKCU\Software\Microsoft\Windows\DWM", "AccentColor");
            if (v == null || v.Kind != RegKind.DWord) return null;
            long raw = Convert.ToInt64(v.Value);
            return Color.FromRgb((byte)(raw & 0xFF), (byte)((raw >> 8) & 0xFF), (byte)((raw >> 16) & 0xFF));
        }
    }

    /// <summary>Small building blocks shared by every screen.</summary>
    internal static class Kit
    {
        public static readonly FontFamily Font = new FontFamily("Segoe UI");
        public static readonly FontFamily Mono = new FontFamily("Cascadia Mono, Consolas, Courier New");

        /// <summary>Off when Windows has animations turned off, and when rendering screenshots.</summary>
        public static bool Motion = true;

        private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        public static void InstallStyles(ResourceDictionary target)
        {
            target.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Xaml.Styles));
        }

        public static Style Style(string key) { return (Style)Application.Current.FindResource(key); }

        /// <summary>Colours an element with a named theme colour, so it follows theme changes.</summary>
        public static T Paint<T>(this T element, DependencyProperty property, string key) where T : FrameworkElement
        {
            element.SetResourceReference(property, key);
            return element;
        }

        public static TextBlock Text(string text, double size = 14, string color = "Text", bool bold = false)
        {
            var block = new TextBlock
            {
                Text = text ?? "",
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = Math.Round(size * 1.42),
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            return block.Paint(TextBlock.ForegroundProperty, color);
        }

        public static FrameworkElement Icon(string name, double size = 16, string color = "Text2")
        {
            var path = new Path
            {
                Data = Geometry.Parse(Xaml.Icons[name]),
                StrokeThickness = 1.25,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
            };
            path.Paint(Shape.StrokeProperty, color);
            var canvas = new Canvas { Width = 16, Height = 16 };
            canvas.Children.Add(path);
            return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center, Stretch = Stretch.Uniform };
        }

        public static Button Button(string label, string style, Action onClick, string name = null)
        {
            var button = new Button { Content = label, Style = Style(style) };
            if (name != null) AutomationProperties.SetName(button, name);
            if (onClick != null) button.Click += (s, e) => onClick();
            return button;
        }

        public static FrameworkElement Spinner()
        {
            var arc = new Path
            {
                Data = Geometry.Parse("M 7,1 A 6,6 0 1 1 1,7"),
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 14,
                Height = 14,
                RenderTransformOrigin = new Point(0.5, 0.5),
                VerticalAlignment = VerticalAlignment.Center,
            };
            arc.Paint(Shape.StrokeProperty, "StrokeControl");
            if (Motion)
            {
                var rotate = new RotateTransform();
                arc.RenderTransform = rotate;
                rotate.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(700)) { RepeatBehavior = RepeatBehavior.Forever });
            }
            return arc;
        }

        /// <summary>Moves a property to a value, animated only when motion is on and asked for.</summary>
        public static void Slide(IAnimatable target, DependencyProperty property, double to, int ms, bool animate, int delayMs = 0)
        {
            if (!animate || !Motion)
            {
                target.BeginAnimation(property, null);
                ((DependencyObject)target).SetValue(property, to);
                return;
            }
            var animation = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
            {
                EasingFunction = Ease,
                BeginTime = TimeSpan.FromMilliseconds(delayMs),
            };
            target.BeginAnimation(property, animation);
        }

        public static string Plural(int n, string one, string many) { return n == 1 ? one : many; }

        /// <summary>"A", "A and B", "A, B and C".</summary>
        public static string List(IList<string> items)
        {
            if (items.Count == 0) return "";
            if (items.Count == 1) return items[0];
            return string.Join(", ", items.Take(items.Count - 1)) + " and " + items[items.Count - 1];
        }

        // ---- coloured tiles, as in the macOS System Settings sidebar -------------------------

        private static readonly Dictionary<string, string> TileColours = new Dictionary<string, string>
        {
            { "Home", "#636366" }, { "Explorer", "#3B82F6" }, { "Desktop", "#5E5CE6" }, { "Look", "#FF9F0A" },
            { "Search", "#32ADE6" }, { "Quiet", "#FF375F" }, { "Startup", "#30D158" }, { "Developer", "#3A3A3C" },
            { "Apps", "#BF5AF2" }, { "History", "#8E8E93" },
        };

        /// <summary>A small coloured square with a white symbol: the icon of a section.</summary>
        public static FrameworkElement Tile(string key, string glyph, double size)
        {
            string hex;
            Color baseColour = (Color)ColorConverter.ConvertFromString(TileColours.TryGetValue(key, out hex) ? hex : "#8E8E93");
            var path = new Path
            {
                Data = Geometry.Parse(Xaml.Icons[glyph]),
                StrokeThickness = 1.45,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
            };
            var canvas = new Canvas { Width = 16, Height = 16 };
            canvas.Children.Add(path);
            var symbol = new Viewbox { Width = size * 0.62, Height = size * 0.62, Child = canvas };

            var tile = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.24),
                Child = symbol,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true,
            };
            if (Theme.HighContrast)
            {
                // Windows high contrast: the person's own colours, no decoration.
                path.SetResourceReference(Shape.StrokeProperty, "Text");
                tile.BorderThickness = new Thickness(1);
                tile.SetResourceReference(Border.BorderBrushProperty, "Text");
                return tile;
            }
            path.Stroke = Brushes.White;
            var fill = new LinearGradientBrush(Lighter(baseColour, 0.16), baseColour, 90);
            fill.Freeze();
            tile.Background = fill;
            return tile;
        }

        private static Color Lighter(Color c, double t)
        {
            return Color.FromRgb((byte)(c.R + (255 - c.R) * t), (byte)(c.G + (255 - c.G) * t), (byte)(c.B + (255 - c.B) * t));
        }

        /// <summary>A picture with rounded corners, filling its box.</summary>
        public static FrameworkElement Picture(ImageSource source, double width, double height, double radius)
        {
            var brush = new ImageBrush(source) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            var picture = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(radius), Background = brush, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            return picture;
        }

        /// <summary>A rounded square with a letter, for apps whose icon cannot be read.</summary>
        public static FrameworkElement LetterTile(string name, double size)
        {
            string[] palette = { "#3B82F6", "#5E5CE6", "#FF9F0A", "#32ADE6", "#FF375F", "#30D158", "#BF5AF2", "#FF6B3D" };
            int index = 0;
            foreach (char c in name ?? "") index = (index * 31 + c) & 0x7FFFFFFF;
            var colour = (Color)ColorConverter.ConvertFromString(palette[index % palette.Length]);
            string letter = string.IsNullOrEmpty(name) ? "?" : char.ToUpperInvariant(name[0]).ToString();
            var text = new TextBlock
            {
                Text = letter,
                FontSize = size * 0.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.24), Child = text, VerticalAlignment = VerticalAlignment.Center };
            var fill = new LinearGradientBrush(Lighter(colour, 0.16), colour, 90);
            fill.Freeze();
            tile.Background = fill;
            return tile;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHDefExtractIcon(string iconFile, int index, uint flags, out IntPtr large, out IntPtr small, uint size);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        private static readonly Dictionary<string, ImageSource> ProgramIcons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The icon of a program, drawn sharp at the requested size, or a letter tile.</summary>
        public static FrameworkElement ProgramIcon(string program, string name, double size)
        {
            ImageSource source = null;
            if (!string.IsNullOrEmpty(program) && !ProgramIcons.TryGetValue(program, out source))
            {
                try
                {
                    IntPtr large, small;
                    if (System.IO.File.Exists(program) && SHDefExtractIcon(program, 0, 0, out large, out small, (uint)(64 | (16 << 16))) == 0 && large != IntPtr.Zero)
                    {
                        try
                        {
                            var bitmap = Imaging.CreateBitmapSourceFromHIcon(large, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            bitmap.Freeze();
                            source = bitmap;
                        }
                        finally
                        {
                            DestroyIcon(large);
                            if (small != IntPtr.Zero) DestroyIcon(small);
                        }
                    }
                }
                catch (Exception) { source = null; }
                ProgramIcons[program] = source;
            }
            if (source == null) return LetterTile(name, size);
            var image = new Image { Source = source, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }

        /// <summary>"today at 14:02", "yesterday at 09:15", "on 12 November at 14:02".</summary>
        public static string When(DateTime at, DateTime now)
        {
            if (at == default(DateTime)) return "";
            int days = (now.Date - at.Date).Days;
            string time = at.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            if (days == 0) return "today at " + time;
            if (days == 1) return "yesterday at " + time;
            return "on " + at.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture) + " at " + time;
        }

        public static string Sentence(string text)
        {
            string s = (text ?? "").Trim();
            if (s.Length == 0) return "";
            s = char.ToUpperInvariant(s[0]) + s.Substring(1);
            return ".!?".IndexOf(s[s.Length - 1]) >= 0 ? s : s + ".";
        }
    }

    /// <summary>The switch. It slides only when its state really changes, never when a page appears.</summary>
    internal sealed class ToggleSwitch : CheckBox
    {
        private Border _fill;
        private Ellipse _knob, _knobOn;
        private readonly TranslateTransform _move = new TranslateTransform();
        private readonly TranslateTransform _moveOn = new TranslateTransform();

        public ToggleSwitch()
        {
            Style = Kit.Style("Switch");
            Checked += (s, e) => Sync(true);
            Unchecked += (s, e) => Sync(true);
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            _fill = GetTemplateChild("fill") as Border;
            _knob = GetTemplateChild("knob") as Ellipse;
            _knobOn = GetTemplateChild("knobOn") as Ellipse;
            if (_knob != null) _knob.RenderTransform = _move;
            if (_knobOn != null) _knobOn.RenderTransform = _moveOn;
            Sync(false);
        }

        private void Sync(bool animate)
        {
            if (_fill == null || _knobOn == null) return;
            double on = IsChecked == true ? 1 : 0;
            Kit.Slide(_fill, OpacityProperty, on, 150, animate);
            Kit.Slide(_knobOn, OpacityProperty, on, 150, animate);
            Kit.Slide(_move, TranslateTransform.XProperty, on * 20, 170, animate);
            Kit.Slide(_moveOn, TranslateTransform.XProperty, on * 20, 170, animate);
        }
    }

    /// <summary>The small switch of the home board: one per recommended setting, showing its real state.</summary>
    internal sealed class MiniSwitch : Grid
    {
        private readonly Border _track, _fill;
        private readonly Ellipse _knob, _knobOn;
        private readonly TranslateTransform _move = new TranslateTransform();
        private readonly TranslateTransform _moveOn = new TranslateTransform();
        private bool? _on;

        public MiniSwitch()
        {
            Width = 22;
            Height = 12;
            _track = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) }.Paint(Border.BorderBrushProperty, "StrokeControl");
            _fill = new Border { CornerRadius = new CornerRadius(6), Opacity = 0 }.Paint(Border.BackgroundProperty, "Accent");
            _knob = Knob("Text2", _move);
            _knobOn = Knob("OnAccent", _moveOn);
            _knobOn.Opacity = 0;
            Children.Add(_track);
            Children.Add(_fill);
            Children.Add(_knob);
            Children.Add(_knobOn);
        }

        private static Ellipse Knob(string color, Transform transform)
        {
            return new Ellipse
            {
                Width = 6,
                Height = 6,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(3, 0, 0, 0),
                RenderTransform = transform,
            }.Paint(Shape.FillProperty, color);
        }

        public void Set(bool on, int delayMs = 0)
        {
            if (_on == on) return;
            bool animate = _on != null;
            _on = on;
            double v = on ? 1 : 0;
            Kit.Slide(_fill, OpacityProperty, v, 180, animate, delayMs);
            Kit.Slide(_knobOn, OpacityProperty, v, 180, animate, delayMs);
            Kit.Slide(_move, TranslateTransform.XProperty, v * 10, 220, animate, delayMs);
            Kit.Slide(_moveOn, TranslateTransform.XProperty, v * 10, 220, animate, delayMs);
        }
    }
}
