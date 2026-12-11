#!/bin/bash
# Build "Twurker.app" from source.
#   bash build.sh            -> build/Twurker.app
#   bash build.sh --install  -> also copy to /Applications and launch it
#   bash build.sh --universal -> one binary for Apple Silicon and Intel (used by release.sh)
set -euo pipefail
cd "$(dirname "$0")"

APP_NAME="Twurker"
APP="build/$APP_NAME.app"
INSTALL=0
UNIVERSAL=0
for arg in "$@"; do
  case "$arg" in
    --install) INSTALL=1 ;;
    --universal) UNIVERSAL=1 ;;
    *) echo "Unknown option: $arg" >&2; exit 1 ;;
  esac
done

if [ "$UNIVERSAL" = 1 ]; then
  # Build each architecture in its own folder, then join them with lipo.
  SLICES=()
  for ARCH in arm64 x86_64; do
    TRIPLE="$ARCH-apple-macosx13.0"
    SCRATCH=".build/release-$ARCH"
    swift build -c release --triple "$TRIPLE" --scratch-path "$SCRATCH"
    SLICES+=("$(swift build -c release --triple "$TRIPLE" --scratch-path "$SCRATCH" --show-bin-path)/Twurker")
  done
  BIN="build/Twurker-universal"
  mkdir -p build
  lipo -create -output "$BIN" "${SLICES[@]}"
else
  swift build -c release
  BIN="$(swift build -c release --show-bin-path)/Twurker"
fi

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN" "$APP/Contents/MacOS/Twurker"
cp Resources/Info.plist "$APP/Contents/Info.plist"
cp Resources/AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"
cp docs/changelog.html "$APP/Contents/Resources/changelog.html"
cp ../shared/strings.json "$APP/Contents/Resources/strings.json"  # labels shared with the Windows app
# Ad-hoc signature: enough to run locally and register as a login item.
codesign --force --sign - "$APP"
echo "Built $APP"

if [ "$INSTALL" = 1 ]; then
  # Quit the running copy.
  # Only ask if it's running: AppleScript shows an app picker for apps it can't find.
  if pgrep -x Twurker >/dev/null; then
    osascript -e 'quit app "Twurker"' 2>/dev/null || true
    sleep 1
    pkill -x Twurker 2>/dev/null || true
  fi
  sleep 1
  rm -rf "/Applications/Twurker.app"
  cp -R "$APP" "/Applications/"
  open "/Applications/$APP_NAME.app"
  echo "Installed to /Applications and launched. Look for the speech bubble icon in the menu bar."
fi
