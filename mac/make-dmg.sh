#!/usr/bin/env bash
# ---------------------------------------------------------------------------
# Makes the disk image a release ships: mac/build/Ollo.app (built by mac/build.sh) and an Applications link to
# drag it onto, read-only and compressed (UDZO), named for the app's version.
#   bash mac/make-dmg.sh   → mac/build/Ollo-<version>.dmg
# With MAC_SIGN_IDENTITY set (not "-"), the image is signed too, ready for notarization.
# ---------------------------------------------------------------------------
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
OUT="$HERE/build"
APP="$OUT/Ollo.app"
IDENTITY="${MAC_SIGN_IDENTITY:--}"

fail() { echo "make-dmg.sh: $*" >&2; exit 1; }
[ $# -eq 0 ] || fail "takes no arguments: it packs mac/build/Ollo.app"
[ -d "$APP" ] || fail "no mac/build/Ollo.app: run mac/build.sh first"
codesign --verify --strict --deep "$APP" || fail "mac/build/Ollo.app isn't validly signed: build it again"
VERSION=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$APP/Contents/Info.plist")
DMG="$OUT/Ollo-$VERSION.dmg"

STAGE=$(mktemp -d)
trap 'rm -rf "$STAGE"' EXIT
ditto "$APP" "$STAGE/Ollo.app" # keeps the framework's symlinks, which its signature covers
ln -s /Applications "$STAGE/Applications"
rm -f "$DMG"
hdiutil create -quiet -volname "Ollo $VERSION" -srcfolder "$STAGE" -fs HFS+ -format UDZO -imagekey zlib-level=9 "$DMG"
[ "$IDENTITY" = "-" ] || codesign --force --sign "$IDENTITY" --timestamp "$DMG"
hdiutil verify -quiet "$DMG"
echo "made $DMG"
