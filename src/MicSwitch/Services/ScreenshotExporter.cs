using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MicSwitch.Services;

/// <summary>
/// For developers: makes clean, sharp README screenshots (no desktop behind them).
/// Run:  MicSwitch.exe --export-screenshots C:\some\folder
/// It draws the window and overlay straight to PNG files, then closes. Nothing else happens.
/// </summary>
public static class ScreenshotExporter
{
    const double Scale = 2; // 2x = sharp on high-DPI screens and GitHub

    public static async Task Run(App app, MainWindow window, OverlayWindow overlay, string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            // Draw the window off-screen so nothing flashes on your desktop.
            window.Left = -30000;
            window.Width = 920;
            window.Height = 640;
            window.Show();

            string[] pages = { "microphone", "shortcuts", "overlay", "sounds", "general", "about" };
            for (int i = 0; i < pages.Length; i++)
            {
                window.ShowPage(i);
                await Task.Delay(500);
                var content = (FrameworkElement)window.Content;
                content.UpdateLayout();
                SaveFramed(content, Path.Combine(folder, $"page-{pages[i]}.png"));
            }
            window.ShowPage(0);

            // Overlay: both states.
            foreach (var muted in new[] { true, false })
            {
                overlay.ShowState(muted, true, app.Audio.TargetName, brief: false);
                await Task.Delay(400);
                var root = (FrameworkElement)overlay.Content;
                root.UpdateLayout();
                SaveOnBackdrop(root, Path.Combine(folder, muted ? "overlay-muted.png" : "overlay-on.png"));
            }
            overlay.HideOverlay();
            Log.Info($"Screenshots saved to {folder}");
        }
        catch (Exception ex)
        {
            Log.Error("Screenshot export failed", ex);
        }
        app.ExitApp();
    }

    /// <summary>Draws the content inside a tidy window frame, on a soft background.</summary>
    static void SaveFramed(FrameworkElement content, string path)
    {
        const double pad = 48, bar = 40, radius = 14;
        double cw = content.ActualWidth, ch = content.ActualHeight;
        double w = cw + pad * 2, h = ch + bar + pad * 2;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Backdrop(), null, new Rect(0, 0, w, h));
            var frame = new Rect(pad, pad, cw, ch + bar);
            // soft shadow
            for (int i = 1; i <= 12; i++)
                dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(14 - i), 0, 0, 0)), 2),
                    Inflate(frame, i * 1.5), radius + i, radius + i);
            dc.PushClip(new RectangleGeometry(frame, radius, radius));
            dc.DrawRectangle((Brush)Application.Current.Resources["BgBrush"], null, frame);
            // window buttons on the right of the title bar (minimise, maximise, close)
            var pen = new Pen((Brush)Application.Current.Resources["SubTextBrush"], 1);
            double y = pad + bar / 2, x = pad + cw - 26;
            dc.DrawLine(pen, new Point(x - 5, y - 5), new Point(x + 5, y + 5));
            dc.DrawLine(pen, new Point(x - 5, y + 5), new Point(x + 5, y - 5));
            dc.DrawRectangle(null, pen, new Rect(x - 52, y - 5, 10, 10));
            dc.DrawLine(pen, new Point(x - 98, y), new Point(x - 88, y));
            dc.DrawRectangle(Exact(content, cw, ch), null, new Rect(pad, pad + bar, cw, ch));
            dc.Pop();
            dc.DrawRoundedRectangle(null, new Pen((Brush)Application.Current.Resources["BorderBrush"], 1), frame, radius, radius);
        }
        Save(visual, w, h, path);
    }

    static void SaveOnBackdrop(FrameworkElement element, string path)
    {
        const double pad = 36;
        double w = element.ActualWidth + pad * 2, h = element.ActualHeight + pad * 2;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRoundedRectangle(Backdrop(), null, new Rect(0, 0, w, h), 18, 18);
            dc.DrawRectangle(Exact(element, element.ActualWidth, element.ActualHeight), null,
                new Rect(pad, pad, element.ActualWidth, element.ActualHeight));
        }
        Save(visual, w, h, path);
    }

    /// <summary>Paints an element pixel-exact (its own 0,0 to width,height), not centred on its visual bounds.</summary>
    static Brush Exact(Visual element, double w, double h) => new VisualBrush(element)
    {
        Viewbox = new Rect(0, 0, w, h),
        ViewboxUnits = BrushMappingMode.Absolute,
        Stretch = Stretch.Fill,
    };

    static Brush Backdrop() => new LinearGradientBrush(
        Color.FromRgb(0x1B, 0x2A, 0x4E), Color.FromRgb(0x3B, 0x4F, 0x8F), 35);

    static Rect Inflate(Rect r, double by) { r.Inflate(by, by); return r; }

    static void Save(Visual visual, double w, double h, string path)
    {
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(w * Scale), (int)Math.Ceiling(h * Scale),
            96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
