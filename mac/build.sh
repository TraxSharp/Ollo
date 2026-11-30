#!/usr/bin/env bash
# ---------------------------------------------------------------------------
# Builds Ollo.app: the page in a window of its own, plus a menu bar item (mac/Sources/Ollo).
#   bash mac/build.sh            → mac/build/Ollo.app
#   bash mac/build.sh --install  → also copies it to /Applications (quitting a running copy first) and opens it
# Needs only the Xcode command line tools. Signed ad hoc, with the hardened runtime: fine on this Mac; giving it to
# someone else without a Gatekeeper warning needs a Developer ID and notarization.
# ---------------------------------------------------------------------------
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
ROOT=$(cd "$HERE/.." && pwd)
OUT="$HERE/build"
APP="$OUT/Ollo.app"

swift build --package-path "$HERE" -c release --arch arm64
BIN=$(swift build --package-path "$HERE" -c release --arch arm64 --show-bin-path)/Ollo

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN" "$APP/Contents/MacOS/Ollo"
cp "$HERE/Resources/Info.plist" "$APP/Contents/Info.plist"
cp "$HERE/Resources/MenuBar.svg" "$APP/Contents/Resources/MenuBar.svg"

# The app icon, from the brand's SVG, drawn inset to the macOS icon grid, then made into an iconset.
WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT
swift "$HERE/Resources/render-icon.swift" "$ROOT/.github/brand/icon.svg" "$WORK/full.png"
mkdir "$WORK/Ollo.iconset"
for size in 16 32 128 256 512; do
    sips -z $size $size "$WORK/full.png" --out "$WORK/Ollo.iconset/icon_${size}x${size}.png" >/dev/null
    sips -z $((size * 2)) $((size * 2)) "$WORK/full.png" --out "$WORK/Ollo.iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$WORK/Ollo.iconset" -o "$APP/Contents/Resources/Ollo.icns"

codesign --force --sign - --options runtime --entitlements "$HERE/Resources/Ollo.entitlements" "$APP"
codesign --verify --strict "$APP"
echo "built $APP"

if [ "${1:-}" = "--install" ]; then
    osascript -e 'tell application id "net.ollo.app" to quit' >/dev/null 2>&1 || true
    rm -rf /Applications/Ollo.app
    cp -R "$APP" /Applications/Ollo.app
    open /Applications/Ollo.app
    echo "installed /Applications/Ollo.app"
fi
