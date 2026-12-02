#!/bin/bash
# ---------------------------------------------------------------------------
# Ollo sync, the Mac side (README decision 2). launchd runs it every 30 s.
#
# For each recording in ~/Ollo/inbox that has stopped changing:
#   1. hash it, and send announceMeeting (fileName, sizeBytes, sha256);
#   2. if the app is waiting for it, upload it (PUT /recordings/<sha256>, the sync key) over HTTPS;
#   3. send meetingArrived. The app hashes what landed and refuses HASH_MISMATCH or NOT_IN_INTAKE;
#   4. once the app has it, delete the recording here (OLLO_KEEP_RECORDINGS=1 moves it to ~/Ollo/sent
#      instead). The app deletes its own copy once the transcript is written.
#
# Each move is one trigger on the recording's Meeting machine, and the machine's answer decides what happens
# next. An announce answered DUPLICATE with state Announced means an earlier run stopped before the copy, so
# this run copies again; any later state means the app already has the recording.
#
# Then the Obsidian notes (~/Ollo/notes, open it as a vault): each meeting's note is a move on its Note machine.
#   0. a note for a meeting the app doesn't have (another copy of Ollo recorded it) is sent as noteImported, once,
#      and the app brings the meeting back from it;
#   1. a note you edited (and left alone for NOTE_SETTLE seconds) is copied into the app and sent as noteEdited; the
#      VM files the meeting with your title, date, project, tags, My notes and ticked action items;
#   2. when the app's outbox changed (GET /sync/state, which needs no key, so an idle run never needs it), it asks pendingNotes,
#      copies each offered note, checks its hash, writes it into the vault (renaming the file if its title changed),
#      and says noteFetched. A note you have edited and not yet sent is never overwritten.
#   3. a meeting discarded on the page (withdrawnNotes): its note is deleted from the vault, and the job says
#      noteWithdrawn. A copy of that note put back later is refused (DISCARDED), once.
#
# And the vault's git repo: ~/Ollo/notes is a git repo. Each run reports what is not pushed yet (no network);
# when you press Sync now on the page, the app leaves a request the job reads from its data, and the job commits, merges
# what others pushed (two edits to the same lines: yours stays, theirs is kept beside it as a conflict copy), and
# pushes, with your own git and SSH setup (an SSH agent may ask to use the key, as it does for any git push). Each step is a
# move on the app's Vault machine (reportVault, syncProgress), which the page shows. Nothing happens until the vault
# has a remote: Settings → Notes & Sync → Connect a Repo… in the Mac app, or by hand:
#   git -C ~/Ollo/notes remote add origin <your repo's address>
#
# The app is at OLLO_URL (required): a server over Tailscale with HTTPS, or the app container in the Docker-only
# setup. This job only talks HTTP to it.
# Built only from what macOS ships (bash, curl, jq, shasum, openssl, git). Nothing here is compiled.
#
# The sync key comes from exactly one of:
#   OLLO_SYNC_KEY_STDIN=1      on stdin, once (the Mac app, with the keys in its Keychain or made fresh);
#   OLLO_SYNC_KEY_FILE=<path>  a file (the Docker-only setup's sync container, from its own volume);
#   OLLO_SYNC_KEY_COMMAND=<command>  the first line a command prints, e.g. a password manager's:
#       op read "op://<vault>/Ollo sync key/password"      1Password
#       bw get password "Ollo sync key"                    Bitwarden
#       pass show ollo/sync-key                            pass
#       security find-generic-password -s "Ollo sync key" -w   the macOS Keychain
#     It runs with /bin/sh -c, no stdin, and up to OLLO_SYNC_KEY_TIMEOUT seconds (default 60: an unlock prompt may be
#     waiting), and only on a run that has something to send (a recording, a note fetched or edited, a vault change
#     to report, a sync), so an idle run never asks. Its stderr goes to the log; what it prints never does.
# The key goes to curl through a config read from a pipe, so it never appears in argv. Before it is sent anywhere in a
# run, the app must prove it holds the same key (POST /identity): whatever else answers at OLLO_URL never gets it.
#
# Each note is written readable by you only (0600). The log names recordings and meetings by the first 12 digits of
# their SHA-256, never by file name or title.
# ---------------------------------------------------------------------------
set -euo pipefail
umask 077
# launchd's PATH is short: add Homebrew's places, for git and for a key command's tools.
for dir in /opt/homebrew/bin /usr/local/bin; do
    case ":$PATH:" in *":$dir:"*) ;; *) PATH="$PATH:$dir" ;; esac
done

