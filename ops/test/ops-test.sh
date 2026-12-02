#!/bin/bash
# ---------------------------------------------------------------------------
# Quick checks of the sync job and ops/docker/local.sh that need no app and no meeting audio: the sync job against a
# stand-in for the app (ops/test/fake-app.py), and local.sh with docker stubbed. Runs in the workbench, in seconds:
#   bash ops/test/run.sh 'bash ops/test/ops-test.sh'
# ---------------------------------------------------------------------------
set -uo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
T=$(mktemp -d "${TMPDIR:-/tmp}/ops-test.XXXXXX")
pass=0 fail=0
check() { # $1: description, then a command
    local what=$1; shift
    if "$@"; then echo "  ok    $what"; pass=$((pass + 1)); else echo "  FAIL  $what"; fail=$((fail + 1)); fi
}
key() { LC_ALL=C tr -dc A-Za-z0-9 </dev/urandom | head -c "$1"; }
KEY=$(key 40) LONG=$(key 100) OTHER=$(key 40)
MEETING=$(printf 'board' | sha256sum | cut -d' ' -f1)
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1 # your own git settings (commit signing, say) stay out of it
export GIT_AUTHOR_NAME=Test GIT_AUTHOR_EMAIL=test@example.invalid GIT_COMMITTER_NAME=Test GIT_COMMITTER_EMAIL=test@example.invalid

FAKE=""
fake() { # $1: mode (honest, wrong, none), $2: the key it holds; then extra environment. Serves on 5411.
    local mode=$1 held=$2; shift 2
    stop_fake
    : >"$T/requests"
    env "$@" FAKE_KEY="$held" FAKE_LOG="$T/requests" FAKE_MEETING="$MEETING" python3 "$ROOT/ops/test/fake-app.py" 5411 "$mode" &
    FAKE=$!
    for _ in $(seq 50); do curl -fs http://127.0.0.1:5411/sync/state >/dev/null 2>&1 && return 0; sleep 0.1; done
    echo "the fake app did not start" >&2
}
stop_fake() { [ -z "$FAKE" ] || { kill "$FAKE" 2>/dev/null; wait "$FAKE" 2>/dev/null; FAKE=""; }; }
trap stop_fake EXIT

# One fresh home for the job per case: an inbox with a recording in it, its state and its notes.
home() {
    H=$T/$1
    mkdir -p "$H/inbox"
    head -c 4096 /dev/urandom >"$H/inbox/standup with the CFO.wav"
}
job() { # runs the sync job twice (a recording is sent on the second run that sees it), logging to $H/sync.log
    local i
    for i in 1 2; do
        OLLO_INBOX=$H/inbox OLLO_SENT=$H/sent OLLO_REFUSED=$H/refused OLLO_STATE=$H/state OLLO_NOTES=$H/notes \
            OLLO_URL=http://127.0.0.1:5411/trax/graphql OLLO_SETTLE_SECONDS=0 OLLO_AUTO_SYNC=off \
            "$@" >>"$H/sync.log" 2>&1
    done
}
keyed() { grep -c "key=yes" "$T/requests" || true; }

echo "1. the sync key goes only to an app that proves it holds it"
home wrong
fake wrong "$KEY"
job env OLLO_SYNC_KEY_COMMAND="printf '%s\n' $KEY" bash "$ROOT/ops/mac/ollo-sync.sh"
check "something answering with the wrong proof never gets the key ($(keyed) requests had it)" test "$(keyed)" = 0
check "the run says so" grep -q "did not prove it holds the sync key" "$H/sync.log"
check "and the recording stays in the inbox" test -f "$H/inbox/standup with the CFO.wav"

home none
fake none "$KEY"
job env OLLO_SYNC_KEY_STDIN=1 bash -c "printf '%s\n' $KEY | bash '$ROOT/ops/mac/ollo-sync.sh'"
check "something with no /identity never gets the key on stdin either ($(keyed))" test "$(keyed)" = 0
check "the run says so" grep -q "did not prove it holds the sync key" "$H/sync.log"

