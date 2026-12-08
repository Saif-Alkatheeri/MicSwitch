using System.Windows.Threading;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace MicSwitch.Services;

public sealed record MicInfo(string Id, string Name, bool IsDefault);

/// <summary>
/// Talks to Windows Core Audio: lists microphones, mutes/unmutes them,
/// and notices when a mic is plugged in, unplugged, or the default changes.
/// All public members must be used from the UI thread.
/// </summary>
public sealed class AudioService : IDisposable
{
    public const string DefaultId = "";
    public const string AllId = "*";

    public event Action? DevicesChanged;
    public event Action? MuteChanged;
    /// <summary>Raised when another app unmuted the mic and "lock" muted it again.</summary>
    public event Action? LockKickedIn;

    readonly Dispatcher _ui;
    readonly MMDeviceEnumerator _enumerator = new();
    readonly DeviceWatcher _watcher;
    readonly DispatcherTimer _refreshDelay;

    List<MMDevice> _all = new();
    List<MMDevice> _targets = new();
    string? _defaultId;
    bool? _wantMuted; // what the user asked for last time (null = never asked)

    public AudioService(Dispatcher ui)
    {
        _ui = ui;
        // Windows often sends several events at once; wait a moment and refresh once.
        _refreshDelay = new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, (_, _) =>
        {
            _refreshDelay!.Stop();
            Refresh();
        }, ui);
        _refreshDelay.Stop();

