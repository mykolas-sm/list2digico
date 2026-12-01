#!/bin/sh
# Builds Rider2Q3.app for one macOS architecture.  Usage: macos/bundle.sh [osx-arm64|osx-x64]
# Run from Rider2Q3.Mac/. Publishing works on any OS; codesign (needed on Apple Silicon) only runs on a Mac.
set -eu
RID="${1:-osx-arm64}"
HERE="$(cd "$(dirname "$0")/.." && pwd)"
PUB="$HERE/bin/publish/$RID"
APP="$HERE/bin/app/$RID/Rider2Q3.app"

dotnet publish "$HERE/Rider2Q3.Mac.csproj" -c Release -r "$RID" --self-contained true \
  -p:PublishSingleFile=false -p:UseAppHost=true -o "$PUB"

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$PUB/." "$APP/Contents/MacOS/"
cp "$HERE/macos/Info.plist" "$APP/Contents/Info.plist"
chmod +x "$APP/Contents/MacOS/Rider2Q3"

if command -v codesign >/dev/null 2>&1; then
  codesign --force --deep --sign - "$APP"     # ad-hoc signature; Apple Silicon refuses to run unsigned code
  echo "ad-hoc signed"
else
  echo "codesign not available (not on a Mac): sign on the Mac with: codesign --force --deep --sign - Rider2Q3.app"
fi
echo "built $APP"
