#!/bin/bash
# ---------------------------------------------------------------------------
# Sets up a Mac to use a Ollo server over Tailscale (the app runs on a Linux server: docs/server.md). To run
# everything on this Mac with only Docker instead, use ops/docker/local.sh.
# Run it yourself in Terminal; it may ask 1Password for approval. Nothing here builds or runs project code:
# it installs one shell script (ollo-sync.sh) and a LaunchAgent.
#   OLLO_URL=https://ollo.<your-tailnet>.ts.net bash ops/mac/install.sh
#
#   1. Checks the server answers at OLLO_URL (over Tailscale).
#   2. Makes sure "Ollo sync key" and "Ollo user key" are in 1Password (OLLO_VAULT, default Private).
#      Setting up your own server: missing ones are created (40 random letters and digits, made by 1Password), and
#      ops/server/keys.sh then hands them to the server. Using someone else's: they share the two items with you.
#   3. Makes ~/Ollo (inbox, notes) and installs the LaunchAgent net.traxsharp.ollo.sync: ollo-sync.sh every 30 s
#      (recordings in, Obsidian notes out and edits back, the vault's git sync).
#   Undo: ops/mac/uninstall.sh (it leaves ~/Ollo and the 1Password items alone).
# ---------------------------------------------------------------------------
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
SERVER=${OLLO_URL:-}
SERVER=${SERVER%/}
SERVER=${SERVER%/trax/graphql}
VAULT=${OLLO_VAULT:-Private}
SUPPORT="$HOME/Library/Application Support/Ollo"
AGENTS="$HOME/Library/LaunchAgents"
LOGS="$HOME/Library/Logs"

[[ $SERVER =~ ^https://[A-Za-z0-9.-]+$ ]] || {
    echo "Set OLLO_URL to the server's address, e.g. OLLO_URL=https://ollo.example.ts.net" >&2; exit 1; }
for c in curl jq git shasum op; do
    command -v "$c" >/dev/null || {
        echo "missing $c (op: install the 1Password CLI, or use the Mac app instead, which needs no 1Password;" >&2
        echo "jq ships with macOS 15+)" >&2; exit 1; }
done
if ! curl -fsS --max-time 15 "$SERVER/sync/state" >/dev/null; then
    echo "No answer from $SERVER. Is Tailscale on, and does the tailnet policy let this Mac reach it?" >&2; exit 1
fi
if ! op vault get "$VAULT" </dev/null >/dev/null 2>&1; then
    echo "1Password CLI can't reach vault \"$VAULT\"." >&2
    echo "  Turn on 1Password → Settings → Developer → \"Integrate with 1Password CLI\" (it's per Mac)," >&2
    echo "  check that \`op vault list\` works, or set OLLO_VAULT to your vault's name." >&2
    exit 1
fi
for title in "Ollo sync key" "Ollo user key"; do
    if ! op item get "$title" --vault "$VAULT" >/dev/null 2>&1; then
        op item create --category=password --vault "$VAULT" --title "$title" \
            --generate-password='40,letters,digits' >/dev/null
        echo "created \"$title\" in 1Password ($VAULT): give it to the server with ops/server/keys.sh"
    fi
done

mkdir -p "$SUPPORT" "$AGENTS" "$LOGS" "$HOME/Ollo/inbox" "$HOME/Ollo/notes"
install -m 0755 "$HERE/ollo-sync.sh" "$SUPPORT/ollo-sync.sh"

xml() { sed -e 's/&/\&amp;/g' -e 's/</\&lt;/g' -e 's/>/\&gt;/g' <<<"$1"; }
cat >"$AGENTS/net.traxsharp.ollo.sync.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>Label</key><string>net.traxsharp.ollo.sync</string>
  <key>ProgramArguments</key><array>
    <string>/bin/bash</string><string>$(xml "$SUPPORT/ollo-sync.sh")</string>
  </array>
  <key>EnvironmentVariables</key><dict>
    <key>OLLO_URL</key><string>$(xml "$SERVER/trax/graphql")</string>
    <key>OLLO_SYNC_KEY_REF</key><string>$(xml "op://$VAULT/Ollo sync key/password")</string>
  </dict>
  <key>StartInterval</key><integer>30</integer>
  <key>StandardOutPath</key><string>$(xml "$LOGS/ollo-sync.log")</string>
  <key>StandardErrorPath</key><string>$(xml "$LOGS/ollo-sync.log")</string>
</dict></plist>
PLIST
plutil -lint -s "$AGENTS/net.traxsharp.ollo.sync.plist"
launchctl bootout "gui/$(id -u)/net.traxsharp.ollo.sync" 2>/dev/null || true
launchctl bootstrap "gui/$(id -u)" "$AGENTS/net.traxsharp.ollo.sync.plist"
cat <<MSG
installed.
  The page:   $SERVER/  (in Firefox; paste the "Ollo user key" once)
  Recordings: the page's Record button, or drop audio files in ~/Ollo/inbox
  Notes:      open ~/Ollo/notes as an Obsidian vault; to share it, make it a git repo with a remote
  Log:        ~/Library/Logs/ollo-sync.log
MSG
bash "$HERE/blackhole-check.sh"
