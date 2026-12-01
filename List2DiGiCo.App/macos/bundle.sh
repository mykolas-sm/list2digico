#!/bin/sh
# Builds List2DiGiCo.app (and a .zip of it) for one macOS architecture.
#   Usage: macos/bundle.sh [osx-arm64|osx-x64|universal]
# Run from List2DiGiCo.App/. Publishing works on any OS; codesign, lipo and ditto only run on a Mac
# (Apple Silicon refuses unsigned code, so build the final .app on a Mac or sign it there).
set -eu
RID="${1:-osx-arm64}"
HERE="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$HERE/List2DiGiCo.App.csproj" | head -1)"

publish() {
  dotnet publish "$HERE/List2DiGiCo.App.csproj" -c Release -r "$1" -p:UseAppHost=true -o "$HERE/bin/publish/$1"
}

if [ "$RID" = "universal" ]; then
  publish osx-arm64; publish osx-x64
  PUB="$HERE/bin/publish/osx-universal"
  rm -rf "$PUB"; cp -R "$HERE/bin/publish/osx-arm64" "$PUB"
  # one binary per native file, both architectures inside
  for f in $(cd "$HERE/bin/publish/osx-arm64" && find . -type f \( -name '*.dylib' -o -name 'List2DiGiCo' \)); do
    lipo -create "$HERE/bin/publish/osx-arm64/$f" "$HERE/bin/publish/osx-x64/$f" -output "$PUB/$f"
  done
else
  publish "$RID"
  PUB="$HERE/bin/publish/$RID"
fi

APP="$HERE/bin/app/$RID/List2DiGiCo.app"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$PUB/." "$APP/Contents/MacOS/"
sed "s/__VERSION__/$VERSION/g" "$HERE/macos/Info.plist" > "$APP/Contents/Info.plist"
cp "$HERE/macos/List2DiGiCo.icns" "$APP/Contents/Resources/"
chmod +x "$APP/Contents/MacOS/List2DiGiCo"

if command -v codesign >/dev/null 2>&1; then
  # ad-hoc signature: enough to run on your own Macs. For other people's Macs sign with a Developer ID and notarize:
  #   codesign --force --deep --options runtime --entitlements macos/entitlements.plist --sign "Developer ID Application: ..." List2DiGiCo.app
  #   xcrun notarytool submit List2DiGiCo.zip --keychain-profile <profile> --wait && xcrun stapler staple List2DiGiCo.app
  codesign --force --deep --entitlements "$HERE/macos/entitlements.plist" --sign - "$APP"
  ditto -c -k --keepParent "$APP" "$HERE/bin/app/$RID/List2DiGiCo-$VERSION-$RID.zip"
  echo "ad-hoc signed, zipped"
else
  echo "codesign not available (not on a Mac). On the Mac: codesign --force --deep --sign - List2DiGiCo.app"
fi
echo "built $APP ($VERSION)"