home mismatch
fake honest "$OTHER"
job env OLLO_SYNC_KEY_COMMAND="printf '%s\n' $KEY" bash "$ROOT/ops/mac/ollo-sync.sh"
check "an app holding another key never gets this one ($(keyed))" test "$(keyed)" = 0

home long
printf '%s\n' "$LONG" >"$T/long.key"
fake honest "$LONG"
job env OLLO_SYNC_KEY_FILE="$T/long.key" bash "$ROOT/ops/mac/ollo-sync.sh"
check "a key longer than a SHA-256 block is proved too, and then sent ($(keyed))" test "$(keyed)" -gt 0
check "the identity was asked once a run ($(grep -c '^POST /identity' "$T/requests") times in two runs)" \
    test "$(grep -c '^POST /identity' "$T/requests")" = 2
check "and before the key went anywhere" awk '/^POST \/identity/ {p = 1} /key=yes/ && !p {bad = 1} END {exit bad}' "$T/requests"

echo "2. a proved app gets the key; its note is written for this user only, and the log names no meeting"
home honest
git init -q --bare -b main "$T/remote.git"
mkdir -p "$H/notes"
git -C "$H/notes" init -q -b main
git -C "$H/notes" remote add origin "$T/remote.git"
printf -- '---\nmeeting: "%s"\ntitle: "Board pay review"\n---\n# Board pay review\n\nThe transcript.\n' "$MEETING" >"$T/note.md"
fake honest "$KEY" FAKE_NOTE="$T/note.md" FAKE_REQUEST=0123456789abcdef0123456789abcdef
job env OLLO_SYNC_KEY_COMMAND="printf '%s\n' $KEY" bash "$ROOT/ops/mac/ollo-sync.sh"
check "the key was sent ($(keyed) requests)" test "$(keyed)" -gt 0
check "the recording was done with" test ! -e "$H/inbox/standup with the CFO.wav"
note="$H/notes/Meetings/Board pay review.md"
check "the note reached the vault" test -f "$note"
mode=$(stat -c %a "$note" 2>/dev/null || stat -f %Lp "$note")
check "readable by this user only (mode $mode)" test "$mode" = 600
check "the log names neither the recording nor the meeting" bash -c "! grep -qiE 'standup|CFO|Board pay' '$H/sync.log'"
check "it names them by their hash" grep -q "note ${MEETING:0:12}: version 1 in the vault" "$H/sync.log"
subject=$(git --git-dir="$T/remote.git" log -1 --format=%s main 2>/dev/null)
check "the vault was pushed, with a commit that names no machine ($subject)" \
    bash -c "[[ '$subject' =~ ^Ollo:\ notes,\ [0-9]{4}-[0-9]{2}-[0-9]{2}\ [0-9]{2}:[0-9]{2}$ ]] && [[ '$subject' != *'$(hostname -s)'* ]]"
stop_fake

echo "3. ops/docker/local.sh makes the inbox and the notes folder for this user only"
mkdir -p "$T/repo/ops/docker" "$T/repo/ops/mac" "$T/stub" "$T/ollo-home"
cp "$ROOT/ops/docker/local.sh" "$T/repo/ops/docker/"
cp "$ROOT/ops/mac/blackhole-check.sh" "$T/repo/ops/mac/"
printf '#!/bin/sh\n[ "$1 $2" = "run --rm" ] && echo no\nexit 0\n' >"$T/stub/docker"
printf '#!/bin/sh\nexit 0\n' >"$T/stub/curl"
printf 'OLLO_MODEL_URL=http://host.docker.internal:1234/v1\n' >"$T/repo/.env"
chmod +x "$T/stub/docker" "$T/stub/curl"
(umask 022; PATH="$T/stub:$PATH" OLLO_HOME="$T/ollo-home/Ollo" bash "$T/repo/ops/docker/local.sh" >"$T/local.log" 2>&1)
for d in inbox notes; do
    mode=$(stat -c %a "$T/ollo-home/Ollo/$d" 2>/dev/null || stat -f %Lp "$T/ollo-home/Ollo/$d")
    check "~/Ollo/$d is 700 (was $mode)" test "$mode" = 700
done

echo
echo "$pass passed, $fail failed"
[ "$fail" = 0 ] && rm -rf "$T"
[ "$fail" = 0 ]
