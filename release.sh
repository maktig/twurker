#!/bin/bash
# Publish one Twurker release on GitHub with both the macOS and the Windows downloads.
#   bash release.sh             -> build the Mac app, fetch the Windows zips, tag v<version>, publish
#   bash release.sh --dry-run   -> build and package only (files land in build/release/)
#
# Before releasing:
#   1. Set the same version in mac/Resources/Info.plist (CFBundleShortVersionString, and bump
#      CFBundleVersion) and in windows/Directory.Build.props (<Version>).
#   2. Write docs/whats-new.md for this version (its first line is "### What's new in <version>").
#   3. Commit to main and push. The push runs the "Windows" workflow, which builds the Windows zips.
# Needs: Xcode command line tools, and the GitHub CLI (gh) signed in.
set -euo pipefail
cd "$(dirname "$0")"

DRY_RUN=0
for arg in "$@"; do
  case "$arg" in
    --dry-run) DRY_RUN=1 ;;
    *) echo "Unknown option: $arg" >&2; exit 1 ;;
  esac
done

VERSION="$(/usr/libexec/PlistBuddy -c 'Print CFBundleShortVersionString' mac/Resources/Info.plist)"
WIN_VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' windows/Directory.Build.props)"
TAG="v$VERSION"
OUT="build/release"
MAC_DMG="Twurker-$VERSION-macos.dmg"
MAC_ZIP="Twurker-$VERSION-macos.zip"
WIN_X64="Twurker-$VERSION-windows-x64.zip"
WIN_ARM="Twurker-$VERSION-windows-arm64.zip"
WHATS_NEW="docs/whats-new.md"

fail() { echo "$*" >&2; exit 1; }

[ "$VERSION" = "$WIN_VERSION" ] || fail "Versions differ: macOS $VERSION, Windows $WIN_VERSION. Set both to the same version."
head -1 "$WHATS_NEW" | grep -qF "$VERSION" || fail "$WHATS_NEW isn't about $VERSION yet. Update it first."

if [ "$DRY_RUN" = 0 ]; then
  command -v gh >/dev/null || fail "Install the GitHub CLI (gh) first."
  gh auth status >/dev/null 2>&1 || fail "Sign in with 'gh auth login' first."
  [ "$(git rev-parse --abbrev-ref HEAD)" = "main" ] || fail "Release from main."
  [ -z "$(git status --porcelain)" ] || fail "Commit or stash your changes first."
  git fetch --quiet origin main --tags
  [ "$(git rev-parse HEAD)" = "$(git rev-parse origin/main)" ] || fail "Local main differs from origin/main. Push or pull first."
  if git rev-parse -q --verify "refs/tags/$TAG" >/dev/null; then
    fail "Tag $TAG already exists. Bump the version first."
  fi
fi

echo "==> Checking the labels shared by both apps"
bash shared/check-strings.sh || fail "Fix shared/strings.json first."

rm -rf "$OUT"
mkdir -p "$OUT"

echo "==> Building Twurker $VERSION for macOS (Apple Silicon + Intel)"
bash mac/build.sh --universal
APP="mac/build/Twurker.app"

echo "==> Packaging the Mac app"
# Zip: ditto keeps the bundle's permissions and signature intact.
ditto -c -k --keepParent "$APP" "$OUT/$MAC_ZIP"
# Disk image: the app plus an Applications shortcut to drag it onto.
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
cp -R "$APP" "$STAGE/"
ln -s /Applications "$STAGE/Applications"
hdiutil create -quiet -volname "Twurker $VERSION" -srcfolder "$STAGE" -ov -format UDZO "$OUT/$MAC_DMG"