        _watcher = new DeviceWatcher(this);
        try { _enumerator.RegisterEndpointNotificationCallback(_watcher); }
        catch (Exception ex) { Log.Error("Could not watch for device changes", ex); }
    }

    /// <summary>Which mic to control: DefaultId, AllId or a device id.</summary>
    public string SelectedId { get; private set; } = DefaultId;

    /// <summary>True when the chosen mic is unplugged and we use the default mic for now.</summary>
    public bool SelectedMissing { get; private set; }

    public bool LockMute { get; set; }

    public IReadOnlyList<MicInfo> Devices { get; private set; } = Array.Empty<MicInfo>();

    public bool HasMic => _targets.Count > 0;

    /// <summary>True when every controlled mic is muted.</summary>
    public bool IsMuted
    {
        get
        {
            if (_targets.Count == 0) return false;
            try { return _targets.All(d => d.AudioEndpointVolume.Mute); }
            catch (Exception ex) { DeviceProblem(ex); return _wantMuted ?? false; }
        }
    }

    /// <summary>A short name for the overlay and tray, e.g. "Headset Microphone" or "All microphones".</summary>
    public string TargetName
    {
        get
        {
            if (_targets.Count == 0) return "No microphone found";
            if (SelectedId == AllId) return _targets.Count == 1 ? SafeName(_targets[0]) : $"All microphones ({_targets.Count})";
            return SafeName(_targets[0]);
        }
    }

    public void Select(string id)
    {
        SelectedId = id ?? DefaultId;
        Refresh();
    }

    public void SetMuted(bool muted)
    {
        _wantMuted = muted;
        ApplyMute(muted);
        MuteChanged?.Invoke();
    }

    void ApplyMute(bool muted)
    {
        foreach (var device in _targets)
        {
            try { device.AudioEndpointVolume.Mute = muted; }
            catch (Exception ex) { DeviceProblem(ex); }
        }
    }

    /// <summary>Mute state of the Windows default speakers / headphones (used by Deafen).</summary>
    public bool SpeakersMuted
    {
        get
        {
            try
            {
                using var output = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                return output.AudioEndpointVolume.Mute;
            }
            catch { return false; }
        }
        set
        {
            try
            {
                using var output = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                output.AudioEndpointVolume.Mute = value;
            }
            catch (Exception ex) { Log.Warn($"Could not change speakers: {ex.Message}"); }
        }
    }

    /// <summary>Volume of the (first) controlled mic, 0 to 1.</summary>
    public float Volume
    {
        get
        {
            try { return _targets.Count > 0 ? _targets[0].AudioEndpointVolume.MasterVolumeLevelScalar : 0; }
            catch (Exception ex) { DeviceProblem(ex); return 0; }
        }
        set
        {
            foreach (var device in _targets)
            {
                try { device.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(value, 0f, 1f); }
                catch (Exception ex) { DeviceProblem(ex); }
            }
        }
    }

    /// <summary>Current sound level (0 to 1) of the controlled mics.</summary>
    public float Peak
    {
        get
        {
            float peak = 0;
            foreach (var device in _targets)
            {
                try { peak = Math.Max(peak, device.AudioMeterInformation.MasterPeakValue); }
                catch { /* a device can vanish at any time; the watcher will refresh */ }
            }
            return peak;
        }
    }

    // ---------- Live level meter ----------
    // Windows only measures a mic's level while some app is recording from it.
    // While the MicSwitch window is open we "listen" so the level bar moves.
    // The sound is thrown away at once: never saved, never sent anywhere.
    NAudio.CoreAudioApi.WasapiCapture? _meterCapture;
    bool _meterWanted;

    public void StartMeter()
    {
        _meterWanted = true;
        if (_meterCapture != null || _targets.Count == 0) return;
        try
        {
            _meterCapture = new NAudio.CoreAudioApi.WasapiCapture(_targets[0]);
            _meterCapture.StartRecording();
        }
        catch (Exception ex)
        {
            Log.Warn($"Level meter could not start: {ex.Message}");
            _meterCapture = null;
        }
    }

    public void StopMeter()
    {
        _meterWanted = false;
        try { _meterCapture?.StopRecording(); } catch { }
        try { _meterCapture?.Dispose(); } catch { }
        _meterCapture = null;
    }

    /// <summary>Reads the device list again. Safe to call any time.</summary>
    public void Refresh()
    {
        bool meter = _meterWanted;
        StopMeter();
        foreach (var device in _all)
        {
            try { device.AudioEndpointVolume.OnVolumeNotification -= OnVolumeNotification; } catch { }
            try { device.Dispose(); } catch { }
        }
        _all = new List<MMDevice>();
        _targets = new List<MMDevice>();
        _defaultId = null;

        try
        {
            _all = _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).ToList();
            if (_enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Console))
            {
                using var def = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
                _defaultId = def.ID;
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not list microphones", ex);
        }

        var defaultDevice = _all.FirstOrDefault(d => d.ID == _defaultId) ?? _all.FirstOrDefault();
        SelectedMissing = false;

        if (SelectedId == AllId)
            _targets = _all.ToList();
        else if (SelectedId == DefaultId)
            AddTarget(defaultDevice);
        else
        {
            var chosen = _all.FirstOrDefault(d => d.ID == SelectedId);
            if (chosen == null)
                SelectedMissing = true;
            AddTarget(chosen ?? defaultDevice);
        }

        foreach (var device in _targets)
        {
            try { device.AudioEndpointVolume.OnVolumeNotification += OnVolumeNotification; }
            catch (Exception ex) { Log.Warn($"Could not watch mute state: {ex.Message}"); }
        }

        Devices = _all.Select(d => new MicInfo(d.ID, SafeName(d), d.ID == _defaultId)).ToList();

        // A new mic (for example a headset you just plugged in) follows your last choice.
        if (_wantMuted == true)
            ApplyMute(true);

        if (meter) StartMeter();

        Log.Info($"Microphones: {Devices.Count}, controlling: {TargetName}{(SelectedMissing ? " (chosen mic is missing, using default)" : "")}");
        DevicesChanged?.Invoke();
        MuteChanged?.Invoke();
    }

    void AddTarget(MMDevice? device)
    {
        if (device != null) _targets.Add(device);
    }

    /// <summary>Called by Windows (on another thread) when the mute state or volume changes.</summary>
    void OnVolumeNotification(AudioVolumeNotificationData data)
    {
        bool mutedNow = data.Muted;
        _ui.BeginInvoke(() =>
        {
            if (LockMute && _wantMuted == true && !mutedNow)
            {
                Log.Info("Another app unmuted the mic. Lock mute is on, so muting again.");
                ApplyMute(true);
                LockKickedIn?.Invoke();
            }
            else if (!LockMute)
            {
                _wantMuted = IsMuted; // someone else changed it; remember the real state
            }
            MuteChanged?.Invoke();
        });
    }

    void DeviceProblem(Exception ex)
    {
        Log.Warn($"Microphone not reachable ({ex.Message}), refreshing device list");
        RequestRefresh();
    }

    internal void RequestRefresh()
    {
        _ui.BeginInvoke(() =>
        {
            _refreshDelay.Stop();
            _refreshDelay.Start();
        });
    }

    static string SafeName(MMDevice device)
    {
        try { return device.FriendlyName; }
        catch { return "Microphone"; }
    }

    public void Dispose()
    {
        _refreshDelay.Stop();
        StopMeter();
        try { _enumerator.UnregisterEndpointNotificationCallback(_watcher); } catch { }
        foreach (var device in _all)
        {
            try { device.AudioEndpointVolume.OnVolumeNotification -= OnVolumeNotification; } catch { }
            try { device.Dispose(); } catch { }
        }
        _all.Clear();
        _targets.Clear();
        try { _enumerator.Dispose(); } catch { }
    }

    /// <summary>Windows calls these methods when audio devices change.</summary>
    sealed class DeviceWatcher : IMMNotificationClient
    {
        readonly AudioService _owner;
        public DeviceWatcher(AudioService owner) => _owner = owner;

        public void OnDeviceStateChanged(string deviceId, DeviceState newState) => _owner.RequestRefresh();
        public void OnDeviceAdded(string pwstrDeviceId) => _owner.RequestRefresh();
        public void OnDeviceRemoved(string deviceId) => _owner.RequestRefresh();
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
        {
            if (flow == DataFlow.Capture) _owner.RequestRefresh();
        }
        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { /* too noisy, ignore */ }
    }
}
