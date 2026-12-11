<p align="center">
  <img src="docs/icon.png" width="128" alt="Twurker icon">
</p>

# Twurker

Twurker (short for Twitch lurker) supports your favorite Twitch streamers: it checks whether they're
live, opens their stream automatically, and closes it when the stream ends. It never chats.

Twurker is not affiliated with or endorsed by Twitch.

| | Where it lives | Read more |
|---|---|---|
| **macOS** 13 or later (Apple Silicon and Intel) | the menu bar | [mac/README.md](mac/README.md) · [release notes](mac/docs/changelog.html) |
| **Windows** 10 (1809+) or 11 (x64 and ARM64) | the system tray | [windows/README.md](windows/README.md) · [release notes](windows/docs/changelog.html) |

Both share one version number. Each release on the [Releases page](https://github.com/maktig/twurker/releases/latest) has the macOS download (**Twurker-<version>-macos.dmg** or **.zip**) and the Windows downloads (**Twurker-<version>-windows-x64.zip** or **-arm64.zip**).

## What it does

- Add your streamers in Settings. When one goes live, their stream opens as a tab in the Twurker window and plays; when the stream ends, the tab closes.
- Every stream is a tab with its own mute button, up to 5 tabs in a window; the 6th live stream opens a new window. Drag a tab out to give it its own window.
- Optional live notifications with a **Watch** button, a starting stream quality (Auto, 1080p, 720p or 480p), mute new streams, and per-streamer settings.
- Sign in to Twitch inside the app so you're counted as a logged-in viewer. Your password is never stored by Twurker.
- Watch time this week for each streamer.

## Screenshots

### macOS

<p align="center">
  <img src="docs/screenshots/mac-overview.png" width="820" alt="Twurker on macOS: the menu bar menu, Settings, and the stream window with a tab for each live streamer">
</p>

### Windows

<!-- Windows screenshots: docs/screenshots/windows-stream-window.png, windows-menu.png and windows-settings.png -->
_Coming soon._

## Repository layout

- `mac/`: the macOS app (Swift, AppKit + WebKit). Build with `bash mac/build.sh`.
- `windows/`: the Windows app (C#, .NET 8, WinForms + WebView2). Build with `windows/build.ps1`.
- `shared/strings.json`: the labels both apps show (Settings and the menu), so they always match. Run `bash shared/check-strings.sh` after editing it.
- `docs/icon.png`: the shared app icon. `docs/screenshots/`: the README screenshots.
- `release.sh`: publishes one release with both apps.

## Releasing

1. Set the same version in `mac/Resources/Info.plist` (`CFBundleShortVersionString`, and bump `CFBundleVersion`) and in `windows/Directory.Build.props` (`<Version>`).
2. Add the version to both changelogs (`mac/docs/changelog.html`, `windows/docs/changelog.html`) and write `docs/whats-new.md` for it.
3. Commit to `main` and push. The push runs the **Windows** workflow, which builds the Windows zips.
4. Run the release script on a Mac:

```bash
bash release.sh             # builds the Mac app, fetches the Windows zips, tags v<version>, publishes
bash release.sh --dry-run   # packages into build/release/ without tagging or publishing
```

It needs the Xcode command line tools and the GitHub CLI (`gh`) signed in.

## License

MIT. See [LICENSE](LICENSE).
