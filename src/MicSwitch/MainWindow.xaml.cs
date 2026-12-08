using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MicSwitch.Services;

namespace MicSwitch;

/// <summary>The one and only settings window.</summary>
public partial class MainWindow : Window
{
    public const string GitHubUrl = "https://github.com/Saif-Alkatheeri/MicSwitch";

    readonly App _app;
    Settings S => _app.Settings;
    readonly DispatcherTimer _levelTimer;
    bool _loading = true; // true while we fill the controls, so change events don't save anything
    readonly FrameworkElement[] _pages;

    /// <summary>An entry in the microphone list.</summary>
    sealed record DeviceItem(string Id, string Name)
    {
        public override string ToString() => Name; // shown in the closed dropdown
    }

    public MainWindow(App app)
    {
        _app = app;
        InitializeComponent();

        MicBodyPath.Data = Icons.MicBody;
        MicStandPath.Data = Icons.MicStand;
        SlashPath.Data = Icons.Slash;
        VersionRun.Text = "Version " + App.Version;
        AboutVersion.Text = $"MicSwitch {App.Version}  ·  Free and open source";
        ThemeBox.ItemsSource = Theme.Names;
        _pages = new FrameworkElement[] { PageMic, PageShortcut, PageOverlay, PageSounds, PageGeneral, PageAbout };

        LoadSettingsIntoControls();
        NavList.SelectedIndex = Math.Clamp(S.LastPage, 0, _pages.Length - 1);

        _levelTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => UpdateLevel(), Dispatcher);
        IsVisibleChanged += (_, _) => UpdateLevelTimer();
        StateChanged += (_, _) => UpdateLevelTimer();
        SourceInitialized += (_, _) => Theme.StyleTitleBar(this);

