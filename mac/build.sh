#!/usr/bin/env bash
# ---------------------------------------------------------------------------
# Builds Ollo.app: the page in a window of its own, plus a menu bar item (mac/Sources/Ollo).
#   bash mac/build.sh            → mac/build/Ollo.app
#   bash mac/build.sh --install  → also copies it to /Applications (quitting a running copy first) and opens it
#   bash mac/build.sh --release --version 1.2.3 --build 45
#                                → the same app for a release: its version and build number stamped into the app's
#                                  Info.plist (never mac/Resources/Info.plist), and the server required.
# Needs only the Xcode command line tools. Signed with MAC_SIGN_IDENTITY (default "-": ad hoc, with the hardened
# runtime), which is fine on this Mac. With a Developer ID identity, every Mach-O inside is signed with the hardened
# runtime and a secure timestamp, ready for notarization (docs/releasing.md).
# ---------------------------------------------------------------------------
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
ROOT=$(cd "$HERE/.." && pwd)
OUT="$HERE/build"
APP="$OUT/Ollo.app"
IDENTITY="${MAC_SIGN_IDENTITY:--}"

fail() { echo "build.sh: $*" >&2; exit 1; }
INSTALL=0 RELEASE=0 VERSION="" BUILD=""
while [ $# -gt 0 ]; do
    case "$1" in
        --install) INSTALL=1 ;;
        --release) RELEASE=1 ;;
        --version) [ $# -ge 2 ] || fail "--version needs a version, such as 1.2.3"; VERSION="$2"; shift ;;
        --build) [ $# -ge 2 ] || fail "--build needs a build number, such as 45"; BUILD="$2"; shift ;;
        *) fail "unknown option $1 (options: --install, --release --version X.Y.Z --build N)" ;;
    esac
    shift
done
if [ "$RELEASE" = 1 ]; then
    [ -n "$VERSION" ] && [ -n "$BUILD" ] || fail "--release needs --version and --build"
    # Sparkle compares the build number (CFBundleVersion), so each release's must be larger than the last one's.
    [[ "$VERSION" =~ ^[0-9]+(\.[0-9]+){0,2}$ ]] || fail "--version must be like 1.2.3, not $VERSION"
    [[ "$BUILD" =~ ^[0-9]+$ ]] || fail "--build must be a whole number, not $BUILD"
    [ -x "$OUT/server/Ollo" ] || fail "no mac/build/server: a release needs the server. Run mac/build-server.sh first."
    [ -f "$ROOT/THIRD_PARTY_NOTICES.md" ] || fail "no THIRD_PARTY_NOTICES.md: a release must carry the notices of what it bundles. Run ops/licenses/notices.sh first."
elif [ -n "$VERSION$BUILD" ]; then
    fail "--version and --build go with --release"
fi

swift build --package-path "$HERE" -c release --arch arm64
BIN=$(swift build --package-path "$HERE" -c release --arch arm64 --show-bin-path)/Ollo

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN" "$APP/Contents/MacOS/Ollo"
cp "$HERE/Resources/Info.plist" "$APP/Contents/Info.plist"
cp "$HERE/Resources/MenuBar.svg" "$APP/Contents/Resources/MenuBar.svg"
if [ "$RELEASE" = 1 ]; then
    /usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $VERSION" -c "Set :CFBundleVersion $BUILD" "$APP/Contents/Info.plist"
fi
# What "This Mac" mode needs: the pins for the speech tools it downloads (the image's models.sha256 and the macOS
# tools'), the sync script it runs, and the server (mac/build-server.sh, built in Docker).
cp "$ROOT/ops/docker/models.sha256" "$HERE/Resources/stt-macos.sha256" "$APP/Contents/Resources/"
cp "$ROOT/ops/mac/ollo-sync.sh" "$APP/Contents/Resources/ollo-sync.sh"
# Ollo's license and the notices of everything it bundles, which must travel with every copy (Acknowledgements).
cp "$ROOT/LICENSE" "$APP/Contents/Resources/LICENSE"
if [ -f "$ROOT/THIRD_PARTY_NOTICES.md" ]; then
    cp "$ROOT/THIRD_PARTY_NOTICES.md" "$APP/Contents/Resources/THIRD_PARTY_NOTICES.md"
else
    echo "warning: no THIRD_PARTY_NOTICES.md (ops/licenses/notices.sh makes it), so this app doesn't carry them. Don't give it to anyone." >&2
fi

# Signs one Mach-O inside the app. Ad hoc as before; with an identity, with the hardened runtime and a timestamp.
sign() {
    if [ "$IDENTITY" = "-" ]; then
        codesign --force --sign - --timestamp=none "$@"
    else
        codesign --force --sign "$IDENTITY" --timestamp --options runtime "$@"
    fi
}

if [ -x "$OUT/server/Ollo" ]; then
    cp -R "$OUT/server" "$APP/Contents/Resources/server"
    # Only for crash dumps, which under the hardened runtime it couldn't take anyway.
    rm -f "$APP/Contents/Resources/server/createdump"
    # Every Mach-O in it (found by what it is, not by name) is signed before the app is: libraries first, then the
    # server itself, which .NET's JIT needs com.apple.security.cs.allow-jit for under the hardened runtime.
    libraries=() executables=()
    while IFS= read -r -d '' f; do
        case "$(file -b "$f")" in
            *Mach-O*executable*) executables+=("$f") ;;
            *Mach-O*) libraries+=("$f") ;;
        esac
    done < <(find "$APP/Contents/Resources/server" -type f -print0)
    [ ${#libraries[@]} -eq 0 ] || sign "${libraries[@]}"
    for exe in ${executables[@]+"${executables[@]}"}; do
        sign --entitlements "$HERE/Resources/OlloServer.entitlements" "$exe"
    done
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

if [ "$IDENTITY" = "-" ]; then
    codesign --force --sign - --options runtime --entitlements "$HERE/Resources/Ollo.entitlements" "$APP"
else
    codesign --force --sign "$IDENTITY" --timestamp --options runtime --entitlements "$HERE/Resources/Ollo.entitlements" "$APP"
fi
codesign --verify --strict --deep "$APP"
echo "built $APP ($(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$APP/Contents/Info.plist"), build $(/usr/libexec/PlistBuddy -c 'Print :CFBundleVersion' "$APP/Contents/Info.plist"))"

if [ "$INSTALL" = 1 ]; then
    osascript -e 'tell application id "net.traxsharp.ollo" to quit' >/dev/null 2>&1 || true
    rm -rf /Applications/Ollo.app
    cp -R "$APP" /Applications/Ollo.app
    open /Applications/Ollo.app
    echo "installed /Applications/Ollo.app"
fi