echo "==> Fetching the Windows zips from the Windows workflow"
HEAD_SHA="$(git rev-parse HEAD)"
RUN_ID="$(gh run list --workflow windows.yml --commit "$HEAD_SHA" --limit 1 --json databaseId -q '.[0].databaseId' 2>/dev/null || true)"
[ "$RUN_ID" = "null" ] && RUN_ID=""
if [ -n "$RUN_ID" ]; then
  # Wait for it if it's still running; stop if it failed.
  gh run watch "$RUN_ID" --exit-status --interval 20 >/dev/null || fail "The Windows workflow run $RUN_ID failed. See: gh run view $RUN_ID --log-failed"
  WIN_DIR="$(mktemp -d)"
  gh run download "$RUN_ID" -n Twurker-windows -D "$WIN_DIR"
  for f in "$WIN_X64" "$WIN_ARM"; do
    [ -f "$WIN_DIR/$f" ] || fail "The Windows workflow didn't produce $f."
    mv "$WIN_DIR/$f" "$OUT/"
  done
  rm -rf "$WIN_DIR"
elif [ "$DRY_RUN" = 1 ]; then
  echo "No Windows workflow run for $HEAD_SHA yet (it runs when main is pushed). Dry run continues without the Windows zips."
else
  fail "No Windows workflow run for $HEAD_SHA. Push main and let the Windows workflow run first."
fi

ASSETS=()
for f in "$MAC_DMG" "$MAC_ZIP" "$WIN_X64" "$WIN_ARM"; do
  [ -f "$OUT/$f" ] && ASSETS+=("$f")
done
(cd "$OUT" && shasum -a 256 "${ASSETS[@]}" > SHA256SUMS.txt)
cat "$OUT/SHA256SUMS.txt"

NOTES="$OUT/notes.md"
cat "$WHATS_NEW" > "$NOTES"
cat >> "$NOTES" <<EOF

## Downloads

### macOS

**$MAC_DMG** (or **$MAC_ZIP**): open it and drag **Twurker** into Applications. Runs on macOS 13 or later, on Apple Silicon and Intel Macs.

Twurker isn't notarized by Apple, so macOS blocks it the first time you open it:

1. Open Twurker from Applications. macOS says it can't be opened. Click **Done** (or **OK**).
2. Open **System Settings → Privacy & Security**, scroll down, and click **Open Anyway** next to the Twurker message. Confirm with your password.

On macOS 14 or earlier you can instead right-click (or Control-click) Twurker and choose **Open**.

Or, in Terminal: \`xattr -dr com.apple.quarantine /Applications/Twurker.app\`

### Windows

**$WIN_X64** for most PCs, or **$WIN_ARM** for ARM PCs (for example Snapdragon laptops). Unzip it, put **Twurker.exe** somewhere permanent (for example \`%LOCALAPPDATA%\\Programs\\Twurker\`), and run it. Needs Windows 10 (1809 or later) or Windows 11, plus the Microsoft Edge WebView2 Runtime, which Windows 11 and up-to-date Windows 10 already have.

Twurker isn't code-signed, so Windows SmartScreen may say "Windows protected your PC" the first time. Click **More info**, then **Run anyway**.

Full release notes: [macOS](https://github.com/maktig/twurker/blob/main/mac/docs/changelog.html) · [Windows](https://github.com/maktig/twurker/blob/main/windows/docs/changelog.html)

SHA-256:
\`\`\`
$(cat "$OUT/SHA256SUMS.txt")
\`\`\`
EOF

if [ "$DRY_RUN" = 1 ]; then
  echo "Dry run: packages and notes are in $OUT. Nothing was tagged or published."
  exit 0
fi

echo "==> Tagging $TAG"
git tag -a "$TAG" -m "Twurker $VERSION"
git push origin "$TAG"

echo "==> Publishing the GitHub release"
gh release create "$TAG" "$OUT/$MAC_DMG" "$OUT/$MAC_ZIP" "$OUT/$WIN_X64" "$OUT/$WIN_ARM" "$OUT/SHA256SUMS.txt" \
  --title "Twurker $VERSION" --notes-file "$NOTES" --verify-tag --latest
echo "Released $TAG: https://github.com/maktig/twurker/releases/tag/$TAG"
