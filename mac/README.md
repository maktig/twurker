<p align="center">
  <img src="../docs/icon.png" width="128" alt="Twurker icon">
</p>

# Twurker for macOS

Twurker (short for Twitch lurker) supports your favorite Twitch streamers: it checks whether they're
live, opens their stream automatically, and closes it when the stream ends.

Twurker is not affiliated with or endorsed by Twitch.

A native macOS menu bar app that watches your Twitch streamers. The list starts empty, so
add yours in Settings. When one goes live, it opens the stream as a tab in the Twurker window and lets it play.
It never chats. When the stream ends, it closes that tab and goes back to waiting.

## Using it

- **Menu bar icon (speech bubble with an eye):** filled means polling is on. Outline means it's off.
- **Left-click** the icon to turn polling on or off.
- **Right-click** (or Control/Option-click) opens the menu, which has:
  - each streamer's status (click one to open their stream tab yourself)
  - Turn Polling On/Off and Check Now
  - **Mute All Streams / Unmute All Streams** (⌥⇧⌘M) while any stream is open
  - **Watch Time This Week**: how long each streamer's tab has been open since the week began
  - **Settings…**, **About Twurker** (version, a link to the release notes, and credits) and **Quit Twurker**
- **Settings:**
  - streamers list: add by name or twitch.tv link, remove with ⊖. The sliders button next to a streamer sets their own:
    - **Open automatically when live** (on by default). Turn it off to only get the notification.
    - **Sound**: use the default, always start muted, or always start with sound.
    - **Quality**: use the default, or Auto, 1080p, 720p or 480p.
  - **Sign In…** to Twitch, so you're counted as a logged-in viewer
  - **Polling frequency**: 5, 10, 15 or 30 minutes, or 1 hour. Each check gets ±10% random jitter, capped at ±5 minutes.
  - **Start at login** (on by default)
  - **Activate on launch** (on by default)
  - **Notify when a streamer goes live** (on by default): a macOS notification with a **Watch** button that opens the stream.
  - **Stream quality**: Auto (default), 1080p, 720p or 480p. New tabs start at this quality.
  - **Switch to Auto when I view a tab** (on by default): a tab stays at the quality above until you click into it, then switches to Auto. Handy with 480p for lurking.
  - **Mute new streams** (off by default): new tabs start muted.
  - **Start stream windows minimized** (off by default): a stream opened automatically plays for about 3 seconds so it can start, then the window goes back to the Dock (or, if the window is already on screen, back to the tab you were watching). Opening a stream from the menu always shows it.

## How it behaves

- **Live check:** it fetches each channel page and reads Twitch's structured `isLiveBroadcast` flag (schema.org JSON-LD), not the visible "offline" text. Twitch can keep that flag on for about 20 minutes after a stream ends, so a "live" result is confirmed with the stream's preview image. A failed check changes nothing and is retried within 5 minutes.
- **Tabs:** every live stream opens as a tab in one Twurker window.
  - Each tab has a speaker button: click it to mute or unmute that stream only. The same button sits at the right of the title bar for the tab you're looking at, and **⇧⌘M** toggles it too.
  - Drag a tab out of the tab bar to give that stream its own window, or drag it onto another window's tab bar to put it back. Right-click a tab for **Move Tab to New Window**.
  - When streams are spread over several windows, the menu bar menu shows **Merge Stream Windows** to gather them into one.
  - ⌃Tab / ⌃⇧Tab (or ⇧⌘] / ⇧⌘[) switch tabs, ⌘W closes the current tab, ⌥⇧⌘M mutes or unmutes every tab.
- **While a stream is live**, it re-checks every minute. The tab closes after two offline checks in a row (about a minute or two after the stream ends), so a brief blip won't close it.
- **Mature-content gate:** if Twitch shows its "Start Watching" prompt, the app clicks that button for you. It clicks nothing else.
- **If you close a stream tab yourself**, it stays closed until that streamer's next stream.
- **Turning polling off** also closes any stream tabs it opened.
- **Sleep:** while a stream is open, the Mac won't idle-sleep. If the lid is closed, nothing runs. The next check happens right after the Mac wakes.
- **One copy only:** launching a second copy quits it immediately.
- **Sign-in storage:** your sign-in lives in the app's own WebKit cookie store, which the stream windows share. The app never sees or stores your password.

## Download

Get the latest **Twurker .dmg** (or .zip) from the [Releases page](https://github.com/maktig/twurker/releases/latest).
What changed in each version: [release notes](docs/changelog.html) (also linked from **About Twurker**).
Open the .dmg and drag **Twurker** into Applications. It needs macOS 13 or later and runs on Apple Silicon and Intel Macs.

### Opening an unsigned app

Twurker isn't notarized by Apple, so macOS blocks it the first time you open it. To allow it once:

1. Open Twurker from Applications. When macOS says it can't be opened, click **Done** (or **OK**).
2. Open **System Settings → Privacy & Security**, scroll down, and click **Open Anyway** next to the Twurker message. Confirm with your password.

On macOS 14 or earlier you can instead right-click (or Control-click) Twurker in Applications and choose **Open**.

Or remove the download quarantine flag in Terminal:

```bash
xattr -dr com.apple.quarantine /Applications/Twurker.app
```

After that it opens normally.

## Build & install

You need the Xcode command line tools (`xcode-select --install`) or Xcode, and macOS 13 or later.

```bash
git clone https://github.com/maktig/twurker.git
cd twurker/mac
bash build.sh --install     # builds, copies to /Applications, launches
```

The app icon is drawn by a script. To regenerate `Resources/AppIcon.icns`:

```bash
swift scripts/make_icon.swift
```

The first launch registers the app as a login item. You'll see it in System Settings → General → Login Items.

### Releasing

Bump `CFBundleShortVersionString` and `CFBundleVersion` in `Resources/Info.plist`, commit to `main`, then:

```bash
bash release.sh             # builds a universal app, makes the .zip and .dmg, tags and publishes
bash release.sh --dry-run   # packages into build/release/ without tagging or publishing
```

It needs the GitHub CLI (`gh`) signed in.

### Tests

```bash
swift test      # needs full Xcode (XCTest)
```

## Uninstall

Quit from the menu, delete `/Applications/Twurker.app`, and remove it from Login Items if
it's still listed. To also forget settings and your sign-in:

```bash
defaults delete com.maktig.Twurker
rm -rf ~/Library/WebKit/com.maktig.Twurker ~/Library/Caches/com.maktig.Twurker
```
