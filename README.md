# MicSwitch

**Mute and unmute your microphone with one shortcut. Works in fullscreen games.**

A small, free Windows app. No account, no internet, no tracking.

![MicSwitch](docs/screenshots/main.jpg)

---

## Features

- **One shortcut** to mute / unmute. Record it with the **Record** button.
  Keys, key combos, a single key like `RightCtrl`, **mouse side buttons** and middle click all work.
- **Three modes:** Toggle, **Push to talk** (hold to speak), **Push to mute** (hold to mute).
- **Works inside fullscreen games.**
- Control the **Windows default mic**, **one chosen mic**, or **all mics at once**.
- **On-screen overlay:** off, for a moment, always, or only while muted.
  Pick a corner or **drag it anywhere**. Change size and opacity.
- **Sounds** on mute / unmute. Use the built-in sounds or **your own WAV / MP3**.
- **Tray icon** (green = on, red = muted) with a right-click menu.
- **Start with Windows** (optional, no admin needed).
- **Lock mute:** stops Discord, Teams or other apps from unmuting you.
- **"You're muted" warning** when you talk while muted.
- **Live mic level** and **mic volume** slider.
- **Unplug-safe:** if a mic is unplugged or the default mic changes, MicSwitch keeps going and picks it up again.
  A newly plugged-in mic follows your mute choice.
- **Taskbar button:** hover the taskbar icon for a quick mute button.
- **Themes:** Navy, Midnight, Light (only colours change, never the layout).
- **Portable mode:** put an empty file called `portable.txt` next to `MicSwitch.exe` and settings are saved next to the exe.

## Screenshots

| Main window | Overlay |
|---|---|
| ![Main window](docs/screenshots/main.jpg) | ![Overlay](docs/screenshots/overlay.jpg) |

## Install

**Option 1 - Installer (recommended)**

1. Go to [Releases](https://github.com/Saif-Alkatheeri/MicSwitch/releases/latest).
2. Download `MicSwitch-Setup-x.y.z.exe` and run it.
3. Done. MicSwitch opens and adds itself to the Start menu.

The installer does **not** need admin rights. It installs to `%LocalAppData%\Programs\MicSwitch`.
Uninstall from **Settings > Apps** like any other app.

**Option 2 - Portable**

1. Download `MicSwitch.exe` from [Releases](https://github.com/Saif-Alkatheeri/MicSwitch/releases/latest).
2. Put it in any folder and double-click it. Nothing else to install.

> **Windows SmartScreen** may say "Windows protected your PC" because the app is new and not code-signed.
> Click **More info > Run anyway**. The full source code is here, and every release is built by GitHub Actions
> from this code. You can compare the file with `SHA256SUMS.txt` in the release.

**Needs:** Windows 10 or 11, 64-bit. Nothing else (the .NET runtime is built in).

## How to use

1. Open MicSwitch. Pick your mic (or keep "Windows default").
2. Click **Record** and press your shortcut (Esc cancels).
3. Press the shortcut anywhere, even in a game. The overlay and sound tell you the new state.
4. Closing the window keeps MicSwitch in the tray. Right-click the tray icon > **Exit** to quit.

## Safety and privacy

- **No network calls.** MicSwitch never connects to the internet. (The only link is the "GitHub" text, which opens this page in your browser when *you* click it.)
- **No admin rights.** It runs as a normal user.
- **Keyboard:** MicSwitch uses the normal Windows keyboard hook to see your shortcut. Keys are only compared with your shortcut.
  Nothing is stored, logged or sent. Other keys pass through unchanged.
- **Microphone:** while the MicSwitch window is open, it reads the mic level for the level bar.
  The sound is thrown away at once. Windows may show the "mic in use" icon while the window is open. Close the window and it stops.
- **Files it writes:** `%AppData%\MicSwitch\settings.json` and `log.txt` (max ~1 MB). That's all.
- **Start with Windows** uses the normal per-user startup entry. You can see it in Task Manager > Startup apps.

## FAQ

**The shortcut does not work in one game.**
If the game runs **as administrator**, Windows blocks normal apps from seeing keys in it.
Right-click MicSwitch > **Run as administrator** for that game. This is the only case where admin is useful.
Some anti-cheat systems can also block keyboard hooks.

**The overlay does not show over my game.**
Overlays can't draw over **exclusive fullscreen**. Set the game to **Borderless** or **Windowed fullscreen**.
The shortcut and sound still work in exclusive fullscreen.

**Discord / Teams shows me as unmuted.**
MicSwitch mutes the mic in Windows itself, so every app gets silence. Some apps show their own mute button separately.
Turn on **Lock mute** if an app keeps unmuting your mic.

**The "You're muted" warning does not appear.**
Windows only measures mic level while an app is using the mic (for example Discord or a game).
With some mics, Windows reports no level at all while muted, so the warning can't work for those.

**Which sound files can I use?**
WAV or MP3. Short sounds (under 1 second) work best. If the file is moved or deleted, the built-in sound is used.

**Where are my settings? How do I reset?**
`%AppData%\MicSwitch\settings.json`. Exit MicSwitch and delete that file to reset everything.

**How do I report a bug?**
In MicSwitch click **Open log folder (for bug reports)** and send `log.txt` with a short description in a
[GitHub issue](https://github.com/Saif-Alkatheeri/MicSwitch/issues). The log contains no personal data, only app events and mic names.

## Build it yourself

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
git clone https://github.com/Saif-Alkatheeri/MicSwitch.git
cd MicSwitch
dotnet test
dotnet publish src/MicSwitch/MicSwitch.csproj -c Release -r win-x64 -p:PublishSingleFile=true -o dist
```

The exe is in `dist\MicSwitch.exe`. To build the installer, install [Inno Setup 6](https://jrsoftware.org/isinfo.php) and run:

```powershell
ISCC.exe /DMyAppVersion=1.0.0 installer\MicSwitch.iss
```

### Project layout

```
src/MicSwitch/            The app
  App.xaml(.cs)           Starts everything, connects the parts
  MainWindow.xaml(.cs)    The settings window
  OverlayWindow.xaml(.cs) The on-screen overlay
  Services/               AudioService (mics), HotkeyService (shortcut), SoundService,
                          TrayService, StartupService, Settings, Theme, Icons, Log
tests/MicSwitch.Tests/    Unit tests (xUnit)
installer/MicSwitch.iss   Installer script (Inno Setup)
.github/workflows/        Builds, tests and releases automatically
```

### Making a release

1. Change `<Version>` in `Directory.Build.props` and add notes to `CHANGELOG.md`.
2. Commit, then push a tag: `git tag v1.0.1` and `git push origin v1.0.1`.
3. GitHub Actions builds the exe and installer and attaches them to a new Release.

## License

[MIT](LICENSE). Uses [NAudio](https://github.com/naudio/NAudio) (MIT).
