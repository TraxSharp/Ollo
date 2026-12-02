#!/bin/bash
# ---------------------------------------------------------------------------
# "Ollo QA": the Mac app built for QA, isolated from the real Ollo.app and its data (mac/README.md, "QA build").
#   bundle id net.traxsharp.ollo.qa (its own defaults, Keychain service "Ollo QA", TCC grants, notifications), URL
#   scheme ollo-qa, no updates, no global shortcuts; meetings, speech tools and the notes folder in
#   ~/Library/Application Support/Ollo QA (notes: …/home/Ollo/notes), logs in ~/Library/Logs/Ollo QA; its server on
#   port 5420. The calendar and Reminders are fakes (compiled in only with -DOLLO_QA): the calendar is
#   ops/qa/calendar.json with fresh times, and Reminders writes to …/Ollo QA/reminders.json.
#
#   bash ops/qa/mac-up.sh              build mac/build/Ollo QA.app (and its server, the first time), set it up, open it
#   bash ops/qa/mac-up.sh --server     build its server again from this checkout first
#   bash ops/qa/mac-up.sh --calendar   only write the fake calendar again with fresh times (another 90-second reminder)
#   bash ops/qa/mac-up.sh --no-open    build and set up, don't open
#   bash ops/qa/mac-up.sh --speech-tools-from-app
#                                      clone (APFS, read-only use) the speech tools the installed Ollo already
#                                      downloaded, instead of Ollo QA asking to download them (about 600 MB)
#   bash ops/qa/mac-down.sh            removes all of it
#
# Its server is built in Docker from this checkout (ops/docker/Dockerfile, target mac-server) through the QA egress
# proxy, into ops/qa/.qa/mac/server; mac/build/server, the real build's, is left alone. Never touches
# /Applications/Ollo.app, the net.traxsharp.ollo defaults, its Keychain items or ~/Ollo.
# ---------------------------------------------------------------------------
set -euo pipefail
. "$(dirname "$0")/lib.sh"
cd "$QA_ROOT"

ID=net.traxsharp.ollo.qa
APP="$QA_ROOT/mac/build/Ollo QA.app"
ROOT="$HOME/Library/Application Support/Ollo QA"
PORT=${OLLO_QA_MAC_PORT:-5420}
SERVER="$QA/mac/server"
REAL_STT="$HOME/Library/Application Support/Ollo/stt"

SERVER_BUILD=no OPEN=yes CAL_ONLY=no STT=no
for a in "$@"; do
    case $a in
        --server) SERVER_BUILD=yes ;;
        --no-open) OPEN=no ;;
        --calendar) CAL_ONLY=yes ;;
        --speech-tools-from-app) STT=yes ;;
        *) echo "usage: bash ops/qa/mac-up.sh [--server] [--calendar] [--no-open] [--speech-tools-from-app]" >&2; exit 2 ;;
    esac
done

