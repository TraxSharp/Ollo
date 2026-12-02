#!/usr/bin/env bash
# ---------------------------------------------------------------------------
# Checks the disk image make-dmg.sh made: mounted read-only, it holds Ollo.app and an Applications link, a background
# with a Retina version, the volume's icon, and a window layout that puts both icons where the background's arrow
# points. CI runs it after make-dmg.sh, so a broken window shows up before a release does.
#   bash mac/test-dmg.sh   (after mac/make-dmg.sh, with the same dmgbuild Python)
# ---------------------------------------------------------------------------
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
PYTHON="${DMGBUILD_PYTHON:-$HERE/.venv-dmg/bin/python}"
fail() { echo "test-dmg.sh: $*" >&2; exit 1; }

VERSION=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$HERE/build/Ollo.app/Contents/Info.plist")
DMG="$HERE/build/Ollo-$VERSION.dmg"
[ -f "$DMG" ] || fail "no $DMG: run mac/make-dmg.sh first"

MOUNT=$(mktemp -d)
hdiutil attach -quiet -readonly -nobrowse -noautoopen -mountpoint "$MOUNT" "$DMG"
trap 'hdiutil detach -quiet "$MOUNT" || hdiutil detach -quiet -force "$MOUNT"; rmdir "$MOUNT"' EXIT

[ -d "$MOUNT/Ollo.app" ] || fail "no Ollo.app in the image"
codesign --verify --strict --deep "$MOUNT/Ollo.app" || fail "the image's Ollo.app isn't validly signed"
[ "$(readlink "$MOUNT/Applications")" = /Applications ] || fail "no Applications link to /Applications"
[ -f "$MOUNT/.VolumeIcon.icns" ] || fail "no volume icon"
[ -f "$MOUNT/.background.tiff" ] || fail "no background (expected .background.tiff, 1x and 2x)"
images=$(tiffutil -info "$MOUNT/.background.tiff" | grep -c '^ *Image Width:' || true)
[ "$images" = 2 ] || fail "the background has $images image(s), not a 1x and a 2x"

"$PYTHON" -I - "$MOUNT" <<'EOF'
import sys
from ds_store import DSStore

mount = sys.argv[1]
with DSStore.open(f"{mount}/.DS_Store", "r") as d:
    app = d["Ollo.app"]["Iloc"]
    apps = d["Applications"]["Iloc"]
    icvp = d["."]["icvp"]
    bwsp = d["."]["bwsp"]
# The same centres as make-dmg.sh's APP_X, APPS_X and ICONS_Y, which the background's arrow is drawn between.
assert tuple(app) == (170, 190), f"Ollo.app is at {app}"
assert tuple(apps) == (470, 190), f"Applications is at {apps}"
assert icvp["backgroundType"] == 2 and icvp["backgroundImageAlias"], "the window has no background picture"
assert icvp["iconSize"] == 112, icvp["iconSize"]
assert not bwsp["ShowToolbar"] and not bwsp["ShowSidebar"] and not bwsp["ShowStatusBar"], bwsp
print("the window's layout is right")
EOF
echo "checked $DMG"
