#!/bin/bash
# ---------------------------------------------------------------------------
# Writes the Ollo pod's secrets on your server (the first time, and after rotating the keys), then runs install.sh
# as podstacks, which (re)starts the pod, so it also finishes a first install. Run on your Mac, with server.env filled
# in. Each of the app's two keys comes from a command that prints it, when one is set (your password manager's: see
# docs/server.md), or else is typed at a hidden prompt (or read from stdin, one per line: the sync key, then the user
# key):
#   OLLO_SYNC_KEY_COMMAND, OLLO_USER_KEY_COMMAND   e.g. 'pass show ollo/sync-key'; each runs with /bin/sh -c and
#                                                    no stdin, and the first line it prints, trimmed, is the key
# The sync key, the user key and (with --tailscale) an auth key go through ssh's stdin; on the server, your account
# appends the model server's API key (OLLO_LLM_KEY_FILE, if set) and hands all four, on stdin, to make-secrets.sh
# running as podstacks. Nothing is written on the Mac, and no key is ever in argv.
#   bash ops/server/keys.sh               the app's keys
#   bash ops/server/keys.sh --tailscale   also a Tailscale auth key, typed (hidden) at a prompt: the first time, or to
#                                         rejoin the node to the tailnet
# ---------------------------------------------------------------------------
set -euo pipefail
cd "$(dirname "$0")/../.."
. ops/server/settings.sh
HOST=$OLLO_SERVER
# A password manager's command-line tool is often in Homebrew's places, which a short PATH may lack.
for dir in /opt/homebrew/bin /usr/local/bin; do
    case ":$PATH:" in *":$dir:"*) ;; *) PATH="$PATH:$dir" ;; esac
done

# Prints the first line $1 prints, trimmed; fails when it does. What it prints is never shown, only its stderr.
from_command() { # $1: the command, $2: sync or user
    local out status=0
    out=$(/bin/sh -c "$1" </dev/null) || status=$?
    [ "$status" = 0 ] || { echo "the $2 key command failed (exit $status)" >&2; return 1; }
    out=${out%%$'\n'*}
    out=${out%$'\r'}
    out=${out#"${out%%[![:space:]]*}"}
    printf '%s' "${out%"${out##*[![:space:]]}"}"
}
app_key() { # $1: sync or user
    local k command
    if [ "$1" = sync ]; then command=${OLLO_SYNC_KEY_COMMAND:-}; else command=${OLLO_USER_KEY_COMMAND:-}; fi
    if [ -n "$command" ]; then
        k=$(from_command "$command" "$1") || exit 1
    else
        read -rsp "Ollo $1 key: " k || true
        [ ! -t 0 ] || echo >&2
    fi
    [[ $k =~ ^[A-Za-z0-9]{32,128}$ ]] || { echo "the $1 key must be 32 to 128 letters and digits" >&2; exit 1; }
    printf -v "$1" '%s' "$k"
}
app_key sync
app_key user
ts=
if [ "${1:-}" = --tailscale ]; then
    read -rsp "Tailscale auth key (tskey-auth-…): " ts </dev/tty; echo
    [[ $ts =~ ^tskey-[A-Za-z0-9-]+$ ]] || { echo "that is not a Tailscale auth key" >&2; exit 1; }
fi
APPEND="echo" CHECK=""
# A key file that is named but can't be read (renamed, or a typo) stops here, before anything is written: otherwise
# the model server's key would be written empty over the old one.
if [ -n "$OLLO_LLM_KEY_FILE" ]; then
    APPEND="head -1 $OLLO_LLM_KEY_FILE"
    CHECK="[ -r $OLLO_LLM_KEY_FILE ] && [ -s $OLLO_LLM_KEY_FILE ] || { echo \"cannot read the model server key in $OLLO_LLM_KEY_FILE (OLLO_LLM_KEY_FILE)\" >&2; exit 1; }; "
fi
printf '%s\n' "$sync" "$user" "$ts" | ssh "$HOST" "bash -c '$CHECK{ cat; $APPEND; } |
    ~/.local/bin/podstacks bash /var/lib/podstacks/Ollo/src/ops/server/make-secrets.sh'"
ssh "$HOST" "$P bash /var/lib/podstacks/Ollo/src/ops/server/install.sh" </dev/null
echo "keys written; ollo restarted"
