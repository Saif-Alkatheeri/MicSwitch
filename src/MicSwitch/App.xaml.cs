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
    public HotkeyService DeafenHotkeys { get; private set; } = null!;
    public bool IsDeafened { get; private set; }
    bool _mutedBeforeDeafen;
    public SoundService Sounds { get; private set; } = null!;
    public TrayService Tray { get; private set; } = null!;
    public OverlayWindow Overlay { get; private set; } = null!;
    public MainWindow? Window { get; private set; }
    public bool IsExiting { get; private set; }

    static readonly string[] Commands = { "--show", "--toggle", "--mute", "--unmute", "--tray" };
    Mutex? _singleInstance;
    readonly List<EventWaitHandle> _signals = new();
    DispatcherTimer? _saveSoonTimer;
    DispatcherTimer? _talkTimer;
    int _loudTicks;
    DateTime _lastTalkWarning;

    protected override void OnStartup(StartupEventArgs e)
    {
        // 1. Only one MicSwitch at a time. A second start just shows the first one's window.
        //    Taskbar jump list items start MicSwitch again with --toggle / --mute / --unmute / --show;
        //    that second copy only passes the command on and closes.
        _singleInstance = new Mutex(true, InstanceName, out bool isFirst);
        string command = e.Args.FirstOrDefault(a => Commands.Contains(a)) ?? "--show";
        if (!isFirst)
        {
            if (command == "--tray") command = "--show";
            try { EventWaitHandle.OpenExisting(InstanceName + command).Set(); } catch { }
            Shutdown();
            return;
        }
        foreach (var cmd in Commands)
        {
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + cmd);
            _signals.Add(signal);
            var name = cmd;
            new Thread(() =>
            {
                while (signal.WaitOne())
                    Dispatcher.BeginInvoke(() => RunCommand(name));
            }) { IsBackground = true, Name = "Signal" + cmd }.Start();
        }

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
        DeafenHotkeys = new HotkeyService(Dispatcher);
        DeafenHotkeys.Pressed += ToggleDeafen;
        DeafenHotkeys.Start();
        ApplyShortcut();

        Tray = new TrayService { LeftClickMode = () => Settings.TrayLeftClick, BuildExtraItems = TrayItems };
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

        // For developers: make README screenshots and quit (see ScreenshotExporter).
        int exportIndex = Array.IndexOf(e.Args, "--export-screenshots");
        if (exportIndex >= 0 && exportIndex + 1 < e.Args.Length)
        {
            _ = ScreenshotExporter.Run(this, Window, Overlay, e.Args[exportIndex + 1]);
            return;
        }

        // 6. Show the window, unless we start hidden. The very first start always shows it.
        bool startHidden = !firstRun && (e.Args.Contains("--tray") || Settings.StartMinimized ||
                                          command is "--toggle" or "--mute" or "--unmute");
        if (!startHidden || e.Args.Contains("--show"))
            ShowMainWindow();
        else
            Log.Info("Started hidden in the tray");
        if (command is "--toggle" or "--mute" or "--unmute") RunCommand(command);

        SetUpJumpList();
    }

    void RunCommand(string command)
    {
        switch (command)
        {
            case "--toggle": ToggleMute(); break;
            case "--mute": SetMuted(true, userAction: true); break;
            case "--unmute": SetMuted(false, userAction: true); break;
            case "--show": ShowMainWindow(); break;
        }
    }

    /// <summary>Right-click MicSwitch on the taskbar: quick actions.</summary>
    void SetUpJumpList()
    {
        try
        {
            var exe = Environment.ProcessPath ?? "";
            System.Windows.Shell.JumpTask Task(string title, string args, string desc) => new()
            {
                Title = title, Arguments = args, Description = desc,
                ApplicationPath = exe, IconResourcePath = exe,
            };
            var list = new System.Windows.Shell.JumpList();
            list.JumpItems.Add(Task("Mute / unmute", "--toggle", "Switch the microphone on or off"));
            list.JumpItems.Add(Task("Mute microphone", "--mute", "Mute the microphone"));
            list.JumpItems.Add(Task("Unmute microphone", "--unmute", "Turn the microphone on"));
            list.JumpItems.Add(Task("Open settings", "--show", "Open the MicSwitch window"));
            list.ShowFrequentCategory = false;
            list.ShowRecentCategory = false;
            System.Windows.Shell.JumpList.SetJumpList(this, list);
            list.Apply();
        }
        catch (Exception ex)
        {
            Log.Warn($"Jump list not set: {ex.Message}");
        }
    }

    /// <summary>The extra tray menu items (rebuilt every time the menu opens).</summary>
    IEnumerable<System.Windows.Forms.ToolStripItem> TrayItems()
    {
        var mics = new List<(string, bool, Action)>
        {
            ("Windows default mic", Settings.DeviceId == AudioService.DefaultId, () => SelectMic(AudioService.DefaultId)),
            ("All microphones", Settings.DeviceId == AudioService.AllId, () => SelectMic(AudioService.AllId)),
        };
        mics.AddRange(Audio.Devices.Select(d => (d.Name, Settings.DeviceId == d.Id, (Action)(() => SelectMic(d.Id)))));
        yield return TrayService.Choice("Microphone", mics);

        yield return TrayService.Choice("Shortcut mode", new (string, bool, Action)[]
        {
            ("Toggle", Settings.Mode == ShortcutMode.Toggle, () => SetMode(ShortcutMode.Toggle)),
            ("Push to talk", Settings.Mode == ShortcutMode.PushToTalk, () => SetMode(ShortcutMode.PushToTalk)),
            ("Push to mute", Settings.Mode == ShortcutMode.PushToMute, () => SetMode(ShortcutMode.PushToMute)),
        });

        yield return TrayService.Choice("Overlay", new (string, bool, Action)[]
        {
            ("Off", Settings.Overlay == OverlayMode.Off, () => SetOverlay(OverlayMode.Off)),
            ("For a moment", Settings.Overlay == OverlayMode.Brief, () => SetOverlay(OverlayMode.Brief)),
            ("Always", Settings.Overlay == OverlayMode.Always, () => SetOverlay(OverlayMode.Always)),
            ("Only while muted", Settings.Overlay == OverlayMode.WhileMuted, () => SetOverlay(OverlayMode.WhileMuted)),
        });

        yield return TrayService.Check("Deafen (mic + speakers off)", IsDeafened, ToggleDeafen);
        yield return TrayService.Check("Play sounds", Settings.SoundsOn, () => { Settings.SoundsOn = !Settings.SoundsOn; SettingsChangedOutside(); });
        yield return TrayService.Check("Lock mute", Settings.LockMute, () =>
        {
            Settings.LockMute = !Settings.LockMute;
            Audio.LockMute = Settings.LockMute;
            SettingsChangedOutside();
        });
        yield return TrayService.Check("Warn when talking while muted", Settings.TalkWarning, () =>
        {
            Settings.TalkWarning = !Settings.TalkWarning;
            SettingsChangedOutside();
            OnMuteChanged();
        });
        yield return new System.Windows.Forms.ToolStripMenuItem("Open log folder", null, (_, _) => Window?.OpenLogFolder());
    }

    void SelectMic(string id) { Settings.DeviceId = id; Audio.Select(id); SettingsChangedOutside(); }
    void SetMode(ShortcutMode mode) { Settings.Mode = mode; OnModeChanged(); SettingsChangedOutside(); }
    void SetOverlay(OverlayMode mode) { Settings.Overlay = mode; ApplyOverlaySettings(); SettingsChangedOutside(); }

    /// <summary>A setting was changed from the tray: save it and update the window.</summary>
    void SettingsChangedOutside()
    {
        SaveSettings();
        Window?.ReloadSettings();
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
        if (IsDeafened && !muted)
        {
            // Unmuting the mic while deafened also brings the speakers back.
            IsDeafened = false;
            Audio.SpeakersMuted = false;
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
        DeafenHotkeys.Hotkey = Hotkey.Parse(Settings.DeafenShortcut);
    }

    /// <summary>Deafen = mute mic and speakers. Pressing again puts both back the way they were.</summary>
    public void ToggleDeafen()
    {
        if (!IsDeafened)
        {
            _mutedBeforeDeafen = Audio.IsMuted;
            IsDeafened = true;
            Audio.SpeakersMuted = true;
            if (Audio.HasMic) Audio.SetMuted(true);
            Sounds.Play(true, Settings);
            Overlay.ShowState(true, Audio.HasMic, "Deafened: mic and speakers off", brief: Settings.Overlay != OverlayMode.Always && Settings.Overlay != OverlayMode.WhileMuted);
        }
        else
        {
            IsDeafened = false;
            Audio.SpeakersMuted = false;
            if (Audio.HasMic) Audio.SetMuted(_mutedBeforeDeafen);
            Sounds.Play(_mutedBeforeDeafen, Settings);
            ShowOverlay(userAction: true);
        }
        Log.Info($"Deafen: {IsDeafened}");
        OnMuteChanged();
    }

    /// <summary>Back to default settings (keeps "start with Windows" as it is).</summary>
    public void ResetSettings()
    {
        Settings.CopyFrom(new Settings());
        Audio.LockMute = Settings.LockMute;
        Audio.Select(Settings.DeviceId);
        Theme.Apply(Settings.Theme);
        ApplyShortcut();
        ApplyOverlaySettings();
        SaveSettings();
        Log.Info("Settings reset to defaults");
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
        try { DeafenHotkeys?.Dispose(); } catch { }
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
        foreach (var s in _signals) s.Dispose();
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
