using System.Threading;
using System.Windows;
using System.Windows.Threading;
using MicSwitch.Services;

namespace MicSwitch;

/// <summary>
/// Starts everything and connects the parts:
/// shortcut -> mute -> sound + overlay + tray + window.
/// </summary>
public partial class App : Application
{
    public static string Version { get; } =
        typeof(App).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    const string InstanceName = "MicSwitch-SingleInstance-7F3A2C1E";

    public Settings Settings { get; private set; } = new();
    public AudioService Audio { get; private set; } = null!;
    public HotkeyService Hotkeys { get; private set; } = null!;
    public SoundService Sounds { get; private set; } = null!;
    public TrayService Tray { get; private set; } = null!;
    public OverlayWindow Overlay { get; private set; } = null!;
    public MainWindow? Window { get; private set; }
    public bool IsExiting { get; private set; }

    Mutex? _singleInstance;
    EventWaitHandle? _showSignal;
    DispatcherTimer? _saveSoonTimer;
    DispatcherTimer? _talkTimer;
    int _loudTicks;
    DateTime _lastTalkWarning;

    protected override void OnStartup(StartupEventArgs e)
    {
        // 1. Only one MicSwitch at a time. A second start just shows the first one's window.
        _singleInstance = new Mutex(true, InstanceName, out bool isFirst);
        if (!isFirst)
        {
            try { EventWaitHandle.OpenExisting(InstanceName + "-Show").Set(); } catch { }
            Shutdown();
            return;
        }
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + "-Show");
        var waiter = new Thread(() =>
        {
            while (_showSignal.WaitOne())
                Dispatcher.BeginInvoke(ShowMainWindow);
        }) { IsBackground = true, Name = "ShowSignal" };
        waiter.Start();

        // 2. Catch every error, write it to the log, and keep running when possible.
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unexpected error", args.Exception);
            args.Handled = true;
            ShowErrorOnce(args.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error("Fatal error", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Background task error", args.Exception);
            args.SetObserved();
        };

        base.OnStartup(e);
        Log.Info($"--- MicSwitch {Version} starting on Windows {Environment.OSVersion.Version}{(AppPaths.IsPortable ? " (portable)" : "")} ---");

        // 3. Settings and theme.
        bool firstRun = !System.IO.File.Exists(AppPaths.SettingsFile);
        Settings = SettingsStore.Load();
        SaveSettings();
        Theme.Apply(Settings.Theme);
        StartupService.FixPathIfMoved();

        // 4. Services.
        Audio = new AudioService(Dispatcher) { LockMute = Settings.LockMute };
        Audio.Select(Settings.DeviceId);
        Sounds = new SoundService();
        Overlay = new OverlayWindow(Settings);

        Hotkeys = new HotkeyService(Dispatcher);
        Hotkeys.Pressed += OnShortcutPressed;
        Hotkeys.Released += OnShortcutReleased;
        Hotkeys.Start();
        ApplyShortcut();

        Tray = new TrayService { LeftClickMode = () => Settings.TrayLeftClick };
        Tray.OpenRequested += ShowMainWindow;
        Tray.ToggleRequested += ToggleMute;
        Tray.ExitRequested += ExitApp;
        Tray.StartupToggled += on => { StartupService.Set(on); Window?.SyncStartupCheck(); };

        Window = new MainWindow(this);

        Audio.DevicesChanged += () => Window?.RefreshDevices();
        Audio.MuteChanged += OnMuteChanged;
        Audio.LockKickedIn += () => Overlay.ShowState(true, true, "Another app tried to unmute", brief: true);

        // "Talking while muted" check, 10 times a second (only reads the level meter).
        _talkTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => CheckTalking(), Dispatcher);

        // 5. Starting mute state.
        bool? startMuted = Settings.Mode == ShortcutMode.PushToTalk ? true : Settings.OnStart switch
        {
            StartupMute.Remember => Settings.LastMuted,
            StartupMute.Muted => true,
            StartupMute.Unmuted => false,
            _ => null,
        };
        if (startMuted.HasValue && Audio.HasMic)
            Audio.SetMuted(startMuted.Value);

        OnMuteChanged();