# The fake calendar, from ops/qa/calendar.json: offsets from now made into real times.
write_calendar() {
    local now midnight
    now=$(date +%s)
    midnight=$(date -j -v0H -v0M -v0S +%s)
    mkdir -p "$ROOT"
    jq --argjson now "$now" --argjson mid "$midnight" '{
        calendars,
        events: [.events[] as $e | ($e.occurrences // [0])[] as $d |
            (if $e.allDay then {s: ($mid + $d * 86400), e: ($mid + ($d + 1) * 86400)}
             else (($now + ($e.startSeconds // (($e.startMinutes // 0) * 60)) + $d * ($e.repeatDays // 0) * 86400)) as $s
                  | {s: $s, e: ($s + ($e.minutes // 30) * 60)} end) as $t |
            {id: $e.id, title: $e.title, calendar: $e.calendar, start: ($t.s | todate), end: ($t.e | todate),
             allDay: ($e.allDay // false), declined: ($e.declined // false), attendees: ($e.attendees // []),
             location: $e.location, seriesId: (if $e.repeatDays then $e.id else null end)}]
    }' "$QA_ROOT/ops/qa/calendar.json" >"$ROOT/calendar.json.new"
    mv "$ROOT/calendar.json.new" "$ROOT/calendar.json"
    echo "Fake calendar: $ROOT/calendar.json ($(jq '.events | length' "$ROOT/calendar.json") events; the Acme check-in starts at $(date -r $((now + 90)) +%H:%M:%S))"
}
if [ "$CAL_ONLY" = yes ]; then write_calendar; exit 0; fi

[ "$(uname -m)" = arm64 ] || { echo "The Mac app is built for Apple Silicon only." >&2; exit 1; }
command -v swift >/dev/null || { echo "No Swift: install the Xcode command line tools yourself (xcode-select --install)." >&2; exit 1; }

# --- its server, from this checkout, through the QA egress proxy ---------------------------------------------------
if [ "$SERVER_BUILD" = yes ] || [ ! -x "$SERVER/Ollo" ]; then
    need_docker
    started_egress=no
    if ! docker ps --format '{{.Names}}' | grep -qx ollo-qa-egress; then
        dc build -q egress
        OLLO_QA_HOST_GATEWAY=host-gateway dc up -d egress
        started_egress=yes
    fi
    proxy=http://$OLLO_QA_SUBNET.11.2:3128
    docker buildx inspect ollo-qa-mac >/dev/null 2>&1 ||
        docker buildx create --name ollo-qa-mac --driver docker-container --driver-opt network=ollo-qa_build \
            --driver-opt env.http_proxy=http://egress:3128 --driver-opt env.https_proxy=http://egress:3128 >/dev/null
    trap 'docker buildx rm ollo-qa-mac >/dev/null 2>&1 || true' EXIT
    echo "Building Ollo QA's server from this checkout (several minutes the first time)..."
    rm -rf "$SERVER"
    mkdir -p "$QA/mac"
    docker buildx build --builder ollo-qa-mac --target mac-server --output "type=local,dest=$SERVER" \
        --build-arg HTTP_PROXY="$proxy" --build-arg HTTPS_PROXY="$proxy" \
        --build-arg http_proxy="$proxy" --build-arg https_proxy="$proxy" -f ops/docker/Dockerfile .
    docker buildx rm ollo-qa-mac >/dev/null 2>&1 || true
    trap - EXIT
    # Only the build needed the proxy: put the QA Docker setup back as it was.
    [ "$started_egress" = no ] || dc down >/dev/null 2>&1
    [ -x "$SERVER/Ollo" ] || { echo "the build didn't produce $SERVER/Ollo" >&2; exit 1; }
fi

# --- the app --------------------------------------------------------------------------------------------------------
osascript -e "tell application id \"$ID\" to quit" >/dev/null 2>&1 || true
OLLO_QA_SERVER_DIR="$SERVER" bash mac/build.sh --qa
[ "$(plutil -extract CFBundleIdentifier raw "$APP/Contents/Info.plist")" = "$ID" ] ||
    { echo "$APP isn't $ID: not opening it" >&2; exit 1; }

# --- its settings (its own defaults domain), the fake calendar, an empty Reminders ----------------------------------
defaults write "$ID" Mode local
defaults write "$ID" LocalPort -int "$PORT"
if found=$(find_model); then
    defaults write "$ID" ModelURL "http://127.0.0.1:${found%%|*}/v1"
    defaults write "$ID" Model "${found#*|}"
    MODEL_NOTE="${found#*|} on port ${found%%|*}"
else
    MODEL_NOTE="none found (Settings → AI Models in Ollo QA)"
fi
defaults write "$ID" SUEnableAutomaticChecks -bool false
mkdir -p "$ROOT"
chmod 0700 "$ROOT"
write_calendar
echo '[]' >"$ROOT/reminders.json"

if [ "$STT" = yes ]; then
    if [ -d "$REAL_STT" ] && [ ! -e "$ROOT/stt" ]; then
        cp -cR "$REAL_STT" "$ROOT/stt"
        echo "Speech tools: cloned from the installed Ollo's (read only), into $ROOT/stt"
    elif [ -e "$ROOT/stt" ]; then
        echo "Speech tools: Ollo QA has its own already ($ROOT/stt)"
    else
        echo "Speech tools: the installed Ollo has none to clone; Ollo QA will ask to download them"
    fi
fi

[ "$OPEN" = no ] || open "$APP"
cat <<MSG

Ollo QA $( [ "$OPEN" = yes ] && echo "is open" || echo "is built (open \"$APP\")" ). Not your Ollo: everything below is its own.
  App:        $APP  ($ID)
  Server:     http://127.0.0.1:$PORT  (its keys are made fresh each launch; its menu's Open in Browser signs a browser in)
  Data:       $ROOT  (meetings in data/, notes in home/Ollo/notes, inbox home/Ollo/inbox)
  Logs:       $HOME/Library/Logs/Ollo QA
  Calendar:   $ROOT/calendar.json  (turn it on in Settings → Calendar; bash ops/qa/mac-up.sh --calendar for fresh times)
  Reminders:  $ROOT/reminders.json  (what "Apple Reminders" received)
  Summaries:  $MODEL_NOTE
  Remove it:  bash ops/qa/mac-down.sh
MSG
