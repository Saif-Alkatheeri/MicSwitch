<h1 align="center">MicSwitch</h1>

<p align="center"><b>Mute your microphone with one shortcut. Works in fullscreen games.</b><br>
Free and open source for Windows 10 / 11. No account, no internet, no tracking.</p>

<p align="center">
  <a href="https://github.com/Saif-Alkatheeri/MicSwitch/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/Saif-Alkatheeri/MicSwitch?label=download&color=4F8CFF"></a>
  <a href="https://github.com/Saif-Alkatheeri/MicSwitch/actions"><img alt="Build" src="https://img.shields.io/github/actions/workflow/status/Saif-Alkatheeri/MicSwitch/release.yml"></a>
  <a href="LICENSE"><img alt="MIT" src="https://img.shields.io/badge/license-MIT-22C55E"></a>
</p>

<p align="center"><img src="docs/screenshots/page-shortcuts.png" width="820" alt="MicSwitch window"></p>

## Download

Get **`MicSwitch-Setup-x.y.z.exe`** from [Releases](https://github.com/Saif-Alkatheeri/MicSwitch/releases/latest) and run it.
No admin needed. Prefer no install? Download **`MicSwitch.exe`** and run it from any folder.

> SmartScreen may say "Windows protected your PC" because the app is new and not code-signed.
> Click **More info > Run anyway**. Every release is built by GitHub Actions from this code (see `SHA256SUMS.txt`).

## Features

| | |
|---|---|
| **Shortcut** | Any key, combo, single key (`RightCtrl`), mouse side button or middle click. Works in games. |
| **Modes** | Toggle, push to talk, push to mute. Separate **deafen** shortcut (mutes mic and speakers). |
| **Mics** | Windows default, one chosen mic, or all mics. Keeps working when a mic is unplugged. |
| **Overlay** | Shows for a moment, always, or only while muted. Any corner or drag anywhere. Size and 1-100% opacity. |
| **Sounds** | Built-in or your own WAV / MP3, with volume. |
| **Protection** | **Lock mute** stops Discord / Teams from unmuting you. **"You're muted"** warning when you talk. |
| **Quick access** | Tray icon and menu, taskbar menu and taskbar mute button. No need to open the window. |
| **Extras** | Start with Windows, three themes, portable mode, live mic level, reset button. |

<p>
  <img src="docs/screenshots/overlay-muted.png" width="300" alt="Overlay muted">
  <img src="docs/screenshots/overlay-on.png" width="300" alt="Overlay on">
</p>

<details>
<summary><b>More screenshots</b></summary>

<img src="docs/screenshots/page-microphone.png" width="820" alt="Microphone page">
<img src="docs/screenshots/page-overlay.png" width="820" alt="Overlay page">
<img src="docs/screenshots/page-sounds.png" width="820" alt="Sounds page">
<img src="docs/screenshots/page-general.png" width="820" alt="General page">
</details>

## How to use

1. Open MicSwitch and pick your mic (or keep "Windows default").
2. Go to **Shortcuts**, click **Record** and press your shortcut.
3. Press it anywhere, even in a game. The overlay and sound show the new state.

Closing the window keeps MicSwitch in the tray. Right-click the tray icon and choose **Exit** to quit.

<details>
<summary><b>Privacy and safety</b></summary>

- **No network.** MicSwitch never connects to the internet.
- **No admin.** It runs as a normal user and installs per user.
- **Keyboard:** it uses the normal Windows keyboard hook only to compare keys with your shortcut. Nothing is stored or sent.
- **Mic:** while the window is open it reads the mic level for the level bar. The sound is thrown away at once.
- **Files:** only `%AppData%\MicSwitch\settings.json` and `log.txt` (max ~1 MB).
</details>

<details>
<summary><b>FAQ</b></summary>

**The shortcut does not work in one game.**
The game probably runs as administrator. Run MicSwitch as administrator too. Some anti-cheat systems also block keyboard hooks.

**The overlay does not show over my game.**
Overlays can't draw over exclusive fullscreen. Use Borderless / Windowed fullscreen. The shortcut and sound still work.

**Discord / Teams still shows me as unmuted.**
MicSwitch mutes the mic in Windows, so every app gets silence. Apps have their own separate mute button.
Turn on **Lock mute** if an app keeps unmuting the mic.

**The "You're muted" warning does not appear.**
Windows only measures mic level while an app is using the mic. Some mics report no level while muted.

**How do I reset or report a bug?**
**About > Reset all settings**. For bugs, click **Open log folder** and attach `log.txt` to an
[issue](https://github.com/Saif-Alkatheeri/MicSwitch/issues).

**Portable mode?**
Put an empty file called `portable.txt` next to `MicSwitch.exe`. Settings are then saved next to the exe.
</details>

<details>
<summary><b>Build from source</b></summary>

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
git clone https://github.com/Saif-Alkatheeri/MicSwitch.git
cd MicSwitch
dotnet test
dotnet publish src/MicSwitch/MicSwitch.csproj -c Release -r win-x64 -p:PublishSingleFile=true -o dist
```

- Installer: install [Inno Setup 6](https://jrsoftware.org/isinfo.php), then `ISCC.exe /DMyAppVersion=1.2.0 installer\MicSwitch.iss`
- Screenshots: `dist\MicSwitch.exe --export-screenshots docs\screenshots`
- Release: change `<Version>` in `Directory.Build.props`, add notes to `CHANGELOG.md`, push a tag like `v1.2.0`. GitHub Actions does the rest.

```
src/MicSwitch/          The app (App, MainWindow, OverlayWindow, Services/)
tests/MicSwitch.Tests/  Unit tests (xUnit)
installer/              Inno Setup script
.github/workflows/      Build, test and release
```
</details>

## License

[MIT](LICENSE). Uses [NAudio](https://github.com/naudio/NAudio) (MIT). See [CHANGELOG](CHANGELOG.md) for what's new.
