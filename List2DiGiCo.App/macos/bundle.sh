#!/bin/sh
# Builds List2DiGiCo.app (and a .zip of it) for Apple Silicon, Intel, or both.
#   Usage: macos/bundle.sh [osx-arm64|osx-x64|both]
#   Zips: bin/app/<rid>/List2DiGiCo-<version>-mac-apple-silicon.zip / -mac-intel.zip
# Run from List2DiGiCo.App/. Publishing works on any OS; codesign and ditto only run on a Mac
# (Apple Silicon refuses unsigned code, so build the final .app on a Mac or sign it there).
# There is no universal (one-app-for-both) build: .NET's framework files (System.Private.CoreLib and others) are
# compiled for one CPU, so joining only the native libraries gives an app that can't start on the other one.
set -eu
RID="${1:-osx-arm64}"
HERE="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$HERE/List2DiGiCo.App.csproj" | head -1)"

if [ "$RID" = "both" ]; then sh "$0" osx-arm64; sh "$0" osx-x64; exit 0; fi
case "$RID" in
  osx-arm64) LABEL=apple-silicon ;;
  osx-x64)   LABEL=intel ;;
  *) echo "usage: macos/bundle.sh [osx-arm64|osx-x64|both]" >&2; exit 2 ;;
esac

PUB="$HERE/bin/publish/$RID"
rm -rf "$PUB"
dotnet publish "$HERE/List2DiGiCo.App.csproj" -c Release -r "$RID" -p:UseAppHost=true -o "$PUB"

APP="$HERE/bin/app/$RID/List2DiGiCo.app"
rm -rf "$HERE/bin/app/$RID"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$PUB/." "$APP/Contents/MacOS/"
sed "s/__VERSION__/$VERSION/g" "$HERE/macos/Info.plist" > "$APP/Contents/Info.plist"
cp "$HERE/macos/List2DiGiCo.icns" "$APP/Contents/Resources/"
chmod +x "$APP/Contents/MacOS/List2DiGiCo"

if command -v codesign >/dev/null 2>&1; then
  # ad-hoc signature: enough to run on your own Macs. For other people's Macs sign with a Developer ID and notarize:
  #   codesign --force --deep --options runtime --entitlements macos/entitlements.plist --sign "Developer ID Application: ..." List2DiGiCo.app
  #   xcrun notarytool submit List2DiGiCo.zip --keychain-profile <profile> --wait && xcrun stapler staple List2DiGiCo.app
  xattr -cr "$APP"   # stray Finder / quarantine attributes would end up in the signature
  codesign --force --deep --entitlements "$HERE/macos/entitlements.plist" --sign - "$APP"
  codesign --verify --deep --strict "$APP"
  ditto -c -k --keepParent "$APP" "$HERE/bin/app/$RID/List2DiGiCo-$VERSION-mac-$LABEL.zip"
  echo "ad-hoc signed, zipped"
else
  echo "codesign not available (not on a Mac). On the Mac: codesign --force --deep --sign - List2DiGiCo.app"
fi
echo "built $APP ($VERSION, $LABEL)"
