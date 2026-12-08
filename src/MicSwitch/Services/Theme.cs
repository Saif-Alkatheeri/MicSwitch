using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace MicSwitch.Services;

/// <summary>
/// Themes only change colours. The layout is always the same.
/// Every colour in the XAML uses {DynamicResource ...Brush}, so changing them here updates the window at once.
/// </summary>
public static class Theme
{
    public static readonly string[] Names = { "Navy", "Midnight", "Light" };

    static readonly Dictionary<string, Dictionary<string, string>> Colors = new()
    {
        ["Navy"] = new()
        {
            ["Bg"] = "#0B1426", ["Card"] = "#111D35", ["Border"] = "#1E2D4D", ["Input"] = "#0D182D",
            ["Hover"] = "#1A2A4A", ["Text"] = "#E6EDF7", ["SubText"] = "#8A9BB8", ["Accent"] = "#4F8CFF",
            ["AccentText"] = "#FFFFFF",
        },
        ["Midnight"] = new()
        {
            ["Bg"] = "#09090D", ["Card"] = "#14141B", ["Border"] = "#25252F", ["Input"] = "#0F0F15",
            ["Hover"] = "#1E1E28", ["Text"] = "#ECECF1", ["SubText"] = "#8B8B99", ["Accent"] = "#7C6CFF",
            ["AccentText"] = "#FFFFFF",
        },
        ["Light"] = new()
        {
            ["Bg"] = "#EEF2F8", ["Card"] = "#FFFFFF", ["Border"] = "#D8DFEA", ["Input"] = "#F6F8FC",
            ["Hover"] = "#E6ECF5", ["Text"] = "#0F172A", ["SubText"] = "#5B6577", ["Accent"] = "#2563EB",
            ["AccentText"] = "#FFFFFF",
        },
    };

    public static string Current { get; private set; } = "Navy";

    public static void Apply(string name)
    {
        if (!Colors.ContainsKey(name)) name = "Navy";
        Current = name;
        var res = Application.Current.Resources;
        foreach (var (key, hex) in Colors[name])
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            res[key + "Brush"] = brush;
        }
        foreach (Window w in Application.Current.Windows)
            StyleTitleBar(w);
    }

    public static Color Get(string key) => (Color)ColorConverter.ConvertFromString(Colors[Current][key]);

    /// <summary>Makes the Windows title bar match the theme (Windows 11; Windows 10 gets dark mode only).</summary>
    public static void StyleTitleBar(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            int dark = Current == "Light" ? 0 : 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, 4); // DWMWA_USE_IMMERSIVE_DARK_MODE
            var bg = Get("Bg");
            int caption = bg.R | (bg.G << 8) | (bg.B << 16);
            DwmSetWindowAttribute(hwnd, 35, ref caption, 4); // DWMWA_CAPTION_COLOR
            var fg = Get("Text");
            int text = fg.R | (fg.G << 8) | (fg.B << 16);
            DwmSetWindowAttribute(hwnd, 36, ref text, 4); // DWMWA_TEXT_COLOR
        }
        catch
        {
            // Older Windows: just keep the normal title bar.
        }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
