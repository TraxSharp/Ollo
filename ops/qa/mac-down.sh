#!/bin/bash
# ---------------------------------------------------------------------------
# Removes everything ops/qa/mac-up.sh and Ollo QA made, and prints what it removed: the app (quit first, with its
# server), its defaults domain, its Keychain items (service "Ollo QA"), its TCC grants, its data, logs, page storage
# and caches, its Launch Services entry, and its server build in ops/qa/.qa/mac. Only ever net.traxsharp.ollo.qa:
# the real Ollo.app, its defaults, Keychain items, permissions and ~/Ollo are never touched.
#   bash ops/qa/mac-down.sh
# ---------------------------------------------------------------------------
set -uo pipefail
. "$(dirname "$0")/lib.sh"

ID=net.traxsharp.ollo.qa
APP="$QA_ROOT/mac/build/Ollo QA.app"
LIB="$HOME/Library"
removed=()

if pgrep -f "Ollo QA.app/Contents/" >/dev/null; then
    osascript -e "tell application id \"$ID\" to quit" >/dev/null 2>&1 || true
    for _ in $(seq 20); do pgrep -f "Ollo QA.app/Contents/" >/dev/null || break; sleep 0.5; done
    pkill -f "Ollo QA.app/Contents/" 2>/dev/null || true
    removed+=("quit Ollo QA (and its server)")
fi

tccutil reset All "$ID" >/dev/null 2>&1 && removed+=("TCC grants of $ID (tccutil reset All)")
if defaults read "$ID" >/dev/null 2>&1; then
    defaults delete "$ID" >/dev/null 2>&1
    removed+=("defaults domain $ID")
fi
n=0
while security delete-generic-password -s "Ollo QA" >/dev/null 2>&1; do n=$((n + 1)); done
[ "$n" = 0 ] || removed+=("$n Keychain item(s) of service \"Ollo QA\"")

for p in "$LIB/Application Support/Ollo QA" "$LIB/Logs/Ollo QA" "$LIB/WebKit/$ID" "$LIB/Caches/$ID" \
    "$LIB/HTTPStorages/$ID" "$LIB/HTTPStorages/$ID.binarycookies" "$LIB/Saved Application State/$ID.savedState" \
    "$LIB/Preferences/$ID.plist" "$QA/mac"; do
    if [ -e "$p" ]; then rm -rf "$p" && removed+=("$p"); fi
done
if [ -e "$APP" ]; then
    /System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -u "$APP" >/dev/null 2>&1
    rm -rf "$APP" && removed+=("$APP (and its Launch Services entry)")
fi
# The real build's compiled products were last built with -DOLLO_QA; the next `bash mac/build.sh` (or swift build)
# notices and compiles them again without it, so nothing QA can end up in a real build.

if [ ${#removed[@]} = 0 ]; then echo "Nothing of Ollo QA was left."; else
    echo "Removed:"; printf '  %s\n' "${removed[@]}"
fi
echo "Kept: macOS's notification settings entry for Ollo QA, if it posted any (System Settings → Notifications; harmless)."
docker ps -a --format '{{.Names}}' 2>/dev/null | grep -q '^ollo-qa-' && echo "The QA Docker setup is still there: bash ops/qa/down.sh removes it."
exit 0
