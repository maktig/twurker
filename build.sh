#!/bin/bash
# Build "Twurker.app" from source.
#   bash build.sh            -> build/Twurker.app
#   bash build.sh --install  -> also copy to /Applications and launch it
set -euo pipefail
cd "$(dirname "$0")"

APP_NAME="Twurker"
APP="build/$APP_NAME.app"

swift build -c release
BIN="$(swift build -c release --show-bin-path)/Twurker"

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN" "$APP/Contents/MacOS/Twurker"
cp Resources/Info.plist "$APP/Contents/Info.plist"
cp Resources/AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"
# Ad-hoc signature: enough to run locally and register as a login item.
codesign --force --sign - "$APP"
echo "Built $APP"

if [ "${1:-}" = "--install" ]; then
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
