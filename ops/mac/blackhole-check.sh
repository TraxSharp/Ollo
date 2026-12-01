#!/bin/bash
# ---------------------------------------------------------------------------
# Checks for BlackHole 2ch, the virtual audio device that lets the page record the other side of a call
# (docs/recording-calls.md), and says how to set it up. It only looks: it installs nothing and never asks for your
# password. When BlackHole is missing, it prints the commands to run yourself. Run by ops/docker/local.sh, or on its own.
# ---------------------------------------------------------------------------
set -uo pipefail
echo
if system_profiler SPAudioDataType 2>/dev/null | grep -q "BlackHole 2ch:"; then
    cat <<'MSG'
BlackHole 2ch: installed. To record a call:
  1. Audio MIDI Setup → + → Create Multi-Output Device: tick your headphones/speakers (first) and BlackHole 2ch.
  2. Set your call app's OUTPUT to that device (Discord: Settings → Voice & Video). Your mic stays its input.
  3. On the page, under Record: "Your mic" = your microphone; "The call" = BlackHole 2ch (not the Multi-Output Device).
MSG
else
    cat <<'MSG'
BlackHole 2ch: not installed, so only your microphone can be recorded. To record the call too, install it yourself,
with Homebrew:
  brew install blackhole-2ch
or with the installer from https://existential.audio/blackhole/. Then make Core Audio see it (this asks for your
password), or restart the Mac:
  sudo killall coreaudiod
and follow docs/recording-calls.md.
MSG
fi
