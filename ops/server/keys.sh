#!/bin/bash
# ---------------------------------------------------------------------------
# Writes the Ollo pod's secrets on your server from 1Password (the first time, and after rotating the keys there),
# then runs install.sh as podstacks, which (re)starts the pod, so it also finishes a first install. Run on your Mac,
# with server.env filled in. The sync key, the user key and (with --tailscale) an auth key go through ssh's stdin; on
# the server, your account appends the model server's API key (OLLO_LLM_KEY_FILE, if set) and hands all four, on
# stdin, to make-secrets.sh running as podstacks. Nothing is written on the Mac, and no key is ever in argv.
#   bash ops/server/keys.sh               the app's keys
#   bash ops/server/keys.sh --tailscale   also a Tailscale auth key, typed (hidden) at a prompt: the first time, or to
#                                         rejoin the node to the tailnet
# ---------------------------------------------------------------------------
set -euo pipefail
cd "$(dirname "$0")/../.."
. ops/server/settings.sh
VAULT=${OLLO_VAULT:-Private}
HOST=$OLLO_SERVER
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
{
    op read --no-newline "op://$VAULT/Ollo sync key/password"; echo
    op read --no-newline "op://$VAULT/Ollo user key/password"; echo
    printf '%s\n' "$ts"
} | ssh "$HOST" "bash -c '$CHECK{ cat; $APPEND; } |
    ~/.local/bin/podstacks bash /var/lib/podstacks/Ollo/src/ops/server/make-secrets.sh'"
ssh "$HOST" "$P bash /var/lib/podstacks/Ollo/src/ops/server/install.sh" </dev/null
echo "keys written; ollo restarted"
