# Twurker for Windows

Twurker (short for Twitch lurker) supports your favorite Twitch streamers: it checks whether they're
live, opens their stream automatically, and closes it when the stream ends. This is the Windows
version: a system tray app with the same features and version number as Twurker for macOS.

Twurker is not affiliated with or endorsed by Twitch.

The streamer list starts empty, so add yours in Settings (it opens on first launch). When one goes
live, Twurker opens the stream as a tab in the Twurker window and lets it play. It never chats. When
the stream ends, it closes that tab and goes back to waiting.

## Using it

- **Tray icon (speech bubble with an eye):** in color means polling is on. Gray means it's off.
  Windows 11 may tuck it under the **^** arrow at first; drag it onto the taskbar to keep it in view.
- **Left-click** the icon to turn polling on or off.
- **Right-click** opens the menu, which has:
  - each streamer's status (click one to open their stream tab yourself)
  - **Mute All Streams / Unmute All Streams** while any stream is open
  - **Merge Stream Windows** when streams are spread over several windows
  - **Watch Time This Week**: how long each streamer's tab has been open since the week began
  - Turn Polling On/Off and Check Now
  - **Settings…**, **About Twurker** (version, a link to the release notes, and credits) and **Quit Twurker**
- **Settings:**
  - streamers list: add by name or twitch.tv link, remove with ✕. The gear button next to a streamer sets their own:
    - **Open automatically when live** (on by default). Turn it off to only get the notification.
    - **Sound**: use the default, always start muted, or always start with sound.
    - **Quality**: use the default, or Auto, 1080p, 720p or 480p.
  - **Sign In…** to Twitch, so you're counted as a logged-in viewer
  - **Polling frequency**: 5, 10, 15 or 30 minutes, or 1 hour. Each check gets ±10% random jitter, capped at ±5 minutes.
  - **Start at login** (on by default)
  - **Activate on launch** (on by default)
  - **Start stream windows minimized** (off by default): a stream opened automatically plays for about 3 seconds so it can start, then the window goes back to the taskbar (or, if the window is already on screen, back to the tab you were watching).
  - **Notify when a streamer goes live** (on by default): a Windows notification with a **Watch** button that opens the stream.
  - **Stream quality**: Auto (default), 1080p, 720p or 480p. New tabs start at this quality.
  - **Switch to Auto when I view a tab** (on by default): a tab stays at the quality above until you click into it, then switches to Auto.
  - **Mute new streams** (off by default): new tabs start muted.

## How it behaves

- **Live check:** it fetches each channel page and reads Twitch's structured `isLiveBroadcast` flag (schema.org JSON-LD), not the visible "offline" text. Twitch can keep that flag on for about 20 minutes after a stream ends, so a "live" result is confirmed with the stream's preview image. A failed check changes nothing and is retried within 5 minutes.
- **Tabs:** every live stream opens as a tab in a Twurker window, up to 5 tabs a window; the next one opens a new window.
  - Each tab has a speaker button: click it to mute or unmute that stream only. **Ctrl+Shift+M** toggles the current tab, **Ctrl+Alt+Shift+M** mutes or unmutes every tab.
  - Drag a tab off the tab bar to give that stream its own window, or onto another window's tab bar to move it there. Drag sideways to reorder. Right-click a tab for **Move Tab to New Window**.
  - **Ctrl+Tab** / **Ctrl+Shift+Tab** switch tabs. **Ctrl+W**, a middle-click or the tab's ✕ closes one.
- **While a stream is live**, it re-checks every minute. The tab closes after two offline checks in a row (about a minute or two after the stream ends), so a brief blip won't close it.
- **Mature-content gate:** if Twitch shows its "Start Watching" prompt, the app clicks that button for you. It clicks nothing else.
- **If you close a stream tab yourself**, it stays closed until that streamer's next stream.
- **Turning polling off** also closes any stream tabs it opened.
- **Sleep:** while a stream is open, the PC won't idle-sleep. The next check happens right after the PC wakes.
- **One copy only:** launching a second copy quits it immediately.
- **Sign-in storage:** your sign-in lives in Twurker's own WebView2 profile, which the stream tabs share. The app never sees or stores your password.

## Download

Get **Twurker-…-windows-x64.zip** (or **-arm64.zip** for ARM PCs) from the
[Releases page](https://github.com/maktig/twurker/releases/latest), unzip it, and run **Twurker.exe**.
Put it somewhere permanent first (for example `%LOCALAPPDATA%\Programs\Twurker`), because Start at
login remembers where it is. What changed in each version: [release notes](docs/changelog.html).

It needs Windows 10 (1809 or later) or Windows 11, and the Microsoft Edge WebView2 Runtime, which
Windows 11 and up-to-date Windows 10 already have. Twurker asks you to install it if it's missing.

### Opening an unsigned app

Twurker isn't code-signed, so the first time you run it Windows SmartScreen may say
"Windows protected your PC". Click **More info**, then **Run anyway**.

## Build

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```powershell
cd windows
dotnet test tests\Twurker.Core.Tests     # unit tests (these also run on macOS and Linux)
./build.ps1                              # dist\Twurker-<version>-windows-x64.zip and -arm64.zip
./build.ps1 -Runtime win-x64 -Run        # build and launch
```

Every push that touches `windows/` also builds and tests on GitHub Actions (the **Windows**
workflow); the zips are attached to each run as artifacts.

- `src/Twurker.Core`: live check, schedule, settings and per-streamer logic, with no Windows dependencies.
- `src/Twurker`: the tray app (WinForms + WebView2).
- `tests/Twurker.Core.Tests`: xUnit tests for the core.

The icon (`src/Twurker/Resources/Twurker.ico`) is made from the macOS app icon.

## Uninstall

Quit from the tray menu, turn off **Start at login** first if you want (or remove Twurker under
Settings → Apps → Startup), then delete Twurker.exe. To also forget settings and your sign-in,
delete `%APPDATA%\Twurker` and `%LOCALAPPDATA%\Twurker`.
