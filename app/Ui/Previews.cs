using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace OptiWin.Ui
{
    /// <summary>
    /// "Before / after" sketches for the settings you can see. They are drawings, not screenshots:
    /// just enough to recognise what will change.
    /// </summary>
    internal static class Previews
    {
        private static readonly Dictionary<string, Func<bool, FrameworkElement>> Scenes =
            new Dictionary<string, Func<bool, FrameworkElement>>
        {
            { "extensions", after => Files(after) },
            { "menu", after => Menu(after) },
            { "compact", after => Rows(after ? 8 : 5, after ? 5 : 12) },
            { "taskbar", after => Taskbar(after, false) },
            { "labels", after => Taskbar(true, after) },
            { "scrollbar", after => Pane(after) },
            { "search", after => SearchResults(after) },
        };

        public static bool Exists(string name) { return name != null && Scenes.ContainsKey(name); }

        public static FrameworkElement Build(string name)
        {
            var pair = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 28, 0) };
            pair.Children.Add(Frame(Scenes[name](false), "Before"));
            pair.Children.Add(Frame(Scenes[name](true), "After"));
            AutomationProperties.SetName(pair, "Sketch of before and after");
            return pair;
        }

        private static FrameworkElement Frame(FrameworkElement content, string caption)
        {
            var frame = new Border
            {
                Width = 176,
                Height = 104,
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Child = content,
                ClipToBounds = true,
            };
            frame.Paint(Border.BackgroundProperty, "Bg").Paint(Border.BorderBrushProperty, "Stroke");
            var label = Kit.Text(caption, 12, "Text2");
            label.Margin = new Thickness(0, 6, 0, 0);
            var stack = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            stack.Children.Add(frame);
            stack.Children.Add(label);
            return stack;
        }

        private static Rectangle Bar(double width, double height = 6, double opacity = 0.5, string color = "StrokeControl")
        {
            var bar = new Rectangle { Width = width, Height = height, RadiusX = 3, RadiusY = 3, Opacity = opacity, HorizontalAlignment = HorizontalAlignment.Left };
            return bar.Paint(Shape.FillProperty, color);
        }

        // ---- scenes -------------------------------------------------------------------------

        private static FrameworkElement Files(bool after)
        {
            var list = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0) };
            list.Children.Add(FileRow("invoice.pdf", after ? ".exe" : null));
            list.Children.Add(FileRow(after ? "holiday.jpg" : "holiday", null));
            return list;
        }

        private static FrameworkElement FileRow(string name, string danger)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 5) };
            var sheet = new Border { Width = 12, Height = 15, CornerRadius = new CornerRadius(2), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) };
            sheet.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "StrokeControl");
            var text = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center }.Paint(TextBlock.ForegroundProperty, "Text");
            text.Inlines.Add(new Run(name));
            if (danger != null)
            {
                var run = new Run(danger) { FontWeight = FontWeights.Bold };
                run.SetResourceReference(TextElement.ForegroundProperty, "Bad");
                text.Inlines.Add(run);
            }
            row.Children.Add(sheet);
            row.Children.Add(text);
            return row;
        }

        private static FrameworkElement Menu(bool after)
        {
            var items = new StackPanel();
            int count = after ? 8 : 3;
            for (int i = 0; i < count; i++)
            {
                Rectangle bar = Bar(i % 2 == 0 ? 78 : 62, 5, 0.55);
                bar.Margin = new Thickness(0, 0, 0, 5);
                items.Children.Add(bar);
            }
            if (!after)
            {
                var more = Kit.Text("Show more options", 9, "Text2");
                more.Margin = new Thickness(0, 2, 0, 0);
                items.Children.Add(more);
            }
            var card = new Border
            {
                Width = 104,
                Padding = new Thickness(7, 7, 7, 3),
                CornerRadius = new CornerRadius(5),
                BorderThickness = new Thickness(1),
                Child = items,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 9, 0, 0),
            };
            return card.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "Stroke");
        }

        private static FrameworkElement Rows(int count, double gap)
        {
            var list = new StackPanel { Margin = new Thickness(12, 10, 12, 0) };
            for (int i = 0; i < count; i++)
            {
                Rectangle bar = Bar(i % 2 == 0 ? 118 : 86);
                bar.Margin = new Thickness(0, 0, 0, gap);
                list.Children.Add(bar);
            }
            return list;
        }

        private static FrameworkElement Taskbar(bool left, bool labels)
        {
            var strip = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 0),
            };
            strip.Children.Add(Square("Accent", 1));
            if (labels)
            {
                strip.Children.Add(Pill("Budget"));
                strip.Children.Add(Pill("Photos"));
            }
            else
            {
                for (int i = 0; i < (left ? 3 : 4); i++) strip.Children.Add(Square("StrokeControl", 0.7));
            }
            var bar = new Border { Height = 22, VerticalAlignment = VerticalAlignment.Bottom, BorderThickness = new Thickness(0, 1, 0, 0), Child = strip };
            return bar.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "Stroke");
        }

        private static FrameworkElement Square(string color, double opacity)
        {
            var square = new Rectangle { Width = 11, Height = 11, RadiusX = 3, RadiusY = 3, Opacity = opacity, Margin = new Thickness(0, 0, 5, 0) };
            return square.Paint(Shape.FillProperty, color);
        }

        private static FrameworkElement Pill(string label)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            var dot = new Rectangle { Width = 7, Height = 7, RadiusX = 2, RadiusY = 2, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(dot.Paint(Shape.FillProperty, "StrokeControl"));
            content.Children.Add(new TextBlock { Text = label, FontSize = 8, VerticalAlignment = VerticalAlignment.Center }.Paint(TextBlock.ForegroundProperty, "Text"));
            var pill = new Border { Height = 15, Padding = new Thickness(5, 0, 5, 0), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 5, 0), Child = content };
            return pill.Paint(Border.BackgroundProperty, "Hover");
        }

        private static FrameworkElement Pane(bool thick)
        {
            var lines = new StackPanel { Margin = new Thickness(10, 10, 18, 0) };
            for (int i = 0; i < 5; i++)
            {
                Rectangle bar = Bar(i % 2 == 0 ? 96 : 70);
                bar.Margin = new Thickness(0, 0, 0, 9);
                lines.Children.Add(bar);
            }
            var thumb = new Rectangle
            {
                Width = thick ? 6 : 2,
                Height = 26,
                RadiusX = 3,
                RadiusY = 3,
                Opacity = thick ? 1 : 0.45,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 8, 3, 0),
            }.Paint(Shape.FillProperty, "StrokeControl");
            var grid = new Grid();
            grid.Children.Add(lines);
            grid.Children.Add(thumb);
            var pane = new Border { Margin = new Thickness(14, 10, 14, 10), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Child = grid };
            return pane.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "Stroke");
        }

        private static FrameworkElement SearchResults(bool after)
        {
            var list = new StackPanel { Margin = new Thickness(12, 10, 12, 0) };
            var box = new Border { Height = 14, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8) };
            list.Children.Add(box.Paint(Border.BackgroundProperty, "Layer").Paint(Border.BorderBrushProperty, "StrokeControl"));
            bool[] web = after ? new[] { false, false } : new[] { false, true, true, false };
            foreach (bool isWeb in web)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 7), LastChildFill = false };
                if (isWeb)
                {
                    var tag = new Border { CornerRadius = new CornerRadius(3), Padding = new Thickness(4, 0, 4, 0) }.Paint(Border.BackgroundProperty, "AccentSoft");
                    tag.Child = new TextBlock { Text = "Web", FontSize = 9 }.Paint(TextBlock.ForegroundProperty, "Text");
                    DockPanel.SetDock(tag, Dock.Right);
                    row.Children.Add(tag);
                }
                Rectangle bar = Bar(isWeb ? 100 : 124);
                bar.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(bar);
                list.Children.Add(row);
            }
            return list;
        }
    }
}
