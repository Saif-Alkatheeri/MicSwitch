using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace MicSwitch.Services;

/// <summary>
/// Listens for the global shortcut, even when a fullscreen game has focus.
///
/// How: a Windows "low-level keyboard hook" (and a mouse hook only when the shortcut is a mouse button).
/// This is the normal, documented Windows way. Keys are only compared with your shortcut;
/// nothing is stored, logged or sent anywhere. Keys are always passed on to other apps.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    public event Action? Pressed;
    public event Action? Released;
    /// <summary>Raised when recording ends. The value is null if you pressed Esc.</summary>
    public event Action<Hotkey?>? Recorded;

    readonly Dispatcher _ui;
    readonly HookProc _keyboardProc;
    readonly HookProc _mouseProc;
    IntPtr _keyboardHook, _mouseHook;

    Hotkey? _hotkey;
    bool _isDown;
    bool _recording;
    int _lonelyModifier; // while recording: a modifier pressed alone (e.g. Right Ctrl as push-to-talk)

    public HotkeyService(Dispatcher ui)
    {
        _ui = ui;
        // Keep the delegates in fields so the garbage collector does not remove them.
        _keyboardProc = KeyboardCallback;
        _mouseProc = MouseCallback;
    }

    public Hotkey? Hotkey
    {
        get => _hotkey;
        set { _hotkey = value; _isDown = false; UpdateMouseHook(); }
    }

    public bool IsRecording => _recording;

    public void Start()
    {
        _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, GetModuleHandle(null), 0);
        if (_keyboardHook == IntPtr.Zero)
            Log.Error($"Keyboard hook failed, Windows error {Marshal.GetLastWin32Error()}");
        UpdateMouseHook();
    }

    public void StartRecording()
    {
        _recording = true;
        _lonelyModifier = 0;
        UpdateMouseHook();
    }

    public void CancelRecording()
    {
        if (_recording) FinishRecording(null);
    }

    void FinishRecording(Hotkey? result)
    {
        _recording = false;
        _lonelyModifier = 0;
        _isDown = false;
        UpdateMouseHook();
        _ui.BeginInvoke(() => Recorded?.Invoke(result));
    }

    /// <summary>The mouse hook is only on when it is needed, so normal mouse use is not touched at all.</summary>
    void UpdateMouseHook()
    {
        bool need = _recording || (_hotkey?.IsMouse ?? false);
        if (need && _mouseHook == IntPtr.Zero && _keyboardHook != IntPtr.Zero)
            _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, GetModuleHandle(null), 0);
        else if (!need && _mouseHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
    }

    // ---------- Keyboard ----------

    IntPtr KeyboardCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0)
            {
                int msg = (int)wParam;
                int vk = Marshal.ReadInt32(lParam); // first field of KBDLLHOOKSTRUCT is vkCode
                bool down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
                bool up = msg is WM_KEYUP or WM_SYSKEYUP;

                if (_recording)
                {
                    if (RecordKey(vk, down, up))
                        return (IntPtr)1; // eat the key so it does not type into other apps
                }
                else
                {
                    HandleKey(vk, down, up);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Keyboard hook error", ex);
        }
        return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    bool RecordKey(int vk, bool down, bool up)
    {
        if (down)
        {
            if (vk == 0x1B) // Esc cancels
            {
                FinishRecording(null);
                return true;
            }
            if (Hotkey.IsModifier(vk))
            {
                if (_lonelyModifier == 0) _lonelyModifier = vk;
                return false;
            }
            FinishRecording(new Hotkey(vk, IsCtrlDown(), IsAltDown(), IsShiftDown(), IsWinDown()));
            return true;
        }
        if (up && vk == _lonelyModifier)
        {
            // A modifier key was pressed and released alone, so use that key by itself.
            FinishRecording(new Hotkey(vk));
        }
        return false;
    }

    void HandleKey(int vk, bool down, bool up)
    {
        var hk = _hotkey;
        if (hk == null || hk.IsMouse || vk != hk.Key)
            return;

        if (down && !_isDown && hk.Matches(vk, IsCtrlDown(), IsAltDown(), IsShiftDown(), IsWinDown()))
        {
            _isDown = true; // ignore key-repeat while held
            _ui.BeginInvoke(() => Pressed?.Invoke());
        }
        else if (up && _isDown)
        {
            _isDown = false;
            _ui.BeginInvoke(() => Released?.Invoke());
        }
    }

    // ---------- Mouse ----------

    IntPtr MouseCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0)
            {
                int msg = (int)wParam;
                int button = 0;
                bool down = false;
                if (msg is WM_MBUTTONDOWN or WM_MBUTTONUP)
                {
                    button = Hotkey.MiddleMouse;
                    down = msg == WM_MBUTTONDOWN;
                }
                else if (msg is WM_XBUTTONDOWN or WM_XBUTTONUP)
                {
                    int mouseData = Marshal.ReadInt32(lParam, 8); // MSLLHOOKSTRUCT.mouseData
                    button = (mouseData >> 16) == 1 ? Hotkey.Mouse4 : Hotkey.Mouse5;
                    down = msg == WM_XBUTTONDOWN;
                }

                if (button != 0)
                {
                    if (_recording)
                    {
                        if (down)
                            FinishRecording(new Hotkey(button, IsCtrlDown(), IsAltDown(), IsShiftDown(), IsWinDown()));
                        return (IntPtr)1;
                    }
                    var hk = _hotkey;
                    if (hk != null && hk.Key == button)
                    {
                        if (down && !_isDown && hk.Matches(button, IsCtrlDown(), IsAltDown(), IsShiftDown(), IsWinDown()))
                        {
                            _isDown = true;
                            _ui.BeginInvoke(() => Pressed?.Invoke());
                        }
                        else if (!down && _isDown)
                        {
                            _isDown = false;
                            _ui.BeginInvoke(() => Released?.Invoke());
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Mouse hook error", ex);
        }
        return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_keyboardHook != IntPtr.Zero) UnhookWindowsHookEx(_keyboardHook);
        if (_mouseHook != IntPtr.Zero) UnhookWindowsHookEx(_mouseHook);
        _keyboardHook = _mouseHook = IntPtr.Zero;
    }

    // ---------- Windows API ----------

    static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
    static bool IsCtrlDown() => IsDown(0x11);
    static bool IsAltDown() => IsDown(0x12);
    static bool IsShiftDown() => IsDown(0x10);
    static bool IsWinDown() => IsDown(0x5B) || IsDown(0x5C);

    const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
    const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
    const int WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_XBUTTONDOWN = 0x20B, WM_XBUTTONUP = 0x20C;

    delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vKey);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? lpModuleName);
}
