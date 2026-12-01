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
# What "This Mac" mode needs: the pins for the speech tools it downloads (the image's models.sha256 and the macOS
# tools'), the sync script it runs, and the server (mac/build-server.sh, built in Docker).
cp "$ROOT/ops/docker/models.sha256" "$HERE/Resources/stt-macos.sha256" "$APP/Contents/Resources/"
cp "$ROOT/ops/mac/ollo-sync.sh" "$APP/Contents/Resources/ollo-sync.sh"
if [ -x "$OUT/server/Ollo" ]; then
    cp -R "$OUT/server" "$APP/Contents/Resources/server"
    # Every Mach-O in it is signed before the app is (ad hoc; the .NET runtime JITs, so not with the hardened runtime).
    find "$APP/Contents/Resources/server" -type f \( -name '*.dylib' -o -name Ollo -o -name createdump \) -print0 |
        xargs -0 codesign --force --sign - --timestamp=none
else
    echo "note: no mac/build/server, so this app can only connect to a server. Run mac/build-server.sh first." >&2
fi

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
    osascript -e 'tell application id "net.traxsharp.ollo" to quit' >/dev/null 2>&1 || true
    rm -rf /Applications/Ollo.app
    cp -R "$APP" /Applications/Ollo.app
    open /Applications/Ollo.app
    echo "installed /Applications/Ollo.app"
fi
