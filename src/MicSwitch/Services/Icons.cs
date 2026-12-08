using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MicSwitch.Services;

/// <summary>Draws the microphone icons in code (green = on, red = muted).</summary>
public static class Icons
{
    public static readonly Color OnColor = Color.FromRgb(0x22, 0xC5, 0x5E);
    public static readonly Color MutedColor = Color.FromRgb(0xEF, 0x44, 0x44);
    public static readonly Color NoMicColor = Color.FromRgb(0x6B, 0x72, 0x80);

    // Microphone shape on a 24 x 24 grid.
    public static readonly Geometry MicBody = Geometry.Parse("M12,3 a3,3 0 0 1 3,3 v5 a3,3 0 0 1 -6,0 v-5 a3,3 0 0 1 3,-3 z");
    public static readonly Geometry MicStand = Geometry.Parse("M6,11 a6,6 0 0 0 12,0 M12,17 v4 M9,21 h6");
    public static readonly Geometry Slash = Geometry.Parse("M4,4 L20,20");

    static readonly Dictionary<string, BitmapSource> Cache = new();

    public static BitmapSource Render(bool muted, bool hasMic, int size)
    {
        var cacheKey = $"{muted}{hasMic}{size}";
        if (Cache.TryGetValue(cacheKey, out var cached)) return cached;

        var color = !hasMic ? NoMicColor : muted ? MutedColor : OnColor;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            double s = size;
            dc.DrawEllipse(new SolidColorBrush(color), null, new Point(s / 2, s / 2), s / 2, s / 2);
            dc.PushTransform(new TranslateTransform(s * 0.16, s * 0.16));
            dc.PushTransform(new ScaleTransform(s * 0.68 / 24, s * 0.68 / 24));
            var pen = new Pen(Brushes.White, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(Brushes.White, null, MicBody);
            dc.DrawGeometry(null, pen, MicStand);
            if (muted || !hasMic)
            {
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(color), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Slash);
                dc.DrawGeometry(null, pen, Slash);
            }
            dc.Pop();
            dc.Pop();
        }

        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        Cache[cacheKey] = bmp;
        return bmp;
    }

    /// <summary>Makes a Windows Forms icon for the tray.</summary>
    public static System.Drawing.Icon ToTrayIcon(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        ms.Position = 0;
        using var bitmap = new System.Drawing.Bitmap(ms);
        IntPtr handle = bitmap.GetHicon();
        try
        {
            using var temp = System.Drawing.Icon.FromHandle(handle);
            return (System.Drawing.Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(handle); // free the Windows handle, so we don't leak
        }
    }

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);
}
