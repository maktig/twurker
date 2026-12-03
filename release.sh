#!/bin/bash
# Build, package and publish a Twurker release on GitHub.
#   bash release.sh             -> build, package, tag v<version>, push the tag, publish the release
#   bash release.sh --dry-run   -> build and package only (files land in build/release/)
#
# The version comes from CFBundleShortVersionString in Resources/Info.plist,
# so bump it there (and CFBundleVersion) and commit before releasing.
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

VERSION="$(/usr/libexec/PlistBuddy -c 'Print CFBundleShortVersionString' Resources/Info.plist)"
TAG="v$VERSION"
OUT="build/release"
ZIP="Twurker-$VERSION.zip"
DMG="Twurker-$VERSION.dmg"

if [ "$DRY_RUN" = 0 ]; then
  command -v gh >/dev/null || { echo "Install the GitHub CLI (gh) first." >&2; exit 1; }
  gh auth status >/dev/null 2>&1 || { echo "Sign in with 'gh auth login' first." >&2; exit 1; }
  [ "$(git rev-parse --abbrev-ref HEAD)" = "main" ] || { echo "Release from main." >&2; exit 1; }
  [ -z "$(git status --porcelain)" ] || { echo "Commit or stash your changes first." >&2; exit 1; }
  git fetch --quiet origin main --tags
  [ "$(git rev-parse HEAD)" = "$(git rev-parse origin/main)" ] || { echo "Local main differs from origin/main. Push or pull first." >&2; exit 1; }
  if git rev-parse -q --verify "refs/tags/$TAG" >/dev/null; then
    echo "Tag $TAG already exists. Bump the version in Resources/Info.plist." >&2; exit 1
  fi
fi

echo "==> Building Twurker $VERSION (Apple Silicon + Intel)"
bash build.sh --universal

echo "==> Packaging"
rm -rf "$OUT"
mkdir -p "$OUT"

# Zip: ditto keeps the bundle's permissions and signature intact.
ditto -c -k --keepParent build/Twurker.app "$OUT/$ZIP"

# Disk image: the app plus an Applications shortcut to drag it onto.
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
cp -R build/Twurker.app "$STAGE/"
ln -s /Applications "$STAGE/Applications"
hdiutil create -quiet -volname "Twurker $VERSION" -srcfolder "$STAGE" -ov -format UDZO "$OUT/$DMG"

(cd "$OUT" && shasum -a 256 "$ZIP" "$DMG" > SHA256SUMS.txt)
cat "$OUT/SHA256SUMS.txt"

if [ "$DRY_RUN" = 1 ]; then
  echo "Dry run: packages are in $OUT. Nothing was tagged or published."
  exit 0
fi

NOTES="$OUT/notes.md"
cat > "$NOTES" <<EOF
Download **$DMG** (or **$ZIP**), then drag **Twurker** into Applications. Runs on macOS 13 or later, on Apple Silicon and Intel Macs.

Twurker isn't notarized by Apple, so macOS blocks it the first time you open it:

1. Open Twurker from Applications. macOS says it can't be opened. Click **Done** (or **OK**).
2. Open **System Settings → Privacy & Security**, scroll down, and click **Open Anyway** next to the Twurker message. Confirm with your password.

On macOS 14 or earlier you can instead right-click (or Control-click) Twurker and choose **Open**.

Or, in Terminal: \`xattr -dr com.apple.quarantine /Applications/Twurker.app\`

SHA-256:
\`\`\`
$(cat "$OUT/SHA256SUMS.txt")
\`\`\`
EOF

echo "==> Tagging $TAG"
git tag -a "$TAG" -m "Twurker $VERSION"
git push origin "$TAG"

echo "==> Publishing the GitHub release"
gh release create "$TAG" "$OUT/$DMG" "$OUT/$ZIP" "$OUT/SHA256SUMS.txt" \
  --title "Twurker $VERSION" --notes-file "$NOTES" --verify-tag
echo "Released $TAG"
