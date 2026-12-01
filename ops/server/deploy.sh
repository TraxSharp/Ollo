#!/bin/bash
# ---------------------------------------------------------------------------
# Deploys Ollo to your server, where it runs as podstacks, a no-login system user (docs/server.md). Run on your Mac
# from the repository, with server.env filled in (ops/server/server.env.example):
#   1. installs ~/.local/bin/podstacks there (runs a command as podstacks, in its systemd user session);
#   2. copies this checkout to ~podstacks/Ollo/src (tar over ssh; no .git, no build output) and writes the
#      settings (not the keys) to ~podstacks/Ollo/deploy/settings.env;
#   3. builds localhost/ollo-app:current as podstacks (build.sh, through the egress proxy);
#   4. installs the pod's files and units and restarts it, as podstacks (install.sh). The first time, this stops at
#      "no secrets.yaml yet": run ops/server/keys.sh --tailscale next, which finishes it.
# Nothing here runs project code on the Mac. Remote commands are plain words or bash reading a script from stdin, so
# they work whatever the server account's shell is.
#   bash ops/server/deploy.sh            all four
#   bash ops/server/deploy.sh --no-build copy and reinstall only
# ---------------------------------------------------------------------------
set -euo pipefail
cd "$(dirname "$0")/../.."
. ops/server/settings.sh
HOST=$OLLO_SERVER

ssh "$HOST" 'mkdir -p ~/.local/bin; cat > ~/.local/bin/podstacks; chmod 0755 ~/.local/bin/podstacks' <ops/server/podstacks
# macOS's tar (bsdtar) packs extended attributes and ._ AppleDouble files unless told not to; GNU tar (Linux, CI)
# packs neither and doesn't know --no-mac-metadata.
MAC_TAR=()
tar --version 2>/dev/null | grep -q bsdtar && MAC_TAR=(--no-xattrs --no-mac-metadata)
COPYFILE_DISABLE=1 tar ${MAC_TAR[@]+"${MAC_TAR[@]}"} --exclude bin --exclude obj --exclude node_modules \
    --exclude wwwroot --exclude .git --exclude TestResults --exclude .env --exclude server.env --exclude .DS_Store \
    --exclude ./mac/.build --exclude ./mac/build \
    -cf - . |
    ssh "$HOST" "$P bash -c 'set -e; R=~/Ollo; mkdir -p \$R; rm -rf \$R/src.new; mkdir \$R/src.new; tar -xf - -C \$R/src.new; rm -rf \$R/src; mv \$R/src.new \$R/src'"
printf '%s\n' "TS_TAG=$OLLO_TS_TAG" "TS_HOSTNAME=$OLLO_TS_HOSTNAME" "TS_TAILNET=$OLLO_TS_TAILNET" "MODEL=$OLLO_MODEL" \
    "TIMEZONE=$OLLO_TIMEZONE" "THREADS=$OLLO_THREADS" "LIVE_THREADS=$OLLO_LIVE_THREADS" \
    "LLM_PORT=$OLLO_LLM_PORT" "KEEP_AUDIO=$OLLO_KEEP_AUDIO" \
    "DECISION_MODEL=$OLLO_DECISION_MODEL" "EMBEDDING_MODEL=$OLLO_EMBEDDING_MODEL" |
    ssh "$HOST" "$P bash -c 'umask 077; mkdir -p ~/Ollo/deploy; cat > ~/Ollo/deploy/settings.env'"
echo "copied the source and settings to $HOST:~podstacks/Ollo"
[ "${1:-}" = --no-build ] || ssh "$HOST" "$P bash /var/lib/podstacks/Ollo/src/ops/server/build.sh" </dev/null
ssh "$HOST" "$P bash /var/lib/podstacks/Ollo/src/ops/server/install.sh" </dev/null
