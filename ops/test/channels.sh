#!/bin/bash
# In the workbench container: bash ops/test/run.sh 'bash ops/test/channels.sh' [how many]
# Loudness of each channel of the newest page recordings in intake.
cd ~/ollo-data/intake
for f in $(ls -t | grep -E '^[0-9a-f]{64}$' | head -${1:-3}); do
    echo "== ${f:0:8} $(stat -c %y "$f" | cut -c1-19) $(ffprobe -v error -show_entries stream=codec_name,channels:format=duration -of csv=p=0 "$f" | tr '\n' ' ')"
    for c in 0 1; do
        echo "   ch$c $(ffmpeg -nostats -i "$f" -af "pan=mono|c0=c$c,volumedetect" -f null - 2>&1 | grep -oE '(mean|max)_volume: [-0-9.inf]+ dB' | tr '\n' ' ')"
    done
done
