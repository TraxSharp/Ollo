#!/bin/bash
# ---------------------------------------------------------------------------
# Checks for BlackHole 2ch, the virtual audio device that lets the page record the other side of a call (README
# "Recording the call"). If it is missing and Homebrew is there, offers to install it (asks first; brew then asks for
# your password, because it is an audio driver). Run by ops/docker/local.sh and ops/mac/install.sh, or on its own.
# ---------------------------------------------------------------------------
set -uo pipefail
has() { system_profiler SPAudioDataType 2>/dev/null | grep -q "BlackHole 2ch:"; }

if ! has && [ -t 0 ] && command -v brew >/dev/null; then
    echo
    echo "BlackHole 2ch isn't installed. Without it the page records only your microphone, not the call."
    read -rp "Install it now with Homebrew (brew install blackhole-2ch)? [y/N] " yn
    if [[ $yn =~ ^[Yy] ]]; then
        brew install blackhole-2ch && { has || { echo "Restarting Core Audio so it appears (asks for your password)."; sudo killall coreaudiod; sleep 3; }; }
    fi
fi

echo
if has; then
    cat <<'MSG'
BlackHole 2ch: installed. To record a call:
  1. Audio MIDI Setup → + → Create Multi-Output Device: tick your headphones/speakers (first) and BlackHole 2ch.
  2. Set your call app's OUTPUT to that device (Discord: Settings → Voice & Video). Your mic stays its input.
  3. On the page, under Record: "Your mic" = your microphone; "The call" = BlackHole 2ch (not the Multi-Output Device).
MSG
else
    cat <<'MSG'
BlackHole 2ch: not installed, so only your microphone can be recorded. To record the call too, install it
(brew install blackhole-2ch, or https://existential.audio/blackhole/) and follow README "Recording the call".
MSG
fi
