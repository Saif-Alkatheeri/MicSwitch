namespace MicSwitch.Services;

/// <summary>
/// A keyboard or mouse shortcut, for example "Ctrl+Alt+M" or "Mouse4".
/// Key is a Windows virtual-key code.
/// </summary>
public sealed record Hotkey(int Key, bool Ctrl = false, bool Alt = false, bool Shift = false, bool Win = false)
{
    // Mouse buttons also have virtual-key codes.
    public const int MiddleMouse = 0x04, Mouse4 = 0x05, Mouse5 = 0x06;

    public bool IsMouse => Key is MiddleMouse or Mouse4 or Mouse5;

    static readonly Dictionary<int, string> Names = BuildNames();
    static readonly Dictionary<string, int> Codes =
        Names.ToDictionary(p => p.Value, p => p.Key, StringComparer.OrdinalIgnoreCase);

    public override string ToString()
    {
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        if (Win) parts.Add("Win");
        parts.Add(KeyName(Key));
        return string.Join("+", parts);
    }

    public static string KeyName(int vk) =>
        Names.TryGetValue(vk, out var name) ? name : $"Key{vk:X2}";

    /// <summary>Reads text like "Ctrl+Shift+F8". Returns null if the text is not a valid shortcut.</summary>
    public static Hotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.TrimEnd().EndsWith('+'))
            return null; // empty, or "Ctrl+" with no key

        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return null;

        bool ctrl = false, alt = false, shift = false, win = false;
        foreach (var mod in parts[..^1])
        {
            switch (mod.ToLowerInvariant())
            {
                case "ctrl": ctrl = true; break;
                case "alt": alt = true; break;
                case "shift": shift = true; break;
                case "win": win = true; break;
                default: return null;
            }
        }

        var keyText = parts[^1];
        int key;
        if (Codes.TryGetValue(keyText, out var code))
            key = code;
        else if (keyText.StartsWith("Key", StringComparison.OrdinalIgnoreCase) && keyText.Length == 5 &&
                 int.TryParse(keyText[3..], System.Globalization.NumberStyles.HexNumber, null, out var hex))
            key = hex;
        else
            return null;

        return new Hotkey(key, ctrl, alt, shift, win);
    }

    /// <summary>True for Shift, Ctrl, Alt and Windows keys (left, right or generic).</summary>
    public static bool IsModifier(int vk) =>
        vk is 0x10 or 0x11 or 0x12 or >= 0xA0 and <= 0xA5 or 0x5B or 0x5C;

    /// <summary>Does a key press match this shortcut? Extra modifiers are allowed (handy in games, e.g. while running with Shift).</summary>
    public bool Matches(int vk, bool ctrlDown, bool altDown, bool shiftDown, bool winDown)
    {
        if (vk != Key)
            return false;
        if (Ctrl && !ctrlDown) return false;
        if (Alt && !altDown) return false;
        if (Shift && !shiftDown) return false;
        if (Win && !winDown) return false;
        return true;
    }

    static Dictionary<int, string> BuildNames()
    {
        var n = new Dictionary<int, string>();
        for (int c = 'A'; c <= 'Z'; c++) n[c] = ((char)c).ToString();
        for (int c = '0'; c <= '9'; c++) n[c] = ((char)c).ToString();
        for (int i = 1; i <= 24; i++) n[0x6F + i] = "F" + i;
        for (int i = 0; i <= 9; i++) n[0x60 + i] = "Num" + i;

        n[MiddleMouse] = "MiddleMouse"; n[Mouse4] = "Mouse4"; n[Mouse5] = "Mouse5";
        n[0x08] = "Backspace"; n[0x09] = "Tab"; n[0x0D] = "Enter"; n[0x13] = "Pause";
        n[0x14] = "CapsLock"; n[0x1B] = "Esc"; n[0x20] = "Space";
        n[0x21] = "PageUp"; n[0x22] = "PageDown"; n[0x23] = "End"; n[0x24] = "Home";
        n[0x25] = "Left"; n[0x26] = "Up"; n[0x27] = "Right"; n[0x28] = "Down";
        n[0x2C] = "PrintScreen"; n[0x2D] = "Insert"; n[0x2E] = "Delete";
        n[0x6A] = "NumMultiply"; n[0x6B] = "NumAdd"; n[0x6D] = "NumSubtract";
        n[0x6E] = "NumDecimal"; n[0x6F] = "NumDivide"; n[0x90] = "NumLock"; n[0x91] = "ScrollLock";
        n[0x10] = "Shift"; n[0x11] = "Ctrl"; n[0x12] = "Alt";
        n[0xA0] = "LeftShift"; n[0xA1] = "RightShift"; n[0xA2] = "LeftCtrl"; n[0xA3] = "RightCtrl";
        n[0xA4] = "LeftAlt"; n[0xA5] = "RightAlt"; n[0x5B] = "LeftWin"; n[0x5C] = "RightWin"; n[0x5D] = "Menu";
        n[0xBA] = ";"; n[0xBB] = "="; n[0xBC] = ","; n[0xBD] = "-"; n[0xBE] = "."; n[0xBF] = "/";
        n[0xC0] = "`"; n[0xDB] = "["; n[0xDC] = "\\"; n[0xDD] = "]"; n[0xDE] = "'";
        n[0xAD] = "VolumeMute"; n[0xAE] = "VolumeDown"; n[0xAF] = "VolumeUp";
        n[0xB0] = "MediaNext"; n[0xB1] = "MediaPrev"; n[0xB2] = "MediaStop"; n[0xB3] = "MediaPlayPause";
        return n;
    }
}
