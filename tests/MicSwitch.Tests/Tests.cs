using System.IO;
using MicSwitch.Services;
using Xunit;

namespace MicSwitch.Tests;

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+M")]
    [InlineData("Shift+F8")]
    [InlineData("Mouse4")]
    [InlineData("Ctrl+Mouse5")]
    [InlineData("RightCtrl")]
    [InlineData("Ctrl+Alt+Shift+Win+Num5")]
    [InlineData("Pause")]
    [InlineData("Ctrl+-")]
    [InlineData("Key07")]
    public void Text_round_trips(string text)
    {
        var hk = Hotkey.Parse(text);
        Assert.NotNull(hk);
        Assert.Equal(text, hk!.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Ctrl+")]
    [InlineData("Banana+M")]
    [InlineData("Ctrl+NotAKey")]
    public void Bad_text_gives_null(string? text) => Assert.Null(Hotkey.Parse(text));

    [Fact]
    public void Parse_ignores_case_and_spaces()
    {
        var hk = Hotkey.Parse(" ctrl + alt + m ");
        Assert.Equal(new Hotkey('M', Ctrl: true, Alt: true), hk);
    }

    [Fact]
    public void Matches_needs_required_modifiers_but_allows_extra()
    {
        var hk = new Hotkey('M', Ctrl: true);
        Assert.True(hk.Matches('M', ctrlDown: true, altDown: false, shiftDown: false, winDown: false));
        Assert.True(hk.Matches('M', ctrlDown: true, altDown: false, shiftDown: true, winDown: false));
        Assert.False(hk.Matches('M', ctrlDown: false, altDown: false, shiftDown: false, winDown: false));
        Assert.False(hk.Matches('N', ctrlDown: true, altDown: false, shiftDown: false, winDown: false));
    }

    [Fact]
    public void Mouse_buttons_are_detected()
    {
        Assert.True(new Hotkey(Hotkey.Mouse4).IsMouse);
        Assert.True(new Hotkey(Hotkey.MiddleMouse).IsMouse);
        Assert.False(new Hotkey('A').IsMouse);
    }

    [Fact]
    public void Modifiers_are_detected()
    {
        Assert.True(Hotkey.IsModifier(0xA2));  // left ctrl
        Assert.True(Hotkey.IsModifier(0x5B));  // left win
        Assert.False(Hotkey.IsModifier('A'));
    }
}

public class SettingsTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "MicSwitchTests_" + Guid.NewGuid().ToString("N"));
    string File1 => Path.Combine(_folder, "settings.json");

    public SettingsTests()
    {
        Directory.CreateDirectory(_folder);
        AppPaths.DataFolder = _folder; // keep the log in the temp folder too
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, true); } catch { }
    }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var s = SettingsStore.Load(File1);
        Assert.Equal("Ctrl+Alt+M", s.Shortcut);
        Assert.Equal(OverlayMode.Brief, s.Overlay);
    }

    [Fact]
    public void Save_then_load_keeps_values()
    {
        var s = new Settings
        {
            DeviceId = "{0.0.1.00000000}.{abc}",
            Shortcut = "Mouse5",
            Mode = ShortcutMode.PushToTalk,
            Overlay = OverlayMode.WhileMuted,
            MuteSound = @"C:\sounds\beep.wav",
            Theme = "Midnight",
            LockMute = true,
        };
        SettingsStore.Save(s, File1);
        var loaded = SettingsStore.Load(File1);

        Assert.Equal(s.DeviceId, loaded.DeviceId);
        Assert.Equal("Mouse5", loaded.Shortcut);
        Assert.Equal(ShortcutMode.PushToTalk, loaded.Mode);
        Assert.Equal(OverlayMode.WhileMuted, loaded.Overlay);
        Assert.Equal(s.MuteSound, loaded.MuteSound);
        Assert.Equal("Midnight", loaded.Theme);
        Assert.True(loaded.LockMute);
        Assert.Contains("\"PushToTalk\"", File.ReadAllText(File1)); // enums saved as readable words
    }

    [Fact]
    public void Broken_file_gives_defaults_and_backup()
    {
        File.WriteAllText(File1, "{ this is not json");
        var s = SettingsStore.Load(File1);
        Assert.Equal("Ctrl+Alt+M", s.Shortcut);
        Assert.True(File.Exists(File1 + ".broken"));
    }

    [Fact]
    public void Out_of_range_values_are_fixed()
    {
        File.WriteAllText(File1, "{ \"OverlayScale\": 50, \"SoundVolume\": -3, \"OverlaySeconds\": 0 }");
        var s = SettingsStore.Load(File1);
        Assert.Equal(2.0, s.OverlayScale);
        Assert.Equal(0, s.SoundVolume);
        Assert.Equal(0.5, s.OverlaySeconds);
    }

    [Fact]
    public void CopyFrom_resets_every_value()
    {
        var s = new Settings { Shortcut = "F9", DeafenShortcut = "F10", Theme = "Light", OverlayOpacity = 0.01, LastPage = 4 };
        s.CopyFrom(new Settings());
        Assert.Equal("Ctrl+Alt+M", s.Shortcut);
        Assert.Equal("", s.DeafenShortcut);
        Assert.Equal("Navy", s.Theme);
        Assert.Equal(0.95, s.OverlayOpacity);
        Assert.Equal(0, s.LastPage);
    }

    [Fact]
    public void Low_opacity_is_allowed()
    {
        File.WriteAllText(File1, "{ \"OverlayOpacity\": 0.01 }");
        Assert.Equal(0.01, SettingsStore.Load(File1).OverlayOpacity);
    }

    [Fact]
    public void Old_settings_file_with_unknown_fields_still_loads()
    {
        File.WriteAllText(File1, "{ \"Layout\": \"Landscape\", \"Shortcut\": \"F8\" }");
        Assert.Equal("F8", SettingsStore.Load(File1).Shortcut);
    }

    [Fact]
    public void Log_writes_a_file()
    {
        Log.Info("hello from test");
        Assert.Contains("hello from test", File.ReadAllText(AppPaths.LogFile));
    }
}

public class OverlayLogicTests
{
    [Theory]
    [InlineData(OverlayMode.Off, true, true, OverlayAction.Hide)]
    [InlineData(OverlayMode.Brief, true, true, OverlayAction.ShowBrief)]
    [InlineData(OverlayMode.Brief, false, false, OverlayAction.Nothing)]
    [InlineData(OverlayMode.Always, false, false, OverlayAction.ShowAndStay)]
    [InlineData(OverlayMode.WhileMuted, true, false, OverlayAction.ShowAndStay)]
    [InlineData(OverlayMode.WhileMuted, false, true, OverlayAction.ShowBrief)]
    [InlineData(OverlayMode.WhileMuted, false, false, OverlayAction.Hide)]
    public void Decides_correctly(OverlayMode mode, bool muted, bool userAction, OverlayAction expected) =>
        Assert.Equal(expected, OverlayLogic.Decide(mode, muted, userAction));
}

public class SoundTests
{
    [Fact]
    public void Built_in_tone_is_a_valid_wav()
    {
        var wav = Tones.MakeWav(new[] { 440.0, 660.0 });
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
        using var reader = new NAudio.Wave.WaveFileReader(new MemoryStream(wav));
        Assert.Equal(44100, reader.WaveFormat.SampleRate);
        Assert.InRange(reader.TotalTime.TotalMilliseconds, 100, 200);
    }

    [Fact]
    public void Bad_sound_file_is_reported()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        File.WriteAllText(path, "not a sound");
        try { Assert.NotNull(SoundService.CheckFile(path)); }
        finally { File.Delete(path); }
    }
}
