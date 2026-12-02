#!/usr/bin/env bash
# ---------------------------------------------------------------------------
# Makes the disk image a release ships: mac/build/Ollo.app (built by mac/build.sh) and an Applications link to
# drag it onto, in a window whose background says what to do, read-only and compressed (UDZO), named for the app's
# version.
#   bash mac/make-dmg.sh   → mac/build/Ollo-<version>.dmg
# With MAC_SIGN_IDENTITY set (not "-"), the image is signed too, ready for notarization. Without it, the background
# also says how to open an app macOS can't verify.
#
# The window's layout is written by dmgbuild (mac/dmg-requirements.txt, pinned by hash). This script never installs
# it: it uses $DMGBUILD_PYTHON, else mac/.venv-dmg, and if neither has it, prints the command that sets it up.
# ---------------------------------------------------------------------------
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
OUT="$HERE/build"
APP="$OUT/Ollo.app"
IDENTITY="${MAC_SIGN_IDENTITY:--}"
PYTHON="${DMGBUILD_PYTHON:-$HERE/.venv-dmg/bin/python}"

fail() { echo "make-dmg.sh: $*" >&2; exit 1; }
[ $# -eq 0 ] || fail "takes no arguments: it packs mac/build/Ollo.app"
[ -d "$APP" ] || fail "no mac/build/Ollo.app: run mac/build.sh first"
codesign --verify --strict --deep "$APP" || fail "mac/build/Ollo.app isn't validly signed: build it again"
"$PYTHON" -I -c 'import dmgbuild' 2>/dev/null || fail "dmgbuild isn't set up. From the repository root:
  python3 -m venv mac/.venv-dmg && mac/.venv-dmg/bin/pip install --require-hashes --no-deps --only-binary :all: -r mac/dmg-requirements.txt"
VERSION=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$APP/Contents/Info.plist")
DMG="$OUT/Ollo-$VERSION.dmg"

WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT
# The icons' centres, in the window's top-left coordinates. render-dmg-background.swift draws around the same ones.
APP_X=170 APPS_X=470 ICONS_Y=190
if [ "$IDENTITY" = "-" ]; then
  swift "$HERE/Resources/render-dmg-background.swift" "$WORK" --unsigned
else
  swift "$HERE/Resources/render-dmg-background.swift" "$WORK"
fi

rm -f "$DMG"
# dmgbuild copies the app with ditto, which keeps the framework's symlinks its signature covers, and finds
# background@2x.png beside background.png for Retina screens.
"$PYTHON" -I - "$DMG" "Ollo $VERSION" "$APP" "$WORK/background.png" "$APP/Contents/Resources/Ollo.icns" \
  "$APP_X" "$APPS_X" "$ICONS_Y" <<'EOF'
import sys
from dmgbuild import build_dmg

dmg, volume, app, background, icon, app_x, apps_x, icons_y = sys.argv[1:]
build_dmg(dmg, volume, settings={
    "format": "UDZO",
    "compression_level": 9,
    "filesystem": "HFS+",
    "files": [app],
    "symlinks": {"Applications": "/Applications"},
    "icon": icon,  # the mounted volume's icon
    "background": background,
    "window_rect": ((200, 120), (640, 400)),
    "icon_size": 112,
    "text_size": 13,
    "icon_locations": {"Ollo.app": (int(app_x), int(icons_y)), "Applications": (int(apps_x), int(icons_y))},
})
EOF
[ "$IDENTITY" = "-" ] || codesign --force --sign "$IDENTITY" --timestamp "$DMG"
hdiutil verify -quiet "$DMG"
echo "made $DMG"
