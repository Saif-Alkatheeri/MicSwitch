using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MicSwitch.Services;

public enum ShortcutMode { Toggle, PushToTalk, PushToMute }
public enum OverlayMode { Off, Brief, Always, WhileMuted }
public enum StartupMute { DontChange, Remember, Muted, Unmuted }
public enum TrayClick { OpenWindow, ToggleMute }
public enum OverlayCorner { TopCenter, TopLeft, TopRight, BottomLeft, BottomRight, Custom }

/// <summary>All user settings. Saved as settings.json.</summary>
public sealed class Settings
{
    // Microphone: "" = Windows default mic, "*" = all mics, anything else = a device id.
    public string DeviceId { get; set; } = "";

    // Shortcut
    public string Shortcut { get; set; } = "Ctrl+Alt+M";
    public ShortcutMode Mode { get; set; } = ShortcutMode.Toggle;
    public string DeafenShortcut { get; set; } = "";   // mic + speakers

    // Overlay
    public OverlayMode Overlay { get; set; } = OverlayMode.Brief;
    public double OverlaySeconds { get; set; } = 1.5;
    public double OverlayScale { get; set; } = 1.0;
    public double OverlayOpacity { get; set; } = 0.95;
    public OverlayCorner OverlayPosition { get; set; } = OverlayCorner.TopCenter;
    public double OverlayX { get; set; }
    public double OverlayY { get; set; }

    // Sounds
    public bool SoundsOn { get; set; } = true;
    public double SoundVolume { get; set; } = 0.6;
    public string MuteSound { get; set; } = "";   // "" = built-in sound
    public string UnmuteSound { get; set; } = "";

    // General
    public bool StartMinimized { get; set; } = true;
    public StartupMute OnStart { get; set; } = StartupMute.DontChange;
    public bool LastMuted { get; set; }
    public bool LockMute { get; set; }
    public bool TalkWarning { get; set; }
    public string Theme { get; set; } = "Navy";
    public int LastPage { get; set; }
    public bool CloseToTray { get; set; } = true;
    public TrayClick TrayLeftClick { get; set; } = TrayClick.OpenWindow;
    public bool TrayTipShown { get; set; }

    /// <summary>Copies every value from another Settings object (used by "Reset all settings").</summary>
    public void CopyFrom(Settings other)
    {
        foreach (var property in typeof(Settings).GetProperties())
            if (property.CanWrite) property.SetValue(this, property.GetValue(other));
    }
}

/// <summary>Loads and saves <see cref="Settings"/>. A broken file is backed up and replaced by defaults.</summary>
public static class SettingsStore
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keep "Ctrl+M" readable
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() },
    };

    public static Settings Load(string? path = null)
    {
        path ??= AppPaths.SettingsFile;
        try
        {
            if (!File.Exists(path))
                return new Settings();
            var json = File.ReadAllText(path);
            var settings = JsonSerializer.Deserialize<Settings>(json, Options) ?? new Settings();
            Clean(settings);
            return settings;
        }
        catch (Exception ex)
        {
            Log.Error("Settings file was broken, using defaults", ex);
            try { File.Copy(path, path + ".broken", overwrite: true); } catch { }
            return new Settings();
        }
    }

    public static void Save(Settings settings, string? path = null)
    {
        path ??= AppPaths.SettingsFile;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
            File.Move(temp, path, overwrite: true); // replace in one step, so a crash never leaves half a file
        }
        catch (Exception ex)
        {
            Log.Error("Could not save settings", ex);
        }
    }

    /// <summary>Fix values that are out of range (for example if someone edits the file by hand).</summary>
    static void Clean(Settings s)
    {
        s.DeviceId ??= "";
        s.Shortcut ??= "";
        s.DeafenShortcut ??= "";
        s.MuteSound ??= "";
        s.UnmuteSound ??= "";
        s.Theme ??= "Navy";
        s.OverlaySeconds = Math.Clamp(s.OverlaySeconds, 0.5, 10);
        s.OverlayScale = Math.Clamp(s.OverlayScale, 0.6, 2.0);
        s.OverlayOpacity = Math.Clamp(s.OverlayOpacity, 0.01, 1.0);
        s.SoundVolume = Math.Clamp(s.SoundVolume, 0, 1);
    }
}
