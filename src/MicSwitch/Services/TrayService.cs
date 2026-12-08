using System.Drawing;
using System.Windows.Forms;

namespace MicSwitch.Services;

/// <summary>The icon next to the clock, with a right-click menu.</summary>
public sealed class TrayService : IDisposable
{
    public event Action? OpenRequested;
    public event Action? ToggleRequested;
    public event Action? ExitRequested;
    public event Action<bool>? StartupToggled;
    public Func<TrayClick>? LeftClickMode;

    readonly NotifyIcon _icon;
    readonly ToolStripMenuItem _toggleItem;
    readonly ToolStripMenuItem _startupItem;
    readonly Dictionary<string, Icon> _icons = new();

    public TrayService()
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
            ForeColor = Color.FromArgb(230, 237, 247),
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 9.5f),
        };
        _toggleItem = new ToolStripMenuItem("Mute microphone", null, (_, _) => ToggleRequested?.Invoke());
        _toggleItem.Font = new Font(menu.Font, FontStyle.Bold);
        _startupItem = new ToolStripMenuItem("Start with Windows", null, (_, _) =>
        {
            _startupItem!.Checked = !_startupItem.Checked;
            StartupToggled?.Invoke(_startupItem.Checked);
        });
        menu.Items.Add(_toggleItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Open MicSwitch", null, (_, _) => OpenRequested?.Invoke()));
        menu.Items.Add(_startupItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitRequested?.Invoke()));
        menu.Opening += (_, _) => _startupItem.Checked = StartupService.IsEnabled;

        _icon = new NotifyIcon { ContextMenuStrip = menu, Text = "MicSwitch", Visible = true };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (LeftClickMode?.Invoke() == TrayClick.ToggleMute) ToggleRequested?.Invoke();
            else OpenRequested?.Invoke();
        };
    }

    public void Update(bool muted, bool hasMic, string deviceName)
    {
        try
        {
            var key = $"{muted}{hasMic}";
            if (!_icons.TryGetValue(key, out var icon))
            {
                icon = Icons.ToTrayIcon(Icons.Render(muted, hasMic, 32));
                _icons[key] = icon;
            }
            _icon.Icon = icon;
            var state = !hasMic ? "No microphone" : muted ? "Muted" : "On";
            var text = $"MicSwitch - {state}\n{deviceName}";
            _icon.Text = text.Length > 127 ? text[..127] : text;
            _toggleItem.Text = muted ? "Unmute microphone" : "Mute microphone";
        }
        catch (Exception ex)
        {
            Log.Error("Tray update failed", ex);
        }
    }

    public void ShowTip(string title, string text) =>
        _icon.ShowBalloonTip(4000, title, text, ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false; // removes the icon at once, so no "ghost" icon stays in the tray
        _icon.Dispose();
        foreach (var icon in _icons.Values) icon.Dispose();
    }

    /// <summary>Navy colours for the right-click menu.</summary>
    sealed class DarkMenuColors : ProfessionalColorTable
    {
        static readonly Color Back = Color.FromArgb(17, 29, 53);
        static readonly Color Hover = Color.FromArgb(30, 45, 77);
        public override Color ToolStripDropDownBackground => Back;
        public override Color ImageMarginGradientBegin => Back;
        public override Color ImageMarginGradientMiddle => Back;
        public override Color ImageMarginGradientEnd => Back;
        public override Color MenuBorder => Hover;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color SeparatorDark => Hover;
        public override Color SeparatorLight => Back;
        public override Color CheckBackground => Hover;
        public override Color CheckSelectedBackground => Hover;
        public override Color CheckPressedBackground => Hover;
    }
}