        // 6. Show the window, unless we start hidden. The very first start always shows it.
        bool startHidden = !firstRun && (e.Args.Contains("--tray") || Settings.StartMinimized);
        if (!startHidden || e.Args.Contains("--show"))
            ShowMainWindow();
        else
            Log.Info("Started hidden in the tray");
    }

    // ================= Mute actions =================

    public void ToggleMute() => SetMuted(!Audio.IsMuted, userAction: true);

    public void SetMuted(bool muted, bool userAction)
    {
        if (!Audio.HasMic)
        {
            Overlay.ShowState(false, false, "Plug in a microphone", brief: true);
            return;
        }
        Audio.SetMuted(muted);
        Settings.LastMuted = muted;
        if (userAction)
        {
            Sounds.Play(muted, Settings);
            ShowOverlay(userAction: true);
        }
        SaveSettingsSoon();
    }

    void OnShortcutPressed()
    {
        switch (Settings.Mode)
        {
            case ShortcutMode.Toggle: ToggleMute(); break;
            case ShortcutMode.PushToTalk: SetMuted(false, userAction: true); break;
            case ShortcutMode.PushToMute: SetMuted(true, userAction: true); break;
        }
    }

    void OnShortcutReleased()
    {
        switch (Settings.Mode)
        {
            case ShortcutMode.PushToTalk: SetMuted(true, userAction: true); break;
            case ShortcutMode.PushToMute: SetMuted(false, userAction: true); break;
        }
    }

    public void OnModeChanged()
    {
        // Push to talk starts muted, push to mute starts unmuted.
        if (Settings.Mode == ShortcutMode.PushToTalk) SetMuted(true, userAction: false);
        if (Settings.Mode == ShortcutMode.PushToMute) SetMuted(false, userAction: false);
    }

    void OnMuteChanged()
    {
        bool muted = Audio.IsMuted;
        Tray?.Update(muted, Audio.HasMic, Audio.TargetName);
        Window?.UpdateState();
        ShowOverlay(userAction: false);
        if (Settings.TalkWarning && muted) _talkTimer?.Start(); else _talkTimer?.Stop();
    }

    void ShowOverlay(bool userAction)
    {
        if (Overlay.IsMoving) return;
        bool muted = Audio.IsMuted;
        switch (OverlayLogic.Decide(Settings.Overlay, muted, userAction))
        {
            case OverlayAction.Hide: Overlay.HideOverlay(); break;
            case OverlayAction.ShowBrief: Overlay.ShowState(muted, Audio.HasMic, Audio.TargetName, brief: true); break;
            case OverlayAction.ShowAndStay: Overlay.ShowState(muted, Audio.HasMic, Audio.TargetName, brief: false); break;
        }
    }

    void CheckTalking()
    {
        if (!Settings.TalkWarning || !Audio.IsMuted) { _talkTimer?.Stop(); return; }
        if (Audio.Peak > 0.12f) _loudTicks++; else _loudTicks = 0;
        if (_loudTicks >= 6 && DateTime.Now - _lastTalkWarning > TimeSpan.FromSeconds(8))
        {
            _lastTalkWarning = DateTime.Now;
            _loudTicks = 0;
            Overlay.ShowTalkWarning();
        }
    }

    // ================= Settings =================

    public void ApplyShortcut()
    {
        var hotkey = Hotkey.Parse(Settings.Shortcut);
        if (hotkey == null && !string.IsNullOrEmpty(Settings.Shortcut))
            Log.Warn($"Shortcut '{Settings.Shortcut}' is not valid, ignoring it");
        Hotkeys.Hotkey = hotkey;
    }

    public void ApplyOverlaySettings()
    {
        Overlay.ApplySettings();
        ShowOverlay(userAction: false);
    }

    public void SaveSettings() => SettingsStore.Save(Settings);

    /// <summary>Save a moment later (used by sliders, so we don't write the file 50 times per drag).</summary>
    public void SaveSettingsSoon()
    {
        _saveSoonTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (_, _) =>
        {
            _saveSoonTimer!.Stop();
            SaveSettings();
        }, Dispatcher);
        _saveSoonTimer.Stop();
        _saveSoonTimer.Start();
    }

    // ================= Window and exit =================

    public void ShowMainWindow()
    {
        if (Window == null) return;
        Window.Show();
        if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
        Window.Activate();
        Window.Topmost = true;  // bring to front even if another app is in front
        Window.Topmost = false;
        Window.Focus();
    }

    public void ExitApp()
    {
        if (IsExiting) return;
        IsExiting = true;
        Log.Info("Exiting");
        try { SaveSettings(); } catch { }
        try { Hotkeys?.Dispose(); } catch { }
        try { Tray?.Dispose(); } catch { }
        try { Sounds?.Dispose(); } catch { }
        try { Overlay?.Close(); } catch { }
        try { Window?.Close(); } catch { }
        try { Audio?.Dispose(); } catch { }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (!IsExiting && Audio != null)
        {
            // Windows is shutting down or logging off.
            IsExiting = true;
            try { SaveSettings(); Hotkeys?.Dispose(); Tray?.Dispose(); } catch { }
        }
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        ExitApp();
        base.OnSessionEnding(e);
    }

    bool _errorShown;
    void ShowErrorOnce(Exception ex)
    {
        if (_errorShown) return;
        _errorShown = true;
        MessageBox.Show(
            "Something went wrong, but MicSwitch is still running.\n\n" + ex.Message +
            "\n\nIf this keeps happening, use \"Open log folder\" in the settings and send log.txt to the developer.",
            "MicSwitch", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
