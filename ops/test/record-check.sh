#!/bin/bash
# In the workbench container: bash ops/test/run.sh 'bash ops/test/record-check.sh'
# The page's recorder path against a real Release host (port 5401, own data folder), real ffmpeg and models.
# Builds a two-channel opus file like Firefox's: AMI speech on the left for 0–25 s ("you"), other AMI speech on the
# right for 25–55 s ("the call"), then startRecording → PUT /recordings/<sha> → recordingUploaded → transcript.
set -euo pipefail
source /etc/profile.d/proxy.sh
A=${OLLO_RECORDING:-/opt/stt/ami/IS1009c.wav} # a real meeting recording: the ollo_ami volume (docs/development.md)
[ -f "$A" ] || { echo "skipped: no recording at $A (docs/development.md says how to add one)"; exit 0; }
T=$(mktemp -d /tmp/record-e2e.XXXXXX); DATA=$T/data PORT=5401
mkdir -p "$DATA/intake"
KEY=$(head -c 48 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' | head -c 40)
URL=http://127.0.0.1:$PORT
Ollo__DataRoot=$DATA Ollo__Keys__User=$KEY ASPNETCORE_URLS=$URL ASPNETCORE_ENVIRONMENT=Production \
    dotnet ~/Ollo/src/Ollo/bin/Release/net10.0/Ollo.dll >"$T/host.log" 2>&1 &
HOST=$!; trap 'kill $HOST 2>/dev/null; wait $HOST 2>/dev/null' EXIT
for _ in $(seq 60); do curl -fs "$URL/trax/health" >/dev/null && break; sleep 1; done

ffmpeg -v error -y -ss 60 -t 25 -i "$A" -af "apad=whole_dur=55" -ac 1 -ar 48000 "$T/left.wav"
ffmpeg -v error -y -ss 600 -t 30 -i "$A" -af "adelay=25000,apad=whole_dur=55" -ac 1 -ar 48000 "$T/right.wav"
ffmpeg -v error -y -i "$T/left.wav" -i "$T/right.wav" -filter_complex "[0][1]join=inputs=2:channel_layout=stereo[a]" -map "[a]" -c:a libopus -b:a 128k "$T/rec.ogg"
SHA=$(sha256sum "$T/rec.ogg" | cut -d' ' -f1); SIZE=$(stat -c %s "$T/rec.ogg")

gql() { jq -n --arg q "$1" '{query:$q}' | curl -fsS "$URL/trax/graphql" -H "X-Api-Key: $KEY" -H 'Content-Type: application/json' --data-binary @-; }
echo "start:    $(gql "mutation { dispatch { startRecording(input: { fileName: \"Recording test.ogg\", sizeBytes: $SIZE, sha256: \"$SHA\", recordedAt: \"2026-11-29T16:00:00Z\" }) { output { state problem } } } }" | jq -c .data.dispatch.startRecording.output)"
echo "put:      HTTP $(curl -sS -o /dev/null -w '%{http_code}' -X PUT "$URL/recordings/$SHA" -H "X-Api-Key: $KEY" -H 'Content-Type: audio/ogg' --data-binary @"$T/rec.ogg")"
echo "uploaded: $(gql "mutation { dispatch { recordingUploaded(input: { sha256: \"$SHA\" }) { output { state problem } } } }" | jq -c .data.dispatch.recordingUploaded.output)"
for _ in $(seq 150); do
    r=$(gql "query { discover { meetings { transcript(input: { sha256: \"$SHA\" }) { ready lines { start end speaker text } } } } }")
    [ "$(jq -r .data.discover.meetings.transcript.ready <<<"$r")" = true ] && break; sleep 2
done
jq -r '.data.discover.meetings.transcript.lines[] | "\(.start|floor)-\(.end|floor)s  \(.speaker): \(.text[0:70])"' <<<"$r"
grep -iE "\b(fail|exception)" "$T/host.log" | head -5 || true
rm -rf "$T"
