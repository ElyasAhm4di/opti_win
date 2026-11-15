using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OptiWin
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length >= 2 && args[0] == "--screenshots")
                {
                    Directory.CreateDirectory(args[1]);
                    var panel = new Border
                    {
                        Width = 640,
                        Height = 360,
                        Background = new SolidColorBrush(Color.FromRgb(243, 243, 243)),
                        Child = new TextBlock
                        {
                            Text = "OptiWin build pipeline works",
                            FontFamily = new FontFamily("Segoe UI"),
                            FontSize = 28,
                            FontWeight = FontWeights.SemiBold,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                        },
                    };
                    panel.Measure(new Size(640, 360));
                    panel.Arrange(new Rect(0, 0, 640, 360));
                    panel.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(640, 360, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(panel);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var file = File.Create(Path.Combine(args[1], "spike.png"))) encoder.Save(file);
                    File.WriteAllText(Path.Combine(args[1], "info.txt"),
                        Environment.OSVersion + Environment.NewLine + "interactive=" + Environment.UserInteractive);
                    return 0;
                }
                var app = new Application();
                return app.Run(new Window { Title = "OptiWin", Width = 640, Height = 360 });
            }
            catch (Exception error)
            {
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "optiwin-crash.txt"), error.ToString()); } catch { }
                return 1;
            }
        }
    }
}
