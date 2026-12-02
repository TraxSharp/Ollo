#!/bin/bash
# ---------------------------------------------------------------------------
# Tests ops/mac/ollo-sync.sh in the workbench, as `agent`, against a real Release build of the app (real models)
# on port 5401 with its own data folder, over HTTP as on the tailnet. Only the password manager is stubbed:
#   ollo-key   the key command (OLLO_SYNC_KEY_COMMAND): prints the key in $TEST_KEY, and notes that it was run
# and, where a check needs something that isn't the app, ops/test/fake-app.py stands in for it.
#   bash ops/test/run.sh 'bash ops/test/sync-test.sh'
# ---------------------------------------------------------------------------
set -euo pipefail
source /etc/profile.d/proxy.sh
A=${OLLO_RECORDING:-/opt/stt/ami/IS1009c.wav} # a real meeting recording: the ollo_ami volume (docs/development.md)
[ -f "$A" ] || { echo "skipped: no recording at $A (docs/development.md says how to add one)"; exit 0; }
ROOT=~/Ollo
T=$(mktemp -d /tmp/sync-test.XXXXXX)
DATA=$T/data PORT=5401
mkdir -p "$DATA/intake" "$T/bin"
SYNC_KEY=$(head -c 48 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' | head -c 40)
USER_KEY=$(head -c 48 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' | head -c 40)

# Run with its arguments as written, and with nothing on stdin.
cat >"$T/bin/ollo-key" <<'EOF'
#!/bin/bash
[ "$*" = "read --item=Ollo sync key" ] || { echo "ollo-key: unexpected arguments: $*" >&2; exit 2; }
[ -z "$(cat)" ] || { echo "ollo-key: something came on stdin" >&2; exit 2; }
echo "$*" >>"$KEY_ASKED"
printf '%s\n' "$TEST_KEY"
EOF
cat >"$T/bin/broken-key" <<'EOF'
#!/bin/bash
echo "broken-key: the vault is locked" >&2
echo "Leaked output"
exit 3
EOF
chmod +x "$T/bin/ollo-key" "$T/bin/broken-key"

echo "building the app"
dotnet build "$ROOT/src/Ollo" -nologo -v q -c Release >/dev/null
Ollo__DataRoot=$DATA Ollo__Keys__Sync=$SYNC_KEY Ollo__Keys__User=$USER_KEY Ollo__TimeZone=Pacific/Auckland \
    ASPNETCORE_URLS=http://127.0.0.1:$PORT ASPNETCORE_ENVIRONMENT=Production \
    dotnet "$ROOT/src/Ollo/bin/Release/net10.0/Ollo.dll" >"$T/host.log" 2>&1 &
HOST=$!
trap 'kill $HOST 2>/dev/null; wait $HOST 2>/dev/null' EXIT
for _ in $(seq 60); do curl -fs "http://127.0.0.1:$PORT/trax/health" >/dev/null && break; sleep 1; done

export PATH="$T/bin:$PATH" KEY_ASKED=$T/key-asked TEST_KEY=$SYNC_KEY
export OLLO_INBOX=$T/inbox OLLO_SENT=$T/sent OLLO_REFUSED=$T/refused OLLO_STATE=$T/state
export OLLO_URL=http://127.0.0.1:$PORT/trax/graphql OLLO_SETTLE_SECONDS=0
export OLLO_SYNC_KEY_COMMAND='ollo-key read "--item=Ollo sync key"'
export OLLO_NOTES=$T/notes OLLO_NOTE_SETTLE_SECONDS=0
export OLLO_AUTO_SYNC=off # sections 1-10 sync only when asked; section 11 turns it on, then the page's switch off
mkdir -p "$OLLO_INBOX"

sync() { bash "$ROOT/ops/mac/ollo-sync.sh" 2>&1 | tee -a "$T/sync.log"; }
# As the Mac app runs it with the keys in its Keychain or made fresh: the sync key on stdin, and no command.
sync_stdin() { printf '%s\n' "$SYNC_KEY" | OLLO_SYNC_KEY_COMMAND= OLLO_SYNC_KEY_STDIN=1 bash "$ROOT/ops/mac/ollo-sync.sh" 2>&1 | tee -a "$T/sync.log"; }
pass=0 fail=0
check() { # $1: description, then a command
    local what=$1; shift
    if "$@"; then echo "  ok    $what"; pass=$((pass + 1)); else echo "  FAIL  $what"; fail=$((fail + 1)); fi
}
state_of() { # $1: sha256 → the Meeting's state, read by announcing it again (Trax has no host read of it yet)
    jq -n --arg q "mutation { dispatch { announceMeeting(input: { fileName: \"x.wav\", sizeBytes: 1, sha256: \"$1\" }) { output { state problem } } } }" '{query: $q}' |
        curl -fsS "$OLLO_URL" -H "X-Api-Key: $SYNC_KEY" -H 'Content-Type: application/json' --data-binary @- |
        jq -r .data.dispatch.announceMeeting.output.state
}

ffmpeg -v error -y -i "$A" -t 90 "$T/clip.wav"
ffmpeg -v error -y -ss 300 -i "$A" -t 20 "$T/other.wav"
SHA=$(sha256sum "$T/clip.wav" | cut -d' ' -f1)
OTHER=$(sha256sum "$T/other.wav" | cut -d' ' -f1)

echo "1. the key comes from the key command, once a run, and only when there is something to send"
sync
asked=$(cat "$KEY_ASKED" 2>/dev/null | wc -l | tr -d ' ')
check "the first run runs the command once, to report the new vault (ran $asked times)" test "$asked" = 1
rm -f "$KEY_ASKED"
sync; sync
check "idle runs after that never run it" test ! -e "$KEY_ASKED"
check "the app proved it holds the sync key, so the job used it" test "$(grep -c "did not prove" "$T/sync.log")" = 0

echo "2. a new recording waits one run, then is announced, copied and arrives"
cp "$T/clip.wav" "$OLLO_INBOX/standup.wav"
sync
check "not sent on the run that first sees it" test ! -e "$DATA/intake/$SHA"
check "the key command still not run" test ! -e "$KEY_ASKED"
sync
check "deleted here once the app had it" test ! -e "$OLLO_SENT/standup.wav"
check "inbox empty" test -z "$(ls -A "$OLLO_INBOX")"
check "the run logged Transcribing, by the recording's hash" grep -q "recording ${SHA:0:12}: Transcribing" "$T/sync.log"
for _ in $(seq 120); do s=$(state_of "$SHA"); [ "$s" = Transcribing ] || break; sleep 2; done
check "the meeting reached Transcribed (was $s)" test "$s" = Transcribed
check "its transcript was written" test -s "$DATA/transcripts/$SHA.md"
check "and the app deleted its copy of the recording" test ! -e "$DATA/intake/$SHA"
recorded=$(jq -n '{query: "query { discover { meetings { timeline { meetings { sha256 recordedAt } } } } }"}' |
    curl -fsS "$OLLO_URL" -H "X-Api-Key: $USER_KEY" -H 'Content-Type: application/json' --data-binary @- |
    jq -r --arg s "$SHA" '.data.discover.meetings.timeline.meetings[] | select(.sha256 == $s) | .recordedAt')
check "the timeline has when it was recorded ($recorded)" test -n "$recorded" -a "$recorded" != null

echo "3. the same audio again is recognised and not copied"
cp "$T/clip.wav" "$OLLO_INBOX/standup copy.wav"
rm -f "$DATA/intake/$SHA"
sync; sync
check "deleted here" test ! -e "$OLLO_INBOX/standup copy.wav" -a ! -e "$OLLO_SENT/standup copy.wav"
check "not copied again" test ! -e "$DATA/intake/$SHA"
check "logged as already in the app" grep -q "the app already has it (Transcribed)" "$T/sync.log"

echo "4. the wrong key is never sent: the app can't prove it holds it, and the recording stays"
cp "$T/other.wav" "$OLLO_INBOX/it's \"quoted\" & spaced.wav"
TEST_KEY=$USER_KEY sync; TEST_KEY=$USER_KEY sync
check "the run says the app did not prove it holds this key" grep -q "did not prove it holds the sync key" "$T/sync.log"
check "still in the inbox" test -f "$OLLO_INBOX/it's \"quoted\" & spaced.wav"

echo "5. the app unreachable: the recording stays"
OLLO_URL=http://127.0.0.1:5499/trax/graphql sync
check "logged that the app did not answer" grep -q "the app did not answer" "$T/sync.log"
check "still in the inbox" test -f "$OLLO_INBOX/it's \"quoted\" & spaced.wav"

echo "6. a copy that fails after the announce is finished by the next run"
# The uploads go to a stand-in that holds the sync key (so it proves itself) and answers every upload 500.
fake() { # $1: port, $2: mode, $3: the key it holds; then extra environment
    local port=$1 mode=$2 held=$3; shift 3
    env "$@" FAKE_KEY="$held" FAKE_LOG="$T/fake-$port.log" python3 "$ROOT/ops/test/fake-app.py" "$port" "$mode" &
    for _ in $(seq 50); do curl -fs "http://127.0.0.1:$port/sync/state" >/dev/null 2>&1 && break; sleep 0.1; done
}
fake 5402 honest "$SYNC_KEY" FAKE_PUT_STATUS=500; FAKE=$!
OLLO_FILES_URL=http://127.0.0.1:5402 sync
kill $FAKE; wait $FAKE 2>/dev/null || true
check "logged the failed upload" grep -q "upload: the app answered HTTP 500" "$T/sync.log"
check "and kept it for the next run" grep -q "it stays in the inbox for the next run" "$T/sync.log"
check "stopped at the upload: it was not said to have arrived" test "$(grep -c "arrived .*refused" "$T/sync.log")" = 0
check "the meeting waits in Announced" test "$(state_of "$OTHER")" = Announced
OLLO_KEEP_RECORDINGS=1 sync
check "the next run sent it" grep -q "recording ${OTHER:0:12}: Transcribing" "$T/sync.log"
check "and, with OLLO_KEEP_RECORDINGS=1, kept it in sent, name intact" test -f "$OLLO_SENT/it's \"quoted\" & spaced.wav"

echo "7. a run already in progress makes another exit at once"
mkdir "$OLLO_STATE/running"
cp "$T/other.wav" "$OLLO_INBOX/late.wav"
sync; sync
check "late.wav untouched" test -f "$OLLO_INBOX/late.wav"
rmdir "$OLLO_STATE/running"

echo "8. hidden and partial files are ignored"
rm -f "$OLLO_INBOX/late.wav"
cp "$T/other.wav" "$OLLO_INBOX/.hidden.wav"; cp "$T/other.wav" "$OLLO_INBOX/rec.part"
sync; sync
check "both still in the inbox" test -f "$OLLO_INBOX/.hidden.wav" -a -f "$OLLO_INBOX/rec.part"

for _ in $(seq 60); do s=$(state_of "$OTHER"); [ "$s" = Transcribing ] || break; sleep 2; done
check "the second meeting reached Transcribed (was $s)" test "$s" = Transcribed

echo "9. notes reach the vault, and an edit there files the meeting"
notes=$OLLO_NOTES/Meetings
for _ in $(seq 40); do sync >/dev/null; [ "$(ls "$notes" | grep -c '\.md$')" -ge 2 ] && break; sleep 3; done
check "both meetings have a note in the vault" test "$(ls "$notes" | grep -c '\.md$')" -ge 2
check "the Base was written" test -f "$OLLO_NOTES/Meetings.base"
note=$(grep -l "^meeting: \"$SHA\"" "$notes"/*.md | head -1)
check "the standup's note carries its meeting ($note)" test -n "$note"
check "its date is in the Mac's time zone" grep -qE '^date: 20[0-9]{2}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}$' "$note"
check "it is readable by this user only ($(stat -c %a "$note"))" test "$(stat -c %a "$note")" = 600
sed -i 's/^title: .*/title: Standup, renamed/' "$note"
touch -d '-2 min' "$note"
for _ in $(seq 40); do sync >/dev/null; ls "$notes" | grep -q "Standup, renamed.md" && break; sleep 3; done
check "the edit came back as the renamed note" bash -c "ls \"$notes\" | grep -q 'Standup, renamed.md'"
check "the old file name is gone" test ! -e "$note"
check "the run logged sending the edit" grep -q "sending your edits" "$T/sync.log"
title=$(jq -n '{query: "query { discover { meetings { timeline { meetings { sha256 title } } } } }"}' |
    curl -fsS "$OLLO_URL" -H "X-Api-Key: $USER_KEY" -H 'Content-Type: application/json' --data-binary @- |
    jq -r --arg s "$SHA" '.data.discover.meetings.timeline.meetings[] | select(.sha256 == $s) | .title')
check "the meeting is filed with the new title ($title)" test "$title" = "Standup, renamed"

echo "10. the vault syncs with its git repo, and a colleague's edit comes back"
export GIT_AUTHOR_NAME=Test GIT_AUTHOR_EMAIL=test@example.invalid GIT_COMMITTER_NAME=Test GIT_COMMITTER_EMAIL=test@example.invalid
user_gql() { jq -n --arg q "$1" '{query: $q}' | curl -fsS "$OLLO_URL" -H "X-Api-Key: $USER_KEY" -H 'Content-Type: application/json' --data-binary @-; }
vault() { user_gql "query { discover { meetings { timeline { vault { state changedFiles syncedAt pulled pushed conflicts error } } } } }" | jq -c .data.discover.meetings.timeline.vault; }
request_sync() { user_gql 'mutation { dispatch { requestSync(input: {}) { output { state problem } } } }' | jq -r '.data.dispatch.requestSync.output.problem // "-"'; }
note_of() { grep -l "^meeting: \"$SHA\"" "$1"/Meetings/*.md | grep -v "(conflict " | head -1; }
sync >/dev/null
check "the vault is a git repo" test -d "$OLLO_NOTES/.git"
check "the page sees no remote yet ($(vault))" test "$(vault | jq -r .state)" = NotSetUp
check "Sync now is refused before there is a remote" test "$(request_sync)" = NOT_SET_UP
git init -q --bare -b main "$T/remote.git"
git -C "$OLLO_NOTES" remote add origin "$T/remote.git"
sync >/dev/null
check "with a remote it is Idle with changes waiting ($(vault))" test "$(vault | jq -r '.state + " " + (.changedFiles > 0 | tostring)')" = "Idle true"
check "Sync now is taken" test "$(request_sync)" = -
sync >/dev/null
v=$(vault)
check "the sync finished and pushed everything ($v)" test "$(jq -r '.state + " " + (.pushed > 0 | tostring) + " " + (.changedFiles | tostring) + " " + (.syncedAt != null | tostring)' <<<"$v")" = "Idle true 0 true"
check "the remote has the notes" bash -c "git --git-dir='$T/remote.git' ls-tree -r --name-only main | grep -q '^Meetings/'"
subjects=$(git --git-dir="$T/remote.git" log --format=%s main)
check "its commits say when, and name no machine ($(head -1 <<<"$subjects"))" \
    bash -c "grep -qE '^Ollo: notes, [0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}$' <<<'$subjects' && ! grep -qF '$(hostname -s)' <<<'$subjects'"

git clone -q "$T/remote.git" "$T/other"
theirs=$(note_of "$T/other")
sed -i "s/^%% Anything you write under My notes.*%%$/&\nFrom a colleague./" "$theirs"
git -C "$T/other" commit -qam "a colleague's notes" && git -C "$T/other" push -q
request_sync >/dev/null
sync >/dev/null
check "the sync pulled the colleague's commit ($(vault))" test "$(vault | jq -r .pulled)" = 1
mine=$(note_of "$OLLO_NOTES")
check "their words are in this vault" grep -q "From a colleague." "$mine"
touch -d '-2 min' "$mine"
for _ in $(seq 30); do
    sync >/dev/null
    notes_now=$(user_gql "query { discover { meetings { timeline { meetings { sha256 notes } } } } }" | jq -r --arg s "$SHA" '.data.discover.meetings.timeline.meetings[] | select(.sha256 == $s) | .notes // ""')
    grep -q "From a colleague." <<<"$notes_now" && break
    sleep 2
done
check "the app filed the colleague's edit as the meeting's notes" grep -q "From a colleague." <<<"$notes_now"

request_sync >/dev/null; sync >/dev/null
git -C "$T/other" pull -q
theirs=$(note_of "$T/other")
sed -i 's/^title: .*/title: "Their title"/' "$theirs"
git -C "$T/other" commit -qam "their title" && git -C "$T/other" push -q
mine=$(note_of "$OLLO_NOTES")
sed -i 's/^title: .*/title: "My title"/' "$mine"
touch -d '-2 min' "$mine"
request_sync >/dev/null
sync >/dev/null
check "two edits to the same line keep a conflict copy ($(ls "$OLLO_NOTES/Meetings" | grep conflict | head -1))" bash -c "ls '$OLLO_NOTES/Meetings' | grep -q '(conflict '"
check "and the page lists the conflict ($(vault | jq -c .conflicts))" test "$(vault | jq '.conflicts | length')" = 1
check "this vault kept its own title" grep -q '^title: "My title"' "$(note_of "$OLLO_NOTES")"

echo "11. auto-sync: a quiet change is synced without Sync now, and the page's switch turns it off"
unset OLLO_AUTO_SYNC
export OLLO_AUTO_SYNC_QUIET_SECONDS=60 OLLO_AUTO_SYNC_GAP_SECONDS=0
echo "a scratch note" >"$OLLO_NOTES/scratch.md"
sync >/dev/null
check "a change younger than the quiet time waits ($(vault | jq -c '{state, changedFiles}'))" test "$(git -C "$OLLO_NOTES" status --porcelain | wc -l)" -gt 0
touch -d '-2 min' "$OLLO_NOTES/scratch.md"
sync >/dev/null
v=$(user_gql "query { discover { meetings { timeline { vault { state changedFiles lastAuto } } } } }" | jq -c .data.discover.meetings.timeline.vault)
check "once quiet it was synced on its own ($v)" test "$(jq -r '.state + " " + (.changedFiles | tostring) + " " + (.lastAuto | tostring)' <<<"$v")" = "Idle 0 true"
check "the remote has it" bash -c "git --git-dir='$T/remote.git' ls-tree -r --name-only main | grep -qx scratch.md"
check "the page's switch is taken" test "$(user_gql 'mutation { dispatch { setAutoSync(input: { enabled: false }) { output { problem } } } }' | jq -r '.data.dispatch.setAutoSync.output.problem // "-"')" = -
echo "another" >>"$OLLO_NOTES/scratch.md"
touch -d '-2 min' "$OLLO_NOTES/scratch.md"
sync >/dev/null
check "with the switch off nothing is synced on its own" test "$(git -C "$OLLO_NOTES" status --porcelain | wc -l)" -gt 0

echo "12. a note from another copy of Ollo brings its meeting back, with the key on stdin"
NEW=$(head -c 32 /dev/urandom | sha256sum | cut -d' ' -f1)
sed "s/$SHA/$NEW/g; s/^title: .*/title: \"From another copy\"/" "$(note_of "$OLLO_NOTES")" >"$notes/From another copy.md"
touch -d '-2 min' "$notes/From another copy.md"
rm -f "$KEY_ASKED"
sync_stdin >/dev/null
check "the run brought the meeting back" grep -q "note ${NEW:0:12}: brought the meeting back" "$T/sync.log"
check "the meeting is on the timeline" test "$(user_gql "query { discover { meetings { timeline { meetings { sha256 } } } } }" | jq -r --arg s "$NEW" '[.data.discover.meetings.timeline.meetings[] | select(.sha256 == $s)] | length')" = 1
check "it is marked as offered to this app" bash -c "ls '$OLLO_STATE'/imported/*/$NEW >/dev/null"
sync_stdin >/dev/null
check "the next run does not offer it again" test "$(grep -c "note ${NEW:0:12}: brought" "$T/sync.log")" = 1
check "with the key on stdin, the key command was never run" test ! -e "$KEY_ASKED"

echo "13. a discarded meeting's note leaves the vault, and its note is never imported again"
withdrawn=$(grep -l "^meeting: \"$OTHER\"" "$notes"/*.md | head -1)
check "the second meeting has a note in the vault ($withdrawn)" test -n "$withdrawn"
cp "$withdrawn" "$T/withdrawn.md"
check "the page discards the second meeting" test "$(user_gql "mutation { dispatch { discardMeeting(input: { sha256: \"$OTHER\" }) { output { problem } } } }" | jq -r '.data.dispatch.discardMeeting.output.problem // "-"')" = -
for _ in $(seq 20); do sync_stdin >/dev/null; [ -e "$withdrawn" ] || break; sleep 2; done
check "its note was deleted from the vault" test ! -e "$withdrawn"
check "the run logged it" grep -q "withdrawn: the meeting was discarded" "$T/sync.log"
sync_gql() { jq -n --arg q "$1" '{query: $q}' | curl -sS "$OLLO_URL" -H "X-Api-Key: $SYNC_KEY" -H 'Content-Type: application/json' --data-binary @-; }
left=$(sync_gql 'query { discover { meetings { withdrawnNotes { notes { sha256 } } } } }' | jq -r 'if .errors then "refused" else [.data.discover.meetings.withdrawnNotes.notes[].sha256] | length end' || true)
check "and the app was told, so nothing is left to withdraw ($left)" test "$left" = 0
cp "$T/withdrawn.md" "$notes/Back again.md"
touch -d '-2 min' "$notes/Back again.md"
rm -f "$OLLO_STATE"/imported/*/"$OTHER"
sync_stdin >/dev/null
refused="note ${OTHER:0:12}: the meeting was discarded in the app; not imported"
check "a copy of its note put back is refused as discarded" grep -q "$refused" "$T/sync.log"
check "and remembered, so it is not offered again" bash -c "ls '$OLLO_STATE'/imported/*/$OTHER >/dev/null"
before=$(grep -c "$refused" "$T/sync.log" || true)
sync_stdin >/dev/null
check "the next run leaves it alone" test "$(grep -c "$refused" "$T/sync.log")" = "$before"
rm -f "$notes/Back again.md"

echo "14. a remote with credentials in its address is reported without them"
real=$(git -C "$OLLO_NOTES" remote get-url origin)
git -C "$OLLO_NOTES" remote set-url origin "https://me:s3cret-token@git.example.invalid/me/notes.git"
sync >/dev/null
shown=$(user_gql "query { discover { meetings { timeline { vault { remote } } } } }" | jq -r .data.discover.meetings.timeline.vault.remote)
check "the page shows it without the user and token ($shown)" test "$shown" = "https://git.example.invalid/me/notes.git"
check "nor did the log have the token" bash -c "! grep -q s3cret-token '$T/sync.log'"
git -C "$OLLO_NOTES" remote set-url origin "$real"
sync >/dev/null

echo "15. a request the app no longer expects is not synced"
echo "a late note" >"$OLLO_NOTES/late.md"
rm -f "$OLLO_STATE/sync.done" # as if the job's state was cleared: it reads the last request again
sync >/dev/null
check "the run logged that the app refused to start it" grep -q "the app did not take this sync" "$T/sync.log"
check "and nothing was pushed" bash -c "! git --git-dir='$T/remote.git' ls-tree -r --name-only main | grep -qx late.md"
rm -f "$OLLO_NOTES/late.md"

echo "16. the first sync with a repo that already has commits merges both"
git init -q -b main "$T/seed"
echo "# Our notes" >"$T/seed/README.md"; echo "An idea." >"$T/seed/Ideas.md"
git -C "$T/seed" add -A && git -C "$T/seed" commit -qm "a repo made on the git server"
git clone -q --bare "$T/seed" "$T/remote2.git"
second() { OLLO_NOTES=$T/notes2 OLLO_STATE=$T/state2 "$@"; }
second sync >/dev/null
git -C "$T/notes2" remote add origin "$T/remote2.git"
second sync >/dev/null
check "Sync now is taken" test "$(request_sync)" = -
out=$(second sync)
check "the sync finished ($(vault | jq -c '{state, pulled, pushed, error}'))" grep -q "notes: synced" <<<"$out"
check "this vault has the repo's files" test -f "$T/notes2/README.md" -a -f "$T/notes2/Ideas.md"
check "and the repo has this vault's" bash -c "git --git-dir='$T/remote2.git' ls-tree -r --name-only main | grep -qx Meetings.base"
check "the repo kept its own history" test "$(git --git-dir="$T/remote2.git" log --format=%s main | grep -c "a repo made on the git server")" = 1

echo "17. a recording over the upload limit is refused at once, not retried"
truncate -s $(((1 << 30) + 1)) "$OLLO_INBOX/huge.wav"
sync >/dev/null; sync >/dev/null
check "the app refused it as too big" grep -q "refused (TOO_BIG); moving it to refused" "$T/sync.log"
check "it was moved to refused" test -f "$OLLO_REFUSED/huge.wav" -a ! -e "$OLLO_INBOX/huge.wav"
rm -f "$OLLO_REFUSED/huge.wav" "$OLLO_INBOX/huge.wav"

echo "18. a key command that fails, hangs or prints no key: nothing is sent, and nothing it printed is logged"
cp "$T/clip.wav" "$OLLO_INBOX/keyless.wav"
sync >/dev/null # the run that first sees it
out=$(OLLO_SYNC_KEY_COMMAND=broken-key sync)
check "a failing command is logged with its exit status" grep -q "the sync key command failed (exit 3" <<<"$out"
check "and what it said on stderr" grep -q "broken-key: the vault is locked" <<<"$out"
check "but not what it printed" test "$(grep -c "Leaked output" <<<"$out")" = 0
check "and only once, not once per step" test "$(grep -c "the sync key command" <<<"$out")" = 1
check "the recording stays in the inbox" test -f "$OLLO_INBOX/keyless.wav"
out=$(OLLO_SYNC_KEY_COMMAND='echo "not-a-key $TEST_KEY"' sync)
check "something that is not a key is refused" grep -q "printed something that is not a key" <<<"$out"
check "without logging it" test "$(grep -c -- "$SYNC_KEY" <<<"$out")" = 0
out=$(OLLO_SYNC_KEY_COMMAND=true sync)
check "a command that prints nothing is refused" grep -q "the sync key command printed nothing" <<<"$out"
start=$(date +%s)
out=$(OLLO_SYNC_KEY_TIMEOUT=2 OLLO_SYNC_KEY_COMMAND='sleep 30 | cat' sync)
took=$(($(date +%s) - start))
check "a command that hangs is stopped at the timeout (took $took s)" test "$took" -lt 20
check "and logged as such" grep -q "did not finish within 2 s" <<<"$out"
check "the recording still stays in the inbox" test -f "$OLLO_INBOX/keyless.wav"
out=$(OLLO_SYNC_KEY_FILE=/dev/null sync) || true # it exits 1
check "two key sources at once are refused" grep -q "set exactly one of" <<<"$out"
out=$(OLLO_SYNC_KEY_COMMAND= sync) || true
check "and so is none" grep -q "set exactly one of" <<<"$out"
out=$(OLLO_SYNC_KEY_COMMAND='printf "  %s \r\nsecond line\n" "$TEST_KEY"' sync)
check "the first line, trimmed, is the key: the app knows the recording" grep -q "recording ${SHA:0:12}: the app already has it" <<<"$out"
check "the key never reached the log" test "$(grep -c -- "$SYNC_KEY" "$T/sync.log")" = 0

echo "19. something else on the app's address never gets the sync key"
for mode in wrong none; do
    rm -f "$T/fake-5403.log"
    fake 5403 "$mode" "$SYNC_KEY"; FAKE=$!
    cp "$T/clip.wav" "$OLLO_INBOX/squatted.wav"
    out=$(OLLO_URL=http://127.0.0.1:5403/trax/graphql OLLO_STATE=$T/state-fake; export OLLO_URL OLLO_STATE; sync; sync)
    kill $FAKE; wait $FAKE 2>/dev/null || true
    check "a stand-in with $([ $mode = wrong ] && echo "the wrong proof" || echo "no /identity") got no key ($(grep -c key=yes "$T/fake-5403.log" || true) requests had it)" \
        test "$(grep -c key=yes "$T/fake-5403.log" || true)" = 0
    check "and the run said why" grep -q "did not prove it holds the sync key" <<<"$out"
done
check "the recording stayed in the inbox" test -f "$OLLO_INBOX/squatted.wav"
rm -f "$OLLO_INBOX/squatted.wav"

echo "20. the log names recordings and meetings by their hash, never by file name or title"
named=$(grep -iE "standup|spaced|keyless|huge\.wav|squatted|From another copy|Back again|My title|Their title" "$T/sync.log" | head -3 || true)
check "no file name or title in it${named:+: $named}" test -z "$named"

echo
echo "$pass passed, $fail failed"
grep -iE "\b(fail|exception)" "$T/host.log" | grep -v "FailedLogin\|test" | head -5 || true
[ "$fail" = 0 ] && rm -rf "$T"
[ "$fail" = 0 ]
