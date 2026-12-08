using System.IO;
using NAudio.Wave;

namespace MicSwitch.Services;

/// <summary>
/// Plays the mute / unmute sounds.
/// Built-in sounds are made in code (short soft tones), so no sound files need to ship.
/// Custom sounds can be any WAV (or MP3) file.
/// </summary>
public sealed class SoundService : IDisposable
{
    readonly byte[] _builtInMute = Tones.MakeWav(new[] { 660.0, 440.0 });
    readonly byte[] _builtInUnmute = Tones.MakeWav(new[] { 440.0, 660.0 });
    WaveOutEvent? _player;
    IDisposable? _currentStream;

    public void Play(bool muted, Settings settings)
    {
        if (!settings.SoundsOn) return;
        Play(muted ? settings.MuteSound : settings.UnmuteSound, muted, (float)settings.SoundVolume);
    }

    /// <summary>Plays a custom file, or the built-in sound when the path is empty or the file is broken.</summary>
    public void Play(string customPath, bool muted, float volume)
    {
        try
        {
            Stop();
            WaveStream stream;
            if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
            {
                try
                {
                    stream = new AudioFileReader(customPath);
                }
                catch (Exception ex)
                {
                    Log.Warn($"Custom sound could not be played ({ex.Message}), using built-in sound");
                    stream = BuiltIn(muted);
                }
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(customPath))
                    Log.Warn($"Custom sound file not found: {customPath}");
                stream = BuiltIn(muted);
            }

            _currentStream = stream;
            _player = new WaveOutEvent { Volume = Math.Clamp(volume, 0f, 1f) };
            _player.Init(stream);
            _player.Play();
        }
        catch (Exception ex)
        {
            Log.Error("Could not play sound", ex);
            Stop();
        }
    }

    WaveStream BuiltIn(bool muted) =>
        new WaveFileReader(new MemoryStream(muted ? _builtInMute : _builtInUnmute));

    /// <summary>Checks if a file can be used as a sound. Returns an error message, or null if it is fine.</summary>
    public static string? CheckFile(string path)
    {
        try
        {
            using var reader = new AudioFileReader(path);
            if (reader.TotalTime > TimeSpan.FromSeconds(10))
                return "This sound is longer than 10 seconds. A short sound works best.";
            return null;
        }
        catch (Exception ex)
        {
            return "This file can't be played: " + ex.Message;
        }
    }

    void Stop()
    {
        try { _player?.Stop(); } catch { }
        try { _player?.Dispose(); } catch { }
        try { _currentStream?.Dispose(); } catch { }
        _player = null;
        _currentStream = null;
    }

    public void Dispose() => Stop();
}

/// <summary>Makes small WAV files in memory.</summary>
public static class Tones
{
    /// <summary>Creates a 16-bit mono WAV with a few short soft notes.</summary>
    public static byte[] MakeWav(double[] notes, int sampleRate = 44100, double noteSeconds = 0.07)
    {
        int perNote = (int)(sampleRate * noteSeconds);
        var samples = new short[perNote * notes.Length];
        for (int n = 0; n < notes.Length; n++)
        {
            for (int i = 0; i < perNote; i++)
            {
                double t = (double)i / sampleRate;
                // Soft start and end so the sound never clicks.
                double fade = Math.Min(1.0, Math.Min(i, perNote - i) / (sampleRate * 0.008));
                double value = Math.Sin(2 * Math.PI * notes[n] * t) * 0.45 * fade;
                samples[n * perNote + i] = (short)(value * short.MaxValue);
            }
        }

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int dataBytes = samples.Length * 2;
        w.Write("RIFF"u8.ToArray()); w.Write(36 + dataBytes); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(sampleRate); w.Write(sampleRate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(dataBytes);
        foreach (var s in samples) w.Write(s);
        w.Flush();
        return ms.ToArray();
    }
}