INBOX=${OLLO_INBOX:-$HOME/Ollo/inbox}
SENT=${OLLO_SENT:-$HOME/Ollo/sent}
KEEP=${OLLO_KEEP_RECORDINGS:-0} # 1: keep each sent recording in $SENT instead of deleting it
REFUSED=${OLLO_REFUSED:-$HOME/Ollo/refused}
STATE=${OLLO_STATE:-$HOME/Ollo/.sync}
URL=${OLLO_URL:?set OLLO_URL to the app, e.g. https://<node>.<tailnet>.ts.net/trax/graphql}
KEY_TIMEOUT=${OLLO_SYNC_KEY_TIMEOUT:-60} # seconds OLLO_SYNC_KEY_COMMAND may take
SETTLE=${OLLO_SETTLE_SECONDS:-60} # a recording must also be this old (by mtime) before it is sent
NOTES=${OLLO_NOTES:-$HOME/Ollo/notes}
# The app's files routes (uploads, notes, the sync state) sit beside its GraphQL endpoint.
BASE=${OLLO_FILES_URL:-${URL%/trax/graphql}}
NOTE_SETTLE=${OLLO_NOTE_SETTLE_SECONDS:-45} # an edited note is sent once it has been left alone this long
AUTO_QUIET=${OLLO_AUTO_SYNC_QUIET_SECONDS:-300} # auto-sync once the vault's changes are this old
AUTO_GAP=${OLLO_AUTO_SYNC_GAP_SECONDS:-600}     # and at most this often (a failed one is not retried sooner)
IMPORT_MOST=${OLLO_IMPORT_PER_RUN:-25}          # notes offered for import in one run (the rest on the next)
# The notes this app has been offered for import (or sent itself), one file per meeting, per app: a vault can be
# used with another copy of Ollo later, which is offered them again. Remove the folder to offer them all again.
IMPORTED="$STATE/imported/$(printf '%s' "$URL" | shasum -a 256 | cut -c1-16)"

log() { printf '%s %s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$*"; }

mkdir -p "$INBOX" "$SENT" "$REFUSED" "$STATE" "$STATE/notes" "$NOTES/Meetings" "$IMPORTED"
# launchd never overlaps two runs of one job; this stops a manual run from overlapping launchd's.
if ! mkdir "$STATE/running" 2>/dev/null; then
    [ -n "$(find "$STATE/running" -maxdepth 0 -mmin +120 2>/dev/null)" ] || exit 0
    log "removing a lock older than two hours"
fi
trap 'rmdir "$STATE/running" 2>/dev/null || true' EXIT

# Exactly one source for the sync key (the header lists them).
sources=0
[ "${OLLO_SYNC_KEY_STDIN:-0}" != 1 ] || sources=$((sources + 1))
[ -z "${OLLO_SYNC_KEY_FILE:-}" ] || sources=$((sources + 1))
[ -z "${OLLO_SYNC_KEY_COMMAND:-}" ] || sources=$((sources + 1))
if [ "$sources" != 1 ]; then
    # A LaunchAgent from before key commands names a 1Password reference instead.
    [ -z "${OLLO_SYNC_KEY_REF:-}" ] || log "OLLO_SYNC_KEY_REF is no longer read: set OLLO_SYNC_KEY_COMMAND to a command that prints the key, e.g. op read \"<that reference>\"" >&2
    log "set exactly one of OLLO_SYNC_KEY_STDIN=1, OLLO_SYNC_KEY_FILE or OLLO_SYNC_KEY_COMMAND for the sync key" >&2
    exit 1
fi

KEY=""
# The Mac app, with the keys in its Keychain or made fresh each launch, hands the sync key over on stdin, once,
# before anything else reads it: never in the environment, the arguments or a file.
if [ "${OLLO_SYNC_KEY_STDIN:-0}" = 1 ]; then
    IFS= read -r KEY || true
    exec </dev/null
fi

# Runs OLLO_SYNC_KEY_COMMAND in its own process group, with no stdin, and stops the whole group after KEY_TIMEOUT
# seconds. Prints what the command prints; fails as it does (143 when stopped).
key_command() {
    local pid watch status=0
    set -m
    /bin/sh -c "$OLLO_SYNC_KEY_COMMAND" </dev/null &
    pid=$!
    set +m
    { sleep "$KEY_TIMEOUT"; kill -TERM -- "-$pid"; } >/dev/null 2>&1 </dev/null &
    watch=$!
    wait "$pid" || status=$?
    kill "$watch" 2>/dev/null || true
    return "$status"
}

b64url() { base64 | tr '+/' '-_' | tr -d '=\n'; }

# HMAC-SHA256 of $2 with the key $1, as unpadded base64url. Worked out from openssl's plain SHA-256, with the key
# padded and mixed in by the shell, so the key is never an argument of any process (`openssl dgst -hmac <key>` would
# put it in the process list).
hmac_sha256() {
    local hex i b x ipad="" opad=""
    hex=$(printf '%s' "$1" | od -An -v -tx1 | tr -d ' \n')
    [ ${#hex} -le 128 ] || hex=$(printf '%s' "$1" | openssl dgst -sha256 -binary | od -An -v -tx1 | tr -d ' \n')
    for ((i = 0; i < 64; i++)); do
        b=0
        [ $((2 * i)) -ge ${#hex} ] || b=$((16#${hex:2*i:2}))
        printf -v x '\\x%02x' $((b ^ 0x36)); ipad+=$x
        printf -v x '\\x%02x' $((b ^ 0x5c)); opad+=$x
    done
    { printf "$opad"; { printf "$ipad"; printf '%s' "$2"; } | openssl dgst -sha256 -binary; } |
        openssl dgst -sha256 -binary | b64url
}

# Asks the app at $1 (an origin) to prove it holds the sync key: it answers HMAC-SHA256(key, "ollo-identity:" + a
# fresh nonce). Sends no key. Fails, with a line on stderr, when the answer is missing or wrong.
prove_identity() {
    local origin=$1 nonce reply proof
    nonce=$(openssl rand 32 | b64url)
    [ ${#nonce} = 43 ] || { log "could not make a nonce with openssl; the sync key was not sent" >&2; return 1; }
    if ! reply=$(jq -n --arg n "$nonce" '{nonce: $n, key: "sync"}' |
        curl -fsS --max-time 15 -H 'Content-Type: application/json' --data-binary @- "$origin/identity" 2>&1); then
        log "the app did not answer at $origin/identity, or did not prove it holds the sync key ($(tail -1 <<<"$reply")); the key was not sent" >&2
        return 1
    fi
    proof=$(jq -r '.proof // empty' <<<"$reply" 2>/dev/null || true)
    if [ -z "$proof" ] || [ "$proof" != "$(hmac_sha256 "$KEY" "ollo-identity:$nonce")" ]; then
        log "the app at $origin did not prove it holds the sync key, so the key was not sent: either something else is listening there, or this sync key is wrong" >&2
        return 1
    fi
}

# The sync key, on first use in a run: from the file or the command (or what came on stdin), once per run (a failure
# too), and only once the app has proved it holds the same key. Only a run that has something to send gets here.
# Each step that needs the key calls this itself before its first $(gql ...), since a key read inside $(...) would be
# gone again afterwards. Messages go to stderr: callers run inside $(...), which would swallow a line on stdout.
# Neither the key nor anything else the command printed is ever logged.
KEY_STATE=unread # unread, then ok or failed
load_key() {
    [ "$KEY_STATE" != ok ] || return 0
    [ "$KEY_STATE" != failed ] || return 1
    KEY_STATE=failed
    if [ -n "$KEY" ]; then
        : # it came on stdin
    elif [ -n "${OLLO_SYNC_KEY_FILE:-}" ]; then
        KEY=$(tr -d '\r\n' <"$OLLO_SYNC_KEY_FILE") && [ -n "$KEY" ] ||
            { log "could not read the sync key from $OLLO_SYNC_KEY_FILE" >&2; KEY=""; return 1; }
    elif [ -n "${OLLO_SYNC_KEY_COMMAND:-}" ]; then
        local out status=0
        out=$(key_command) || status=$?
        if [ "$status" = 143 ]; then
            log "the sync key command did not finish within $KEY_TIMEOUT s (OLLO_SYNC_KEY_COMMAND)" >&2; return 1
        elif [ "$status" != 0 ]; then
            log "the sync key command failed (exit $status; OLLO_SYNC_KEY_COMMAND)" >&2; return 1
        fi
        out=${out%%$'\n'*}
        out=${out%$'\r'}
        out=${out#"${out%%[![:space:]]*}"}
        out=${out%"${out##*[![:space:]]}"}
        if [ -z "$out" ]; then
            log "the sync key command printed nothing (OLLO_SYNC_KEY_COMMAND)" >&2; return 1
        elif ! [[ $out =~ ^[A-Za-z0-9]{32,128}$ ]]; then
            log "the sync key command printed something that is not a key: 32 to 128 letters and digits (OLLO_SYNC_KEY_COMMAND)" >&2; return 1
        fi
        KEY=$out
    else
        log "no sync key came on stdin" >&2
        return 1
    fi
    # The key goes to the GraphQL endpoint and to the files routes beside it: each must prove itself.
    prove_identity "${URL%/trax/graphql}" || { KEY=""; return 1; }
    [ "$BASE" = "${URL%/trax/graphql}" ] || prove_identity "$BASE" || { KEY=""; return 1; }
    KEY_STATE=ok
}
gql() { # $1: the GraphQL document. Prints the response body; fails on a transport error.
    load_key || return 1
    jq -n --arg q "$1" '{query: $q}' |
        curl -sS --max-time 60 --config <(printf 'header = "X-Api-Key: %s"\n' "$KEY") \
            -H 'Content-Type: application/json' --data-binary @- "$URL"
}

# Reads `<field>.output` from a dispatch answer as "state problem errors" (each `-` when absent).
answer() {
    jq -r --arg f "$1" '[
        (.data.dispatch[$f].output.state // "-"),
        (.data.dispatch[$f].output.problem // "-"),
        ([.errors[]? | .extensions.code // .message] | if length == 0 then "-" else join(",") end)
    ] | join(" ")'
}

# A recording the app has: deleted, or kept in $SENT when OLLO_KEEP_RECORDINGS=1.
done_with() {
    if [ "$KEEP" = 1 ]; then move_to "$1" "$SENT"; else rm -f "$1"; fi
}

# Moves $1 into directory $2 without overwriting: a second recording with the same name gets a numbered name.
move_to() {
    local src=$1 dir=$2 name=${1##*/} dest n=1
    dest="$dir/$name"
    while [ -e "$dest" ]; do dest="$dir/${name%.*}-$n.${name##*.}"; n=$((n + 1)); done
    mv "$src" "$dest"
}

# An HTTP call to the app with the sync key (read on first use, as gql does), passed to curl through a pipe.
key_curl() {
    load_key || return 1
    curl -sS --max-time 600 --config <(printf 'header = "X-Api-Key: %s"\n' "$KEY") "$@"
}

# Uploads a recording to the app, which takes it only for an Announced meeting of that size and hash.
upload_recording() { # $1: file, $2: sha256 (already checked to be 64 hex digits)
    local code
    code=$(key_curl -o /dev/null -w '%{http_code}' -T "$1" -H 'Content-Type: application/octet-stream' "$BASE/recordings/$2" </dev/null) || return 1
    [ "$code" = 204 ] || { log "upload: the app answered HTTP $code" >&2; return 1; }
}

# The app's sync state, read without the key: {outbox, request, autosync}. Empty when the app does not answer.
STATE_JSON=""
app_state() {
    [ -n "$STATE_JSON" ] || STATE_JSON=$(curl -fsS --max-time 15 "$BASE/sync/state" </dev/null 2>/dev/null) || STATE_JSON="{}"
    jq -r --arg k "$1" '.[$k] // empty' <<<"$STATE_JSON"
}

send() { # $1: file, $2: its name, $3: its size in bytes
    local f=$1 name=$2 size=$3 sha id reply state problem errors
    sha=$(shasum -a 256 "$f" | cut -d' ' -f1)
    [[ $sha =~ ^[0-9a-f]{64}$ ]] || { log "could not hash a recording in the inbox"; return 1; }
    id=${sha:0:12} # what the log calls it: a file name can say what the meeting was about

    # When it was recorded, for the timeline: the file's creation time (the page can correct it).
    local born=0 recorded=""
    if [ "$(uname)" = Darwin ]; then born=$(stat -f %B "$f"); else born=$(stat -c %W "$f"); fi
    if [ "${born:-0}" -gt 0 ]; then
        if [ "$(uname)" = Darwin ]; then recorded=$(date -u -r "$born" +%Y-%m-%dT%H:%M:%SZ); else recorded=$(date -u -d "@$born" +%Y-%m-%dT%H:%M:%SZ); fi
        recorded=", recordedAt: \"$recorded\""
    fi

    load_key || { log "announce $id: no sync key; it stays in the inbox for the next run"; return 1; }
    reply=$(gql "mutation { dispatch { announceMeeting(input: { fileName: $(jq -n --arg s "$name" '$s'), sizeBytes: $size, sha256: \"$sha\"$recorded }) { output { state problem } } } }") ||
        { log "announce $id: the app did not answer ($URL)"; return 1; }
    read -r state problem errors <<<"$(answer announceMeeting <<<"$reply")"

    if [ "$errors" != "-" ]; then
        log "announce $id: refused ($errors)"
        return 1
    fi
    case "$problem" in
        -) ;;
        DUPLICATE)
            if [ "$state" != Announced ]; then
                log "recording $id: the app already has it ($state); $([ "$KEEP" = 1 ] && echo "moving it to sent" || echo "deleting it here")"
                done_with "$f"
                return 0
            fi
            ;;
        *)
            log "announce $id: refused ($problem); moving it to refused"
            move_to "$f" "$REFUSED"
            return 0
            ;;
    esac

    log "recording $id ($size bytes): uploading it"
    upload_recording "$f" "$sha" || { log "upload $id: it stays in the inbox for the next run"; return 1; }

    reply=$(gql "mutation { dispatch { meetingArrived(input: { sha256: \"$sha\" }) { output { state problem } } } }") ||
        { log "arrived $id: the app did not answer"; return 1; }
    read -r state problem errors <<<"$(answer meetingArrived <<<"$reply")"
    if [ "$errors" != "-" ] || [ "$problem" != "-" ]; then
        log "arrived $id: refused (${problem/#-/}${errors/#-/}); it stays in the inbox for the next run"
        return 1
    fi
    log "recording $id: $state; $([ "$KEEP" = 1 ] && echo "moving it to sent" || echo "deleting it here")"
    done_with "$f"
}

# --- Obsidian notes ------------------------------------------------------------------------------------------
# $STATE/notes/<sha256> holds "<file name>\t<sha256 of the text last written or sent>" for each meeting's note.

hash_of() { shasum -a 256 "$1" | cut -d' ' -f1; }

# The Base (Obsidian's table of notes), written once; yours to change after that.
ensure_base() {
    [ -e "$NOTES/Meetings.base" ] && return 0
    cat >"$NOTES/Meetings.base" <<'BASE'
filters:
  and:
    - file.inFolder("Meetings")
    - file.hasTag("meeting")
properties:
  file.name:
    displayName: Meeting
  note.minutes:
    displayName: Minutes
views:
  - type: table
    name: All meetings
    order:
      - file.name
      - date
      - project
      - tags
      - minutes
      - speakers
      - status
    sort:
      - property: date
        direction: DESC
  - type: table
    name: By project
    groupBy:
      property: project
      direction: ASC
    order:
      - file.name
      - date
      - minutes
      - status
    sort:
      - property: date
        direction: DESC
BASE
}

push_note_edits() {
    local entry sha name known file now code
    for entry in "$STATE/notes"/*; do
        [ -f "$entry" ] || continue
        sha=${entry##*/}
        [[ $sha =~ ^[0-9a-f]{64}$ ]] || continue
        IFS=$'\t' read -r name known <"$entry"
        file="$NOTES/Meetings/$name"
        [ -f "$file" ] || continue
        now=$(hash_of "$file")
        [ "$now" = "$known" ] && continue
        [ $(($(date +%s) - $(date -r "$file" +%s))) -ge "$NOTE_SETTLE" ] || continue

        load_key || return 0
        log "note ${sha:0:12}: sending your edits"
        code=$(key_curl -o /dev/null -w '%{http_code}' -T "$file" -H 'Content-Type: text/markdown' "$BASE/notes-in/$sha" </dev/null) && [ "$code" = 204 ] ||
            { log "note ${sha:0:12}: could not send it to the app"; continue; }
        reply=$(gql "mutation { dispatch { noteEdited(input: { sha256: \"$sha\", hash: \"$now\" }) { output { state problem } } } }") ||
            { log "note ${sha:0:12}: the app did not answer"; continue; }
        read -r state problem errors <<<"$(answer noteEdited <<<"$reply")"
        if [ "$errors" != "-" ] || [ "$problem" != "-" ]; then
            log "note ${sha:0:12}: the app refused your edit (${problem/#-/}${errors/#-/}); it stays as you wrote it"
        fi
        # Sent (or refused for good): not sent again until it changes again.
        printf '%s\t%s\n' "$name" "$now" >"$entry"
    done
}

pull_notes() {
    local outbox seen reply line sha version hash name tmp entry old known dest skipped=0
    outbox=$(app_state outbox)
    seen=$(cat "$STATE/notes.outbox" 2>/dev/null || true)
    [ -n "$outbox" ] && [ "$outbox" != "$seen" ] || return 0

    load_key || return 0
    reply=$(gql "query { discover { meetings { pendingNotes { notes { sha256 version hash fileName } } } } }") ||
        { log "notes: the app did not answer"; return 0; }
    if [ "$(jq -r '[.errors[]?] | length' <<<"$reply")" != 0 ]; then
        log "notes: refused ($(jq -r '[.errors[] | .extensions.code // .message] | join(",")' <<<"$reply"))"
        return 0
    fi
    while IFS=$'\t' read -r sha version hash name; do
        [[ $sha =~ ^[0-9a-f]{64}$ && $hash =~ ^[0-9a-f]{64}$ && $version =~ ^[0-9]+$ ]] || continue
        case "$name" in */* | .* | "" | *[[:cntrl:]]*) log "notes: unsafe file name for $sha"; continue ;; *.md) ;; *) continue ;; esac
        entry="$STATE/notes/$sha"
        old="" known=""
        [ -f "$entry" ] && IFS=$'\t' read -r old known <"$entry"
        # Your unsent edit wins: leave this note for a later run, after the edit is sent.
        if [ -n "$old" ] && [ -f "$NOTES/Meetings/$old" ] && [ "$(hash_of "$NOTES/Meetings/$old")" != "$known" ]; then
            skipped=1
            continue
        fi
        tmp=$(mktemp "$STATE/note.XXXXXX")
        if ! key_curl -f -o "$tmp" "$BASE/notes/$sha" </dev/null || [ "$(hash_of "$tmp")" != "$hash" ]; then
            log "note ${sha:0:12}: it did not copy whole; next run"
            rm -f "$tmp"
            skipped=1
            continue
        fi
        dest="$NOTES/Meetings/$name"
        if [ -n "$old" ] && [ "$old" != "$name" ] && [ -f "$NOTES/Meetings/$old" ] && [ ! -e "$dest" ]; then
            mv "$NOTES/Meetings/$old" "$dest"
        fi
        mv "$tmp" "$dest"
        chmod 0600 "$dest"
        printf '%s\t%s\n' "$name" "$hash" >"$entry"
        : >"$IMPORTED/$sha"
        reply=$(gql "mutation { dispatch { noteFetched(input: { sha256: \"$sha\", version: $version }) { output { state problem } } } }") || true
        log "note ${sha:0:12}: version $version in the vault"
    done < <(jq -r '.data.discover.meetings.pendingNotes.notes[] | [.sha256, (.version|tostring), .hash, .fileName] | @tsv' <<<"$reply")
    [ "$skipped" = 0 ] && printf '%s\n' "$outbox" >"$STATE/notes.outbox"
    return 0
}

# The meeting a note in the vault is for: its frontmatter's `meeting` (quoted or not). Empty for any other note.
meeting_of() { sed -n '2,/^---$/{s/^meeting: *"\{0,1\}\([0-9a-f]\{64\}\)"\{0,1\} *$/\1/p;}' "$1" | head -1; }

# Meetings discarded on the page: their notes leave the vault (and so, at the next sync, the git repo), and the app
# is told (noteWithdrawn), so each is withdrawn once. Asked on every run when the key costs nothing (on stdin, or
# from a file); with a key command, only when the app's outbox changed, so an idle run still never runs it.
withdraw_notes() { # $1: the outbox this run started with
    local reply sha file
    if [ -z "$KEY" ] && [ -z "${OLLO_SYNC_KEY_FILE:-}" ]; then
        [ "$(app_state outbox)" != "$1" ] || return 0
    fi
    load_key || return 0
    reply=$(gql "query { discover { meetings { withdrawnNotes { notes { sha256 } } } } }") || return 0
    if [ "$(jq -r '[.errors[]?] | length' <<<"$reply")" != 0 ]; then
        log "notes: withdrawn notes refused ($(jq -r '[.errors[] | .extensions.code // .message] | join(",")' <<<"$reply"))"
        return 0
    fi
    while IFS= read -r sha; do
        [[ $sha =~ ^[0-9a-f]{64}$ ]] || continue
        for file in "$NOTES/Meetings"/*.md; do
            [ -f "$file" ] && [ "$(meeting_of "$file")" = "$sha" ] || continue
            rm -f "$file"
            log "note ${sha:0:12} withdrawn: the meeting was discarded in the app"
        done
        rm -f "$STATE/notes/$sha"
        reply=$(gql "mutation { dispatch { noteWithdrawn(input: { sha256: \"$sha\" }) { output { state problem } } } }") ||
            { log "note ${sha:0:12}: the app did not answer; it is withdrawn again next run"; continue; }
    done < <(jq -r '.data.discover.meetings.withdrawnNotes.notes[]?.sha256' <<<"$reply")
    return 0
}

# A meeting's note in the vault that this app has never had (recorded by another copy of Ollo, or before a
# reinstall): sent whole, and the app brings the meeting back from it (noteImported). Each note once per app; one it
# already has answers KNOWN, and one discarded there DISCARDED, which are remembered too. Only notes left alone for
# NOTE_SETTLE seconds, so one being written by git or Obsidian waits.
import_notes() {
    local file sha now code reply state problem errors sent=0
    for file in "$NOTES/Meetings"/*.md; do
        [ -f "$file" ] || continue
        [ "$sent" -lt "$IMPORT_MOST" ] || { log "notes: more to offer for import on the next run"; break; }
        sha=$(meeting_of "$file")
        [[ $sha =~ ^[0-9a-f]{64}$ ]] || continue
        [ -e "$IMPORTED/$sha" ] && continue
        [ $(($(date +%s) - $(date -r "$file" +%s))) -ge "$NOTE_SETTLE" ] || continue
        load_key || return 0
        sent=$((sent + 1))
        now=$(hash_of "$file")
        code=$(key_curl -o /dev/null -w '%{http_code}' -T "$file" -H 'Content-Type: text/markdown' "$BASE/notes-in/$sha" </dev/null) && [ "$code" = 204 ] ||
            { log "note ${sha:0:12}: could not offer it for import; next run"; continue; }
        reply=$(gql "mutation { dispatch { noteImported(input: { sha256: \"$sha\", hash: \"$now\" }) { output { state problem } } } }") ||
            { log "note ${sha:0:12}: the app did not answer; next run"; continue; }
        read -r state problem errors <<<"$(answer noteImported <<<"$reply")"
        if [ "$errors" != "-" ]; then
            log "note ${sha:0:12}: import refused ($errors); next run"
            continue
        fi
        case "$problem" in
            -) log "note ${sha:0:12}: brought the meeting back from the note" ;;
            KNOWN) ;;
            DISCARDED) log "note ${sha:0:12}: the meeting was discarded in the app; not imported" ;;
            *) log "note ${sha:0:12}: not imported ($problem)" ;;
        esac
        : >"$IMPORTED/$sha"
    done
}

# --- The vault's git repo ----------------------------------------------------------------------------------
GIT=${OLLO_GIT:-git}
vault_git() { "$GIT" -C "$NOTES" "$@" </dev/null; }

ensure_repo() {
    command -v "$GIT" >/dev/null || return 1
    [ -d "$NOTES/.git" ] && return 0
    vault_git init -q -b main || return 1
    [ -e "$NOTES/.gitignore" ] || printf '%s\n' '.obsidian/workspace*.json' '.obsidian/cache' '.trash/' '.DS_Store' >"$NOTES/.gitignore"
    log "notes: the vault is a git repo now ($NOTES); add a remote to sync it"
}

# Files not on the remote yet (uncommitted, or committed and not pushed), one per line.
unpushed_files() {
    {
        vault_git status --porcelain=v1 --untracked-files=all | sed -E 's/^...//; s/^"(.*)"$/\1/; s/.* -> //'
        if vault_git rev-parse -q --verify '@{u}' >/dev/null 2>&1; then
            vault_git diff --name-only '@{u}..HEAD'
        else
            vault_git ls-files
        fi
    } | sort -u
}

# The meetings (their notes' `meeting` property) among those files, as a JSON array.
meetings_in() {
    local f
    while IFS= read -r f; do
        case "$f" in Meetings/*.md) [ -f "$NOTES/$f" ] && sed -nE 's/^meeting: "?([0-9a-f]{64})"?$/\1/p' "$NOTES/$f" | head -1 ;; esac
        true # a file that is gone (renamed or deleted) names no meeting
    done | jq -R . | jq -sc 'map(select(length > 0)) | unique'
}

# A remote's address as it may be shown or reported: any user and password (an https token) taken out. An scp-style
# address (git@host:path) is left as it is: its user is not a secret.
NO_USERINFO='s#([A-Za-z][A-Za-z0-9+.-]*://)[^/@[:space:]]*@#\1#g'
origin_shown() { vault_git remote get-url origin 2>/dev/null | sed -E "$NO_USERINFO" || true; }

report_vault() {
    local remote files changed count signature last
    remote=$(origin_shown)
    files=$(unpushed_files)
    count=$(grep -c . <<<"$files" || true)
    changed=$(meetings_in <<<"$files")
    signature=$(printf '%s|%s|%s' "$remote" "$count" "$changed" | shasum -a 256 | cut -c1-32)
    last=$(cat "$STATE/vault.reported" 2>/dev/null || true)
    # Only a change is reported: each report needs the key, and a key command may have to ask for it.
    [ "$signature" = "$last" ] && return 0
    load_key || return 0
    reply=$(gql "mutation { dispatch { reportVault(input: { remote: $(jq -n --arg r "$remote" 'if $r == "" then null else $r end'), changed: $changed, changedFiles: $count }) { output { state problem } } } }") ||
        return 0
    # Refused while a sync is under way (NO_TRANSITION): reported again next run.
    [ "$(answer reportVault <<<"$reply" | cut -d' ' -f2)" = "-" ] && printf '%s\n' "$signature" >"$STATE/vault.reported"
    return 0
}

progress() { # $1: request id, $2: step, $3: extra input fields. Prints "-" when taken, else why not; fails when unanswered.
    local reply state problem errors
    reply=$(gql "mutation { dispatch { syncProgress(input: { requestId: \"$1\", step: \"$2\"${3:-} }) { output { state problem } } } }") || return 1
    read -r state problem errors <<<"$(answer syncProgress <<<"$reply")"
    if [ "$problem" != "-" ]; then echo "$problem"; else echo "$errors"; fi
}

git_sync() { # prints "pulled pushed head" then one conflicted path per line; fails with git's output on stderr
    local before pulled=0 pushed f copy stamp
    vault_git add -A || return 1
    if ! vault_git diff --cached --quiet; then
        vault_git commit -q -m "Ollo: notes, $(date '+%Y-%m-%d %H:%M')" || return 1
    fi
    vault_git fetch -q origin || return 1
    local conflicts=()
    if vault_git rev-parse -q --verify origin/main >/dev/null; then
        pulled=$(vault_git rev-list --count HEAD..origin/main 2>/dev/null || echo 0)
        # A vault made here and a repo made on the git server (a README, or another Mac's vault) share no history the
        # first time; they are merged all the same, file by file.
        local unrelated=()
        vault_git merge-base HEAD origin/main >/dev/null 2>&1 || unrelated=(--allow-unrelated-histories)
        if [ "$pulled" -gt 0 ] && ! vault_git merge -q --no-edit ${unrelated[@]+"${unrelated[@]}"} origin/main >&2; then
            stamp=$(date '+%Y-%m-%d %H.%M')
            while IFS= read -r -d '' f; do
                copy="${f%.md} (conflict $stamp).md"
                vault_git show ":3:$f" >"$NOTES/$copy" 2>/dev/null && conflicts+=("$f")
                vault_git checkout --ours -- "$f" 2>/dev/null || true
            done < <(vault_git diff --name-only --diff-filter=U -z)
            vault_git add -A && vault_git commit -q --no-edit || return 1
        fi
        pushed=$(vault_git rev-list --count origin/main..HEAD)
    else
        pushed=$(vault_git rev-list --count HEAD 2>/dev/null || echo 0)
    fi
    vault_git push -q -u origin HEAD:main || return 1
    printf '%s %s %s\n' "$pulled" "$pushed" "$(vault_git rev-parse HEAD)"
    [ ${#conflicts[@]} -eq 0 ] || printf '%s\n' "${conflicts[@]}"
}

sync_if_requested() {
    local request started out err head pulled pushed conflicts files
    request=$(app_state request)
    [[ $request =~ ^[0-9a-f]{32}$ ]] || return 0
    [ "$request" = "$(cat "$STATE/sync.done" 2>/dev/null || true)" ] && return 0
    # The app must take the start: a request it gave up on (unanswered for too long) or one already done is not run,
    # since the page would never hear how it went.
    load_key || return 0
    started=$(progress "$request" started) || { log "notes: the app did not answer; the sync waits for the next run"; return 0; }
    printf '%s\n' "$request" >"$STATE/sync.done" # taken: a failure is reported, not retried every run
    if [ "$started" != "-" ]; then
        log "notes: the app did not take this sync ($started); not syncing"
        return 0
    fi
    if [ -z "$(vault_git remote get-url origin 2>/dev/null || true)" ]; then
        progress "$request" failed ", error: \"The vault has no remote yet. Connect a repo in Settings → Notes & Sync, or run: git -C ~/Ollo/notes remote add origin <your repo's address>\"" >/dev/null || true
        return 0
    fi
    log "notes: syncing the vault with $(origin_shown)"
    err=$(mktemp "$STATE/git.XXXXXX")
    if out=$(git_sync 2>"$err"); then
        read -r pulled pushed head <<<"$(head -1 <<<"$out")"
        conflicts=$(tail -n +2 <<<"$out" | jq -R . | jq -sc 'map(select(length > 0))')
        files=$(unpushed_files)
        progress "$request" finished ", head: \"$head\", pulled: ${pulled:-0}, pushed: ${pushed:-0}, conflicts: $conflicts, changed: $(meetings_in <<<"$files"), changedFiles: $(grep -c . <<<"$files" || true)" >/dev/null || true
        log "notes: synced (pulled $pulled, pushed $pushed, conflicts $(jq length <<<"$conflicts"))"
        rm -f "$STATE/vault.reported"
    else
        log "notes: sync failed: $(tail -3 "$err" | sed -E "$NO_USERINFO" | tr '\n' ' ')"
        progress "$request" failed ", error: $(tail -c 1500 "$err" | sed -E "$NO_USERINFO" | jq -Rs .)" >/dev/null || true
    fi
    rm -f "$err"
}

# Auto-sync: once every unpushed change in the vault is AUTO_QUIET old, ask the app for a sync (the same request
# as Sync now, marked automatic); sync_if_requested then runs it. Off when the page's switch is off (the app's
# notes/autosync file), or with OLLO_AUTO_SYNC=off.
auto_sync() {
    local setting files newest f t last now
    [ "${OLLO_AUTO_SYNC:-on}" = off ] && return 0
    setting=$(app_state autosync)
    [ "$setting" = off ] && return 0
    [ -n "$(vault_git remote get-url origin 2>/dev/null || true)" ] || return 0
    files=$(unpushed_files)
    [ -n "$files" ] || return 0
    now=$(date +%s)
    newest=0
    while IFS= read -r f; do
        [ -e "$NOTES/$f" ] || continue
        t=$(date -r "$NOTES/$f" +%s)
        [ "$t" -gt "$newest" ] && newest=$t
    done <<<"$files"
    [ $((now - newest)) -ge "$AUTO_QUIET" ] || return 0
    last=$(cat "$STATE/autosync.last" 2>/dev/null || echo 0)
    [ $((now - last)) -ge "$AUTO_GAP" ] || return 0
    load_key || return 0
    printf '%s\n' "$now" >"$STATE/autosync.last"
    reply=$(gql "mutation { dispatch { requestAutoSync(input: {}) { output { state problem } } } }") || return 0
    if [ "$(answer requestAutoSync <<<"$reply" | cut -d' ' -f2)" = "-" ]; then
        log "notes: auto-sync ($(grep -c . <<<"$files") changed files, quiet for $(((now - newest) / 60)) min)"
        sync_if_requested || true
    fi
}

ensure_base
outbox_seen=$(cat "$STATE/notes.outbox" 2>/dev/null || true)
push_note_edits || true
pull_notes || true
withdraw_notes "$outbox_seen" || true
import_notes || true
if ensure_repo; then
    sync_if_requested || true
    auto_sync || true
    report_vault || true
fi

# --- Recordings ---------------------------------------------------------------------------------------------
now=$(date +%s)
shopt -s nullglob
for f in "$INBOX"/*; do
    [ -f "$f" ] || continue
    name=${f##*/}
    case "$name" in .* | *.download | *.part | *.crdownload | *.tmp) continue ;; esac

    # Stable means the same size and mtime as on the last run, and at least SETTLE seconds old.
    size=$(wc -c <"$f" | tr -d ' ')
    mtime=$(date -r "$f" +%s)
    seen="$STATE/$(printf '%s' "$name" | shasum -a 256 | cut -c1-32).seen"
    previous=$(cat "$seen" 2>/dev/null || true)
    printf '%s %s\n' "$size" "$mtime" >"$seen"
    [ "$previous" = "$size $mtime" ] || continue
    [ $((now - mtime)) -ge "$SETTLE" ] || continue
    [ "$size" -gt 0 ] || continue

    send "$f" "$name" "$size" && rm -f "$seen" || true
done

# Forget files that have left the inbox.
for seen in "$STATE"/*.seen; do
    [ "$(find "$seen" -mmin +60)" ] && rm -f "$seen"
done
exit 0
