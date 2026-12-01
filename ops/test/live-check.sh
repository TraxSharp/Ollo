#!/bin/bash
# In the workbench container: bash ops/test/run.sh 'bash ops/test/live-check.sh'
# Live transcription against a real Release host (port 5401): startLive, 1-s pieces of both sides at real time
# (left: AMI speech 0–20 s; right: other AMI speech 20–40 s), endLive, then the lines with when each arrived.
set -euo pipefail
source /etc/profile.d/proxy.sh
A=${OLLO_RECORDING:-/opt/stt/ami/IS1009c.wav} # a real meeting recording: the ollo_ami volume (docs/development.md)
[ -f "$A" ] || { echo "skipped: no recording at $A (docs/development.md says how to add one)"; exit 0; }
T=$(mktemp -d /tmp/live-e2e.XXXXXX); PORT=5401; URL=http://127.0.0.1:$PORT
KEY=$(head -c 48 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' | head -c 40)
dotnet build ~/Ollo/src/Ollo -c Release -nologo -v q >/dev/null
Ollo__DataRoot=$T/data Ollo__Keys__User=$KEY ASPNETCORE_URLS=$URL ASPNETCORE_ENVIRONMENT=Production \
    dotnet ~/Ollo/src/Ollo/bin/Release/net10.0/Ollo.dll >"$T/host.log" 2>&1 &
HOST=$!; trap 'kill $HOST 2>/dev/null; wait $HOST 2>/dev/null' EXIT
for _ in $(seq 60); do curl -fs "$URL/trax/health" >/dev/null && break; sleep 1; done
ffmpeg -v error -ss 60 -t 20 -i "$A" -af apad=whole_dur=40 -ac 1 -ar 16000 -f s16le "$T/l.raw"
ffmpeg -v error -ss 600 -t 20 -i "$A" -af adelay=20000,apad=whole_dur=40 -ac 1 -ar 16000 -f s16le "$T/r.raw"
ID=$(cat /proc/sys/kernel/random/uuid)
gql() { jq -n --arg q "$1" '{query:$q}' | curl -fsS "$URL/trax/graphql" -H "X-Api-Key: $KEY" -H 'Content-Type: application/json' --data-binary @-; }
echo "start: $(gql "mutation { dispatch { startLive(input: { id: \"$ID\" }) { output { state problem } } } }" | jq -c .data.dispatch.startLive.output)"
echo "audio before start of another id: HTTP $(curl -s -o /dev/null -w %{http_code} -X POST "$URL/live/$(cat /proc/sys/kernel/random/uuid)/audio" -H "X-Api-Key: $KEY" --data-binary @/dev/null)"
t0=$(date +%s.%N); seen=0
for s in $(seq 0 39); do
    dd if="$T/l.raw" bs=32000 skip=$s count=1 status=none >"$T/p"; dd if="$T/r.raw" bs=32000 skip=$s count=1 status=none >>"$T/p"
    r=$(curl -fsS -X POST "$URL/live/$ID/audio?after=$seen" -H "X-Api-Key: $KEY" --data-binary @"$T/p")
    n=$(jq '.lines|length' <<<"$r")
    if [ "$n" -gt 0 ]; then
        now=$(echo "$(date +%s.%N) - $t0" | bc)
        jq -r --arg now "$now" '.lines[] | "  shown at \($now|tonumber|floor)s  [\(.start|floor)-\(.end|floor)s] \(.speaker): \(.text[0:60])"' <<<"$r"
        seen=$((seen + n))
    fi
    sleep 0.95
done
echo "end:   $(gql "mutation { dispatch { endLive(input: { id: \"$ID\" }) { output { state problem } } } }" | jq -c .data.dispatch.endLive.output)"
sleep 3
curl -fsS "$URL/live/$ID/lines?after=$seen" -H "X-Api-Key: $KEY" | jq -r '.lines[] | "  after stop [\(.start|floor)-\(.end|floor)s] \(.speaker): \(.text[0:60])"'
echo "audio after end: HTTP $(curl -s -o /dev/null -w %{http_code} -X POST "$URL/live/$ID/audio" -H "X-Api-Key: $KEY" --data-binary @"$T/p")"
grep -iE "\b(fail|exception|error)" "$T/host.log" | head -5 || true
rm -rf "$T"