        _app.Hotkeys.Recorded += OnShortcutRecorded;
        _app.DeafenHotkeys.Recorded += OnDeafenRecorded;
    }

    // ================= Pages =================

    void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_pages == null || NavList.SelectedIndex < 0) return;
        for (int i = 0; i < _pages.Length; i++)
            _pages[i].Visibility = i == NavList.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
        PageScroller.ScrollToTop();
        if (!_loading && S.LastPage != NavList.SelectedIndex)
        {
            S.LastPage = NavList.SelectedIndex;
            _app.SaveSettingsSoon();
        }
    }

    public void ShowPage(int index) => NavList.SelectedIndex = index;

    void LoadSettingsIntoControls()
    {
        _loading = true;
        ShortcutText.Text = string.IsNullOrEmpty(S.Shortcut) ? "No shortcut" : S.Shortcut;
        DeafenText.Text = string.IsNullOrEmpty(S.DeafenShortcut) ? "No shortcut" : S.DeafenShortcut;
        ModeBox.SelectedIndex = (int)S.Mode;
        OverlayBox.SelectedIndex = (int)S.Overlay;
        PositionBox.SelectedIndex = (int)S.OverlayPosition;
        SecondsSlider.Value = S.OverlaySeconds;
        ScaleSlider.Value = S.OverlayScale;
        OpacitySlider.Value = S.OverlayOpacity;
        SoundsCheck.IsChecked = S.SoundsOn;
        SoundVolume.Value = S.SoundVolume * 100;
        StartupCheck.IsChecked = StartupService.IsEnabled;
        MinimizedCheck.IsChecked = S.StartMinimized;
        CloseToTrayCheck.IsChecked = S.CloseToTray;
        LockCheck.IsChecked = S.LockMute;
        TalkWarnCheck.IsChecked = S.TalkWarning;
        OnStartBox.SelectedIndex = (int)S.OnStart;
        TrayClickBox.SelectedIndex = (int)S.TrayLeftClick;
        ThemeBox.SelectedItem = Theme.Current;
        UpdateSliderTexts();
        UpdateSoundTexts();
        RefreshDevices();
        _loading = false;
    }

    // ================= State shown in the window =================

    public void RefreshDevices()
    {
        bool wasLoading = _loading;
        _loading = true;

        var items = new List<DeviceItem>();
        var def = _app.Audio.Devices.FirstOrDefault(d => d.IsDefault);
        items.Add(new DeviceItem(AudioService.DefaultId, def == null ? "Windows default mic" : $"Windows default ({def.Name})"));
        items.Add(new DeviceItem(AudioService.AllId, "All microphones"));
        items.AddRange(_app.Audio.Devices.Select(d => new DeviceItem(d.Id, d.Name)));

        if (items.All(i => i.Id != S.DeviceId))
            items.Add(new DeviceItem(S.DeviceId, "Chosen mic (unplugged)"));

        DeviceBox.ItemsSource = items;
        DeviceBox.SelectedItem = items.First(i => i.Id == S.DeviceId);

        MissingText.Text = _app.Audio.SelectedMissing
            ? "Your chosen mic is unplugged. Using the default mic until it is back."
            : _app.Audio.Devices.Count == 0 ? "No microphone found. Plug one in and it will show up here." : "";

        MissingText.Visibility = MissingText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateMicVolume();
        _loading = wasLoading;
    }

    public void UpdateState()
    {
        bool hasMic = _app.Audio.HasMic;
        bool muted = _app.Audio.IsMuted;
        var color = !hasMic ? Icons.NoMicColor : muted ? Icons.MutedColor : Icons.OnColor;

        BigButton.Tag = new SolidColorBrush(color);
        SlashPath.Data = muted || !hasMic ? Icons.Slash : Geometry.Empty;
        StateText.Text = !hasMic ? "No microphone" : _app.IsDeafened ? "Deafened" : muted ? "Microphone muted" : "Microphone on";
        DeviceText.Text = _app.Audio.TargetName;
        DeviceText.ToolTip = _app.Audio.TargetName;
        ShortcutHint.Text = string.IsNullOrEmpty(S.Shortcut) ? "No shortcut set" : $"Shortcut: {S.Shortcut}";

        ThumbMute.ImageSource = Icons.Render(muted, hasMic, 32);
        ThumbMute.Description = muted ? "Unmute microphone" : "Mute microphone";
        Icon = Icons.Render(muted, hasMic, 32);
        Title = muted ? "MicSwitch - Muted" : "MicSwitch";
        UpdateMicVolume();
    }

    void UpdateMicVolume()
    {
        bool wasLoading = _loading;
        _loading = true;
        MicVolume.IsEnabled = _app.Audio.HasMic;
        MicVolume.Value = Math.Round(_app.Audio.Volume * 100);
        MicVolumeText.Text = $"{MicVolume.Value:0}%";
        _loading = wasLoading;
    }

    void UpdateLevelTimer()
    {
        if (IsVisible && WindowState != WindowState.Minimized)
        {
            _app.Audio.StartMeter();
            _levelTimer.Start();
        }
        else
        {
            _levelTimer.Stop();
            _app.Audio.StopMeter();
            LevelFill.Width = 0;
        }
    }

    void UpdateLevel()
    {
        double level = Math.Sqrt(_app.Audio.Peak); // square root makes quiet sounds easier to see
        LevelFill.Width = LevelTrack.ActualWidth * Math.Clamp(level, 0, 1);
        LevelFill.Background = new SolidColorBrush(_app.Audio.IsMuted ? Icons.MutedColor : Icons.OnColor);
    }

    void UpdateSliderTexts()
    {
        SecondsText.Text = $"{SecondsSlider.Value:0.0}s";
        ScaleText.Text = $"{ScaleSlider.Value * 100:0}%";
        OpacityText.Text = $"{OpacitySlider.Value * 100:0}%";
        SoundVolumeText.Text = $"{SoundVolume.Value:0}%";
        SecondsSlider.IsEnabled = OverlayBox.SelectedIndex is 1 or 3;
    }

    void UpdateSoundTexts()
    {
        MuteSoundText.Text = string.IsNullOrEmpty(S.MuteSound) ? "Built-in" : Path.GetFileName(S.MuteSound);
        MuteSoundText.ToolTip = string.IsNullOrEmpty(S.MuteSound) ? null : S.MuteSound;
        UnmuteSoundText.Text = string.IsNullOrEmpty(S.UnmuteSound) ? "Built-in" : Path.GetFileName(S.UnmuteSound);
        UnmuteSoundText.ToolTip = string.IsNullOrEmpty(S.UnmuteSound) ? null : S.UnmuteSound;
    }

    // ================= Mute =================

    void BigButton_Click(object sender, RoutedEventArgs e) => _app.ToggleMute();
    void ThumbMute_Click(object? sender, EventArgs e) => _app.ToggleMute();

    // ================= Microphone =================

    void DeviceBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || DeviceBox.SelectedItem is not DeviceItem item) return;
        S.DeviceId = item.Id;
        _app.SaveSettings();
        _app.Audio.Select(item.Id); // this refreshes the list and state through events
    }

    void MicVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (MicVolumeText != null) MicVolumeText.Text = $"{MicVolume.Value:0}%";
        if (_loading) return;
        _app.Audio.Volume = (float)(MicVolume.Value / 100);
    }

    // ================= Shortcut =================

    void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Hotkeys.IsRecording)
        {
            _app.Hotkeys.CancelRecording();
            return;
        }
        _app.DeafenHotkeys.CancelRecording();
        ShortcutText.Text = "Press a key or mouse button...";
        ShortcutBox.BorderBrush = (Brush)FindResource("AccentBrush");
        RecordButton.Content = "Cancel";
        _app.Hotkeys.StartRecording();
    }

    void OnShortcutRecorded(Hotkey? hotkey)
    {
        if (hotkey != null)
        {
            S.Shortcut = hotkey.ToString();
            _app.ApplyShortcut();
            _app.SaveSettings();
        }
        ShortcutText.Text = string.IsNullOrEmpty(S.Shortcut) ? "No shortcut" : S.Shortcut;
        ShortcutBox.BorderBrush = (Brush)FindResource("BorderBrush");
        RecordButton.Content = "Record";
        UpdateState();
    }

    void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        _app.Hotkeys.CancelRecording();
        S.Shortcut = "";
        _app.ApplyShortcut();
        _app.SaveSettings();
        ShortcutText.Text = "No shortcut";
        UpdateState();
    }

    void DeafenRecordButton_Click(object sender, RoutedEventArgs e)
    {
        if (_app.DeafenHotkeys.IsRecording)
        {
            _app.DeafenHotkeys.CancelRecording();
            return;
        }
        _app.Hotkeys.CancelRecording();
        DeafenText.Text = "Press a key or mouse button...";
        DeafenBox.BorderBrush = (Brush)FindResource("AccentBrush");
        DeafenRecordButton.Content = "Cancel";
        _app.DeafenHotkeys.StartRecording();
    }

    void OnDeafenRecorded(Hotkey? hotkey)
    {
        if (hotkey != null)
        {
            S.DeafenShortcut = hotkey.ToString();
            _app.ApplyShortcut();
            _app.SaveSettings();
        }
        DeafenText.Text = string.IsNullOrEmpty(S.DeafenShortcut) ? "No shortcut" : S.DeafenShortcut;
        DeafenBox.BorderBrush = (Brush)FindResource("BorderBrush");
        DeafenRecordButton.Content = "Record";
    }

    void DeafenClearButton_Click(object sender, RoutedEventArgs e)
    {
        _app.DeafenHotkeys.CancelRecording();
        S.DeafenShortcut = "";
        _app.ApplyShortcut();
        _app.SaveSettings();
        DeafenText.Text = "No shortcut";
    }

    void ModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        S.Mode = (ShortcutMode)ModeBox.SelectedIndex;
        _app.SaveSettings();
        _app.OnModeChanged();
    }

    // ================= Overlay =================

    void OverlayBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        S.Overlay = (OverlayMode)OverlayBox.SelectedIndex;
        UpdateSliderTexts();
        _app.SaveSettings();
        _app.ApplyOverlaySettings();
    }

    void PositionBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        S.OverlayPosition = (OverlayCorner)PositionBox.SelectedIndex;
        _app.SaveSettings();
        _app.ApplyOverlaySettings();
        _app.Overlay.Preview(_app.Audio.IsMuted, _app.Audio.TargetName);
    }

    void OverlaySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || SecondsText == null) return;
        S.OverlaySeconds = SecondsSlider.Value;
        S.OverlayScale = ScaleSlider.Value;
        S.OverlayOpacity = OpacitySlider.Value;
        UpdateSliderTexts();
        _app.SaveSettingsSoon();
        _app.ApplyOverlaySettings();
    }

    void PreviewButton_Click(object sender, RoutedEventArgs e) =>
        _app.Overlay.Preview(_app.Audio.IsMuted, _app.Audio.TargetName);

    void MoveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Overlay.IsMoving)
        {
            _app.Overlay.EndMove();
            MoveButton.Content = "Drag to move";
            _loading = true;
            PositionBox.SelectedIndex = (int)S.OverlayPosition;
            _loading = false;
            _app.ApplyOverlaySettings();
        }
        else
        {
            _app.Overlay.BeginMove(_app.Audio.IsMuted, _app.Audio.TargetName);
            MoveButton.Content = "Done";
        }
    }

    // ================= Sounds =================

    void SoundsCheck_Click(object sender, RoutedEventArgs e)
    {
        S.SoundsOn = SoundsCheck.IsChecked == true;
        _app.SaveSettings();
    }

    void SoundVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SoundVolumeText != null) SoundVolumeText.Text = $"{SoundVolume.Value:0}%";
        if (_loading) return;
        S.SoundVolume = SoundVolume.Value / 100;
        _app.SaveSettingsSoon();
    }

    void ChooseSound_Click(object sender, RoutedEventArgs e)
    {
        bool forMute = (string)((Button)sender).Tag == "mute";
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = forMute ? "Choose the mute sound" : "Choose the unmute sound",
            Filter = "Sound files (*.wav;*.mp3)|*.wav;*.mp3|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) != true) return;

        var problem = SoundService.CheckFile(dialog.FileName);
        if (problem != null && problem.StartsWith("This file"))
        {
            MessageBox.Show(this, problem, "MicSwitch", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (problem != null)
            MessageBox.Show(this, problem, "MicSwitch", MessageBoxButton.OK, MessageBoxImage.Information);

        if (forMute) S.MuteSound = dialog.FileName; else S.UnmuteSound = dialog.FileName;
        _app.SaveSettings();
        UpdateSoundTexts();
        _app.Sounds.Play(dialog.FileName, forMute, (float)S.SoundVolume);
    }

    void ResetSound_Click(object sender, RoutedEventArgs e)
    {
        if ((string)((Button)sender).Tag == "mute") S.MuteSound = ""; else S.UnmuteSound = "";
        _app.SaveSettings();
        UpdateSoundTexts();
    }

    void TestSound_Click(object sender, RoutedEventArgs e)
    {
        bool forMute = (string)((Button)sender).Tag == "mute";
        _app.Sounds.Play(forMute ? S.MuteSound : S.UnmuteSound, forMute, (float)S.SoundVolume);
    }

    // ================= General =================

    void StartupCheck_Click(object sender, RoutedEventArgs e)
    {
        bool want = StartupCheck.IsChecked == true;
        if (!StartupService.Set(want))
        {
            MessageBox.Show(this, "Windows did not allow changing the startup setting. See the log for details.",
                "MicSwitch", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        StartupCheck.IsChecked = StartupService.IsEnabled;
    }

    public void SyncStartupCheck() => StartupCheck.IsChecked = StartupService.IsEnabled;

    void GeneralCheck_Click(object sender, RoutedEventArgs e)
    {
        S.StartMinimized = MinimizedCheck.IsChecked == true;
        S.CloseToTray = CloseToTrayCheck.IsChecked == true;
        S.LockMute = LockCheck.IsChecked == true;
        S.TalkWarning = TalkWarnCheck.IsChecked == true;
        _app.Audio.LockMute = S.LockMute;
        _app.SaveSettings();
    }

    void GeneralBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        S.OnStart = (StartupMute)Math.Max(0, OnStartBox.SelectedIndex);
        S.TrayLeftClick = (TrayClick)Math.Max(0, TrayClickBox.SelectedIndex);
        _app.SaveSettings();
    }

    void ThemeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeBox.SelectedItem is not string name) return;
        S.Theme = name;
        Theme.Apply(name);
        _app.SaveSettings();
    }

    void OpenLogFolder_Click(object sender, RoutedEventArgs e) => OpenLogFolder();

    void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this, "Reset all MicSwitch settings to the defaults?\n\nYour mic itself is not changed.",
            "MicSwitch", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;
        _app.ResetSettings();
        LoadSettingsIntoControls();
        UpdateState();
    }

    /// <summary>Shows the settings again (used after a change from the tray menu).</summary>
    public void ReloadSettings() => LoadSettingsIntoControls();

    public void OpenLogFolder()
    {
        try
        {
            Log.Info($"Log folder opened. MicSwitch {App.Version}, Windows {Environment.OSVersion.Version}");
            Process.Start("explorer.exe", $"\"{AppPaths.DataFolder}\"");
        }
        catch (Exception ex)
        {
            Log.Error("Could not open log folder", ex);
        }
    }

    void GitHubLink_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(GitHubUrl) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Error("Could not open link", ex); }
    }

    // ================= Window =================

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_app.IsExiting && S.CloseToTray)
        {
            e.Cancel = true;
            Hide();
            if (!S.TrayTipShown)
            {
                S.TrayTipShown = true;
                _app.SaveSettings();
                _app.Tray.ShowTip("MicSwitch is still running", "Your shortcut still works. Right-click the tray icon to exit.");
            }
            return;
        }
        if (!_app.IsExiting)
        {
            e.Cancel = true;
            _app.ExitApp();
            return;
        }
        _app.Hotkeys.Recorded -= OnShortcutRecorded;
        _app.DeafenHotkeys.Recorded -= OnDeafenRecorded;
        _levelTimer.Stop();
        base.OnClosing(e);
    }
}
