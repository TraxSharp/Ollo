#!/bin/bash
# Removes the sync LaunchAgent and its script. Leaves ~/Ollo (recordings, the Obsidian vault), the log and the
# 1Password items, and the server and its data.
set -uo pipefail
launchctl bootout "gui/$(id -u)/net.traxsharp.ollo.sync" 2>/dev/null
rm -f "$HOME/Library/LaunchAgents/net.traxsharp.ollo.sync.plist"
rm -rf "$HOME/Library/Application Support/Ollo"
echo "removed net.traxsharp.ollo.sync"
