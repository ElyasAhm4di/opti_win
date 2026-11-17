using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OptiWin.Ui
{
    /// <summary>
    /// Original wallpapers, drawn at the screen's exact resolution: a dusk sky in the spirit of
    /// macOS, northern lights over mountains like popular Linux desktops, and soft pastel light.
    /// Nothing is copied from Apple or anyone else: shapes and gradients are generated here.
    /// </summary>
    internal static class Wallpapers
    {
        public static readonly string[] Designs = { "dusk", "aurora", "pastel" };

        private static readonly Dictionary<string, ImageSource> Thumbs = new Dictionary<string, ImageSource>();

        /// <summary>Draws a design into a PNG file. Safe to call from any thread.</summary>
        public static void RenderToFile(string design, int width, int height, string path)
        {
            Exception failure = null;
            // WPF draws only on a single-threaded apartment thread.
            var thread = new Thread(() =>
            {
                try
                {
                    BitmapSource bitmap = Render(design, width, height);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using (FileStream file = File.Create(path)) encoder.Save(file);
                }
                catch (Exception error) { failure = error; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) throw new InvalidOperationException("The wallpaper could not be drawn: " + failure.Message, failure);
        }

        /// <summary>A small picture of a design, for previews.</summary>
        public static ImageSource Thumbnail(string design)
        {
            ImageSource thumb;
            if (Thumbs.TryGetValue(design, out thumb)) return thumb;
            thumb = Render(design, 384, 216);
            Thumbs[design] = thumb;
            return thumb;
        }

        public static BitmapSource Render(string design, int width, int height)
        {
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                switch (design)
                {
                    case "aurora": Aurora(dc, width, height); break;
                    case "pastel": Pastel(dc, width, height); break;
                    default: Dusk(dc, width, height); break;
                }
            }
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        // ---- designs ------------------------------------------------------------------------

        private static void Dusk(DrawingContext dc, double w, double h)
        {
            dc.DrawRectangle(Vertical(("#141133", 0), ("#3B1F6B", 0.38), ("#9C3D7E", 0.7), ("#F0845A", 1)), null, new Rect(0, 0, w, h));
            Glow(dc, 0.80 * w, 0.98 * h, 0.75 * w, 0.62 * h, "#FFB36B", 0.65);
            Glow(dc, 0.12 * w, 0.88 * h, 0.60 * w, 0.45 * h, "#FF6F91", 0.45);
            Glow(dc, 0.50 * w, 0.12 * h, 0.70 * w, 0.40 * h, "#4B3BD1", 0.35);
            Glow(dc, 0.88 * w, 0.22 * h, 0.35 * w, 0.30 * h, "#7A5CFF", 0.25);

            // Layered dunes, lighter at the back, darker at the front, for depth.
            string[] colours = { "#E2687E", "#C8507A", "#8E3B78", "#3A1F5C" };
            double[] alphas = { 0.35, 0.42, 0.55, 0.85 };
            for (int i = 0; i < 4; i++)
            {
                double y = h * (0.60 + 0.095 * i);
                double lift = h * (0.11 - 0.015 * i);
                var figure = new PathFigure { StartPoint = new Point(-0.05 * w, y), IsClosed = true };
                figure.Segments.Add(new BezierSegment(
                    new Point((0.22 + 0.05 * i) * w, y - lift),
                    new Point((0.58 - 0.04 * i) * w, y + 0.08 * h),
                    new Point(1.05 * w, y - 0.05 * h + 0.02 * h * i), true));
                figure.Segments.Add(new LineSegment(new Point(1.05 * w, h * 1.02), true));
                figure.Segments.Add(new LineSegment(new Point(-0.05 * w, h * 1.02), true));
                var geometry = new PathGeometry(new[] { figure });
                dc.DrawGeometry(Vertical((colours[i], 0, alphas[i]), (colours[i], 1, Math.Min(1, alphas[i] + 0.25))), null, geometry);
            }
            Vignette(dc, w, h, 0.28);
        }

        private static void Aurora(DrawingContext dc, double w, double h)
        {
            dc.DrawRectangle(Vertical(("#070B14", 0), ("#0F1A2B", 0.55), ("#1B2A3D", 1)), null, new Rect(0, 0, w, h));

            var random = new Random(7);
            double scale = w / 1920.0;
            var star = new SolidColorBrush(Colors.White);
            star.Freeze();
            for (int i = 0; i < 260; i++)
            {
                double x = random.NextDouble() * w, y = random.NextDouble() * h * 0.62;
                double r = (0.5 + random.NextDouble() * 1.1) * scale;
                dc.PushOpacity(0.2 + random.NextDouble() * 0.65);
                dc.DrawEllipse(star, null, new Point(x, y), r, r);
                dc.Pop();
            }

            // Curtains of light: many soft glows along a gentle wave.
            const int steps = 70;
            for (int k = 0; k <= steps; k++)
            {
                double t = k / (double)steps;
                double x = (-0.1 + 1.2 * t) * w;
                double y = h * (0.34 - 0.13 * Math.Sin(t * Math.PI * 1.25) + 0.035 * Math.Sin(t * Math.PI * 5));
                Glow(dc, x, y, 0.07 * w, 0.24 * h, "#4FE3B5", 0.075);
                Glow(dc, x, y - 0.09 * h, 0.05 * w, 0.16 * h, "#6FC3FF", 0.05);
                if (t > 0.55) Glow(dc, x, y - 0.12 * h, 0.05 * w, 0.14 * h, "#B48EAD", 0.045);
            }

            Ridge(dc, w, h, new Random(11), 0.66, 0.80, "#142033");
            Ridge(dc, w, h, new Random(23), 0.78, 0.92, "#0B111C");
            Vignette(dc, w, h, 0.3);
        }

        private static void Pastel(DrawingContext dc, double w, double h)
        {
            dc.DrawRectangle(Vertical(("#1E1E2E", 0), ("#181825", 1)), null, new Rect(0, 0, w, h));
            Glow(dc, 0.25 * w, 0.30 * h, 0.45 * w, 0.50 * h, "#CBA6F7", 0.55);
            Glow(dc, 0.75 * w, 0.35 * h, 0.50 * w, 0.55 * h, "#89B4FA", 0.50);
            Glow(dc, 0.60 * w, 0.88 * h, 0.50 * w, 0.45 * h, "#FAB387", 0.45);
            Glow(dc, 0.12 * w, 0.82 * h, 0.40 * w, 0.40 * h, "#F5C2E7", 0.40);
            Glow(dc, 0.92 * w, 0.86 * h, 0.35 * w, 0.35 * h, "#94E2D5", 0.30);

            var ring = new Pen(new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)), Math.Max(1, 2 * w / 1920.0));
            ring.Freeze();
            dc.DrawEllipse(null, ring, new Point(0.5 * w, 0.5 * h), 0.20 * h, 0.20 * h);
            dc.DrawEllipse(null, ring, new Point(0.5 * w, 0.5 * h), 0.30 * h, 0.30 * h);
            Vignette(dc, w, h, 0.22);
        }

        // ---- helpers ------------------------------------------------------------------------

        private static Color Hex(string hex, double alpha = 1)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            c.A = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, alpha)));
            return c;
        }

        private static Brush Vertical(params (string hex, double offset)[] stops)
        {
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            foreach (var stop in stops) brush.GradientStops.Add(new GradientStop(Hex(stop.hex), stop.offset));
            brush.Freeze();
            return brush;
        }

        private static Brush Vertical(params (string hex, double offset, double alpha)[] stops)
        {
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            foreach (var stop in stops) brush.GradientStops.Add(new GradientStop(Hex(stop.hex, stop.alpha), stop.offset));
            brush.Freeze();
            return brush;
        }

        /// <summary>A soft light: strongest in the middle, fading to nothing at the edge.</summary>
        private static void Glow(DrawingContext dc, double x, double y, double rx, double ry, string hex, double alpha)
        {
            var brush = new RadialGradientBrush();
            brush.GradientStops.Add(new GradientStop(Hex(hex, alpha), 0));
            brush.GradientStops.Add(new GradientStop(Hex(hex, alpha * 0.55), 0.45));
            brush.GradientStops.Add(new GradientStop(Hex(hex, 0), 1));
            brush.Freeze();
            dc.DrawEllipse(brush, null, new Point(x, y), rx, ry);
        }

        private static void Ridge(DrawingContext dc, double w, double h, Random random, double top, double bottom, string hex)
        {
            const int count = 18;
            var points = new List<Point>();
            for (int i = 0; i <= count; i++)
                points.Add(new Point(w * (i / (double)count) - 0.03 * w + 0.06 * w * random.NextDouble(), h * (top + (bottom - top) * random.NextDouble())));
            var figure = new PathFigure { StartPoint = new Point(-0.05 * w, h * bottom), IsClosed = true };
            figure.Segments.Add(new LineSegment(points[0], true));
            for (int i = 1; i < points.Count; i++)
            {
                Point mid = new Point((points[i - 1].X + points[i].X) / 2, (points[i - 1].Y + points[i].Y) / 2);
                figure.Segments.Add(new QuadraticBezierSegment(points[i - 1], mid, true));
            }
            figure.Segments.Add(new LineSegment(new Point(1.05 * w, points[points.Count - 1].Y), true));
            figure.Segments.Add(new LineSegment(new Point(1.05 * w, 1.02 * h), true));
            figure.Segments.Add(new LineSegment(new Point(-0.05 * w, 1.02 * h), true));
            var brush = new SolidColorBrush(Hex(hex));
            brush.Freeze();
            dc.DrawGeometry(brush, null, new PathGeometry(new[] { figure }));
        }

        private static void Vignette(DrawingContext dc, double w, double h, double strength)
        {
            var brush = new RadialGradientBrush { Center = new Point(0.5, 0.45), GradientOrigin = new Point(0.5, 0.45), RadiusX = 0.85, RadiusY = 0.85 };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.55));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * strength), 0, 0, 0), 1));
            brush.Freeze();
            dc.DrawRectangle(brush, null, new Rect(0, 0, w, h));
        }
    }
}
