using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MicSwitch.Services;

namespace MicSwitch;

/// <summary>
/// The small "Microphone muted / on" box on top of the screen.
/// Mouse clicks go straight through it (it never steals focus from your game),
/// except while you are dragging it to a new place.
/// </summary>
public partial class OverlayWindow : Window
{
    readonly Settings _settings;
    readonly DispatcherTimer _hideTimer;
    bool _stay;     // true = keep showing (permanent mode)
    bool _visible;  // our own idea of "shown", independent of fade animations

    public bool IsMoving { get; private set; }

    public OverlayWindow(Settings settings)
    {
        _settings = settings;
        InitializeComponent();
        MicBodyPath.Data = Icons.MicBody;
        MicStandPath.Data = Icons.MicStand;

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); FadeOut(); };

        SourceInitialized += (_, _) => SetClickThrough(true);
        SizeChanged += (_, _) => { if (!IsMoving) PlaceOnScreen(); };
        MouseLeftButtonDown += (_, e) =>
        {
            if (IsMoving && e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        ApplySettings();
    }

    public void ApplySettings()
    {
        Scale.ScaleX = Scale.ScaleY = _settings.OverlayScale;
        Root.Opacity = _settings.OverlayOpacity;
        _hideTimer.Interval = TimeSpan.FromSeconds(_settings.OverlaySeconds);
        if (!IsMoving) PlaceOnScreen();
    }

    /// <summary>Show the mic state. brief = hide again after a few seconds.</summary>
    public void ShowState(bool muted, bool hasMic, string deviceName, bool brief)
    {
        SetContent(
            !hasMic ? "No microphone" : muted ? "Microphone muted" : "Microphone on",
            deviceName,
            !hasMic ? Icons.NoMicColor : muted ? Icons.MutedColor : Icons.OnColor,
            muted || !hasMic);
        Appear(stay: !brief);
    }

    /// <summary>"You are talking while muted" warning.</summary>
    public void ShowTalkWarning()
    {
        SetContent("You're muted", "You seem to be talking", Icons.MutedColor, true);
        bool wasStaying = _stay;
        Appear(stay: false);
        _stay = wasStaying;
    }

    public void Preview(bool muted, string deviceName)
    {
        SetContent(muted ? "Microphone muted" : "Microphone on", deviceName, muted ? Icons.MutedColor : Icons.OnColor, muted);
        bool wasStaying = _stay;
        Appear(stay: false);
        _stay = wasStaying;
        if (_stay) _hideTimer.Stop();
    }

    public void HideOverlay()
    {
        _stay = false;
        _hideTimer.Stop();
        FadeOut();
    }

    // ---------- Moving ----------

    public void BeginMove(bool muted, string deviceName)
    {
        IsMoving = true;
        _hideTimer.Stop();
        SetContent("Drag me", "Then press Done in MicSwitch", muted ? Icons.MutedColor : Icons.OnColor, muted);
        SetClickThrough(false);
        Cursor = Cursors.SizeAll;
        Appear(stay: true);
    }

    public void EndMove()
    {
        IsMoving = false;
        Cursor = null;
        SetClickThrough(true);
        _settings.OverlayPosition = OverlayCorner.Custom;
        _settings.OverlayX = Left;
        _settings.OverlayY = Top;
        HideOverlay();
    }

    // ---------- Helpers ----------

    void SetContent(string title, string sub, Color color, bool slash)
    {
        TitleText.Text = title;
        SubText.Text = sub;
        Dot.Fill = new SolidColorBrush(color);
        SlashPath.Data = slash ? Icons.Slash : Geometry.Empty;
    }

    void Appear(bool stay)
    {
        _stay = stay;
        _hideTimer.Stop();
        if (!_visible)
        {
            _visible = true;
            Show();
            PlaceOnScreen();
        }
        Topmost = false; // re-assert "always on top" (some games and the taskbar fight for it)
        Topmost = true;
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
        if (!stay) _hideTimer.Start();
    }

    void FadeOut()
    {
        if (!_visible || _stay || IsMoving) return;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
        fade.Completed += (_, _) =>
        {
            if (_stay || IsMoving || _hideTimer.IsEnabled) return; // shown again meanwhile
            _visible = false;
            Hide();
        };
        BeginAnimation(OpacityProperty, fade);
    }

    void PlaceOnScreen()
    {
        var area = SystemParameters.WorkArea;
        double w = ActualWidth > 0 ? ActualWidth : 260;
        double h = ActualHeight > 0 ? ActualHeight : 70;
        const double gap = 16;

        (double x, double y) = _settings.OverlayPosition switch
        {
            OverlayCorner.TopLeft => (area.Left + gap, area.Top + gap),
            OverlayCorner.TopRight => (area.Right - w - gap, area.Top + gap),
            OverlayCorner.BottomLeft => (area.Left + gap, area.Bottom - h - gap),
            OverlayCorner.BottomRight => (area.Right - w - gap, area.Bottom - h - gap),
            OverlayCorner.Custom => (_settings.OverlayX, _settings.OverlayY),
            _ => (area.Left + (area.Width - w) / 2, area.Top + gap * 2),
        };

        // Keep it on a visible screen (for example after a monitor was unplugged).
        double minX = SystemParameters.VirtualScreenLeft, minY = SystemParameters.VirtualScreenTop;
        double maxX = minX + SystemParameters.VirtualScreenWidth - w;
        double maxY = minY + SystemParameters.VirtualScreenHeight - h;
        Left = Math.Clamp(x, minX, Math.Max(minX, maxX));
        Top = Math.Clamp(y, minY, Math.Max(minY, maxY));
    }

    void SetClickThrough(bool clickThrough)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int style = GetWindowLong(hwnd, GWL_EXSTYLE);
        style |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED;
        style = clickThrough ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT;
        SetWindowLong(hwnd, GWL_EXSTYLE, style);
    }

    const int GWL_EXSTYLE = -20;
    const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}
