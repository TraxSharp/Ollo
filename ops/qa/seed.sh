#!/bin/bash
# ---------------------------------------------------------------------------
# Test meetings for the QA instance (ops/qa/up.sh): four made-up meetings, spoken by macOS's own voices (`say`), fed in
# the way the page's Import does it (startRecording, PUT /recordings/<sha256>, recordingUploaded) with the QA key, then
# filed (title, date, project) and typed, one after the other, each waiting until it is summarized, so the later ones
# get follow-ups and reversals of the earlier ones:
#   Platform standup (Standup, 3 days ago)        Dana, Marcus, Lucy: yesterday/today/blockers, action items
#   Dana / Marcus 1:1 (1:1, 2 days ago)           feedback, growth, a promise to send something
#   Acme pilot call (Customer call, yesterday)    Erin from Acme: needs, objections, a decision, action items, a question
#   Search planning (Planning, yesterday)         closes the standup's action item, reverses its decision
# Projects: "Platform team" and "Acme account". Audio is made once into ops/qa/.qa/seed (converted with ffmpeg in the
# QA app's image, never on this Mac), so a re-run finds the same recordings and adds nothing twice.
#   bash ops/qa/seed.sh                 make, send, and wait (SEED_TIMEOUT seconds a meeting, default 900)
# ---------------------------------------------------------------------------
set -euo pipefail
. "$(dirname "$0")/lib.sh"
need_docker
need_key
curl -fs --max-time 3 "$QA_URL/trax/health" >/dev/null || { echo "The QA instance isn't answering at $QA_URL: run bash ops/qa/up.sh." >&2; exit 1; }
TIMEOUT=${SEED_TIMEOUT:-900}
SEED="$QA/seed"
mkdir -p "$SEED"

# --- the voices: four of macOS's English ones, whichever are installed -------------------------------------------
voices=$(say -v '?' | sed -E 's/ +[a-z]{2}_[A-Z]{2} +#.*//; s/ *\(.*//' | sort -u)
pick_voice() { # first installed of the names given
    local v
    for v in "$@"; do grep -qx "$v" <<<"$voices" && { echo "$v"; return; }; done
    echo "no English voice among: $* (System Settings > Accessibility > Spoken Content adds them)" >&2; exit 1
}
DANA=$(pick_voice Samantha Kathy Flo Allison)
MARCUS=$(pick_voice Daniel Fred Ralph Albert)
LUCY=$(pick_voice Karen Tessa Moira Flo)
ERIN=$(pick_voice Moira Tessa Rishi Kathy)

# --- the meetings: "voice|line" per turn ---------------------------------------------------------------------------
script_standup() { cat <<EOF
$DANA|Good morning everyone, let's do the platform standup. Marcus, you go first.
$MARCUS|Morning. Yesterday I finished the retry logic for the billing webhooks and got it merged. Today I'm looking at the flaky deploy pipeline. It failed three times this week on the integration step. I'll have it fixed by Thursday.
$DANA|Great, thanks Marcus. Lucy?
$LUCY|Yesterday I wrote the migration for the new audit log table. Today I want to run it against staging, but I'm blocked. I still don't have credentials for the staging database.
$DANA|Okay, I'll get you the staging credentials this morning. That one is on me.
$LUCY|Thanks. Also, for search, are we still keeping Elasticsearch?
$DANA|Yes. We decided last week to keep Elasticsearch for search for now. Let's not reopen that today.
$DANA|For me, yesterday was mostly hiring interviews. Today I'm writing the quarterly planning doc. No blockers. Anything else? No? Okay, thanks everyone.
EOF
}
script_one_on_one() { cat <<EOF
$DANA|Hi Marcus, thanks for making time. How are things going overall?
$MARCUS|Pretty good. The webhook work went well, but I feel like I spend too much time firefighting the deploy pipeline.
$DANA|That's fair. I want to say the webhook retry design was really solid. The way you wrote up the failure cases made the review easy.
$MARCUS|Thanks, that's good to hear. One thing for you: the planning meetings run long, and decisions sometimes get lost. Could we write them down at the end?
$DANA|Good feedback. I'll start ending planning with a written list of decisions.
$MARCUS|Also, I'd like to grow toward leading a project. If search changes next quarter, I'd love to lead that.
$DANA|I'd support that. Let's make it a goal for next quarter. And you asked about the conference budget. I'll send you the details for the conference budget by Friday.
$MARCUS|Perfect. That's all from me.
EOF
}
script_customer() { cat <<EOF
$DANA|Hi Erin, thanks for joining. Lucy is here from our engineering team. We'd love to hear where Acme is with the evaluation.
$ERIN|Thanks Dana. So, our main need is single sign-on. Our security team won't approve any tool without SSO through Okta. We also need to export reports to CSV every week.
$LUCY|SSO with Okta is supported today. CSV export is on our roadmap for January.
$ERIN|Good. Our pain today is that our current tool is slow, and our analysts spend hours copying data by hand.
$ERIN|Honestly, my main concern is price. Your per seat price is higher than what we pay now, and the timing is hard because our budget resets in February.
$DANA|Understood. What if we start with a pilot? Twenty seats, starting January fifteenth, at a reduced pilot price.
$ERIN|That could work. Let's agree on a pilot of twenty seats starting January fifteenth.
$DANA|Great, that's decided then. I'll draft the pilot pricing and send it to you by Wednesday.
$LUCY|And I'll send you our SOC 2 report by Friday, for your security team.
$ERIN|Perfect. One open question: I don't know yet if our legal team needs a data processing agreement. I'll find out.
$DANA|Thanks Erin. Talk soon.
EOF
}
script_planning() { cat <<EOF
$DANA|Okay, search planning. First, a quick follow up. Marcus, how is the deploy pipeline?
$MARCUS|Fixed. The flaky integration step is done, the pipeline has been green for two days.
$DANA|Excellent. Now, search. The goal for next quarter is faster search and less infrastructure to run.
$LUCY|I compared the options. Postgres full text search handles our volume easily, and we could drop the Elasticsearch cluster.
$MARCUS|I agree. Running Elasticsearch costs us a lot of time.
$DANA|Then let's change course. We decided to move search from Elasticsearch to Postgres full text search. Marcus, you'll lead the migration.
$MARCUS|Happy to. In scope is the meetings search and the admin search. Out of scope for now is the analytics search.
$LUCY|The main risk is ranking quality. Users might notice worse results. And we depend on the database upgrade to version sixteen.
$DANA|Okay. Lucy, please write a ranking quality test plan by next Monday. Marcus, draft the migration design doc by next Friday.
$DANA|To close, the decisions: search moves to Postgres, and Marcus leads it. Thanks everyone.
EOF
}

# slug|title|project|type|days ago|hour|minute|script function
MEETINGS="platform-standup|Platform standup|Platform team|standup|3|9|30|script_standup
dana-marcus-1on1|Dana / Marcus 1:1|Platform team|one-on-one|2|16|0|script_one_on_one
acme-pilot-call|Acme pilot call|Acme account|customer-call|1|11|0|script_customer
search-planning|Search planning|Platform team|planning|1|14|0|script_planning"

# --- audio: each turn spoken to a 16 kHz WAV, then joined with short pauses and encoded to .m4a in the app's image --
make_audio() { # slug script-function -> $SEED/<slug>.m4a, once
    local slug=$1 fn=$2 work n=0 voice line
    [ -s "$SEED/$slug.m4a" ] && return 0
    work="$SEED/$slug.parts"
    rm -rf "$work"; mkdir -p "$work"
    while IFS='|' read -r voice line; do
        [ -n "$line" ] || continue
        n=$((n + 1))
        say -v "$voice" --file-format=WAVE --data-format=LEI16@16000 -o "$work/$(printf %03d $n).wav" "$line"
    done < <("$fn")
    docker run --rm --network none --read-only --tmpfs /tmp -u "$(id -u):$(id -g)" -v "$work:/w" -w /w \
        --entrypoint sh ollo-qa-app:latest -c '
        set -e
        ffmpeg -loglevel error -f lavfi -i anullsrc=r=16000:cl=mono -t 0.7 -c:a pcm_s16le /tmp/gap.wav
        for f in [0-9]*.wav; do printf "file /w/%s\nfile /tmp/gap.wav\n" "$f"; done >/tmp/list.txt
        ffmpeg -loglevel error -f concat -safe 0 -i /tmp/list.txt -ac 1 -ar 16000 -c:a aac -b:a 64k \
            -map_metadata -1 -fflags +bitexact -flags:a +bitexact out.m4a'
    mv "$work/out.m4a" "$SEED/$slug.m4a"
    rm -rf "$work"
}

# --- the app ------------------------------------------------------------------------------------------------------
TIMELINE='{ discover { meetings { timeline { meetings { sha256 state title projectKey meetingType } projects { key name } models { role connected } } } } }'
timeline() { gql "$TIMELINE" | jq '.data.discover.meetings.timeline'; }
dispatch() { # mutation-name input-type input-json -> output json; fails on a GraphQL error
    local answer
    answer=$(gql "mutation(\$input: $2!) { dispatch { $1(input: \$input) { output { state problem } } } }" "$(jq -cn --argjson i "$3" '{input: $i}')")
    if jq -e '.errors' <<<"$answer" >/dev/null; then echo "$1 failed: $(jq -c '.errors' <<<"$answer")" >&2; return 1; fi
    jq -c ".data.dispatch.$1.output" <<<"$answer"
}
project_key() { # name -> key, made if there is none
    local key
    key=$(timeline | jq -r --arg n "$1" '.projects[] | select(.name == $n) | .key' | head -1)
    if [ -z "$key" ]; then
        key=$(gql 'mutation($input: CreateProjectInput!) { dispatch { createProject(input: $input) { output { key problem } } } }' \
            "$(jq -cn --arg n "$1" '{input: {name: $n}}')" | jq -r '.data.dispatch.createProject.output.key // empty')
        [ -n "$key" ] || { echo "could not make the project $1" >&2; exit 1; }
    fi
    echo "$key"
}
upload() { # sha256 file
    local status
    status=$(printf 'header = "X-Api-Key: %s"\n' "$(cat "$QA_KEY")" |
        curl -sS --max-time 120 -K - -o /dev/null -w '%{http_code}' -X PUT -H 'Content-Type: audio/mp4' \
            --data-binary "@$2" "$QA_URL/recordings/$1")
    case $status in 204 | 409) ;; *) echo "upload of $2 failed: HTTP $status" >&2; exit 1 ;; esac
}

# up.sh found a model server: wait for summaries. Otherwise transcripts are all there will be.
if [ "${OLLO_QA_MODEL_FOUND:-no}" = yes ]; then GOAL=Summarized; else
    GOAL=Transcribed
    echo "Note: up.sh found no model server, so this waits for transcripts only (summaries wait for a model)."
fi

wait_for() { # sha256 title
    local start=$SECONDS state last=""
    while :; do
        state=$(timeline 2>/dev/null | jq -r --arg s "$1" '.meetings[] | select(.sha256 == $s) | .state' 2>/dev/null) ||
            state="(not answering)"
        [ "$state" = "$last" ] || { printf '\n  %s: %s ' "$2" "$state"; last=$state; }
        case $state in
            Summarized) echo; return 0 ;;
            Transcribed) [ "$GOAL" = Transcribed ] && { echo; return 0; } ;;
            SummarizeFailed | TranscribeFailed | Cancelled | Discarded)
                echo; echo "$2 ended $state: docker logs ollo-qa-app" >&2; return 1 ;;
        esac
        [ $((SECONDS - start)) -lt "$TIMEOUT" ] || { echo; echo "$2 still $state after ${TIMEOUT}s" >&2; return 1; }
        printf '.'; sleep 10
    done
}

echo "Voices: Dana=$DANA, Marcus=$MARCUS, Lucy=$LUCY, Erin=$ERIN"
while IFS='|' read -r slug title project type days hour minute fn; do
    make_audio "$slug" "$fn"
    file="$SEED/$slug.m4a"
    sha=$(shasum -a 256 "$file" | cut -c1-64)
    size=$(stat -f %z "$file")
    state=$(timeline | jq -r --arg s "$sha" '.meetings[] | select(.sha256 == $s) | .state')
    if [ -n "$state" ] && [ "$state" != Announced ]; then
        echo "$title: already there ($state)"
        wait_for "$sha" "$title"
        continue
    fi
    key=$(project_key "$project")
    at=$(date -u -r "$(date -v-"${days}"d -v"${hour}"H -v"${minute}"M -v0S +%s)" +%Y-%m-%dT%H:%M:%SZ)
    echo "$title: sending ($((size / 1024)) KB, $project, $type)"
    dispatch startRecording StartRecordingInput \
        "$(jq -cn --arg f "$title.m4a" --argjson n "$size" --arg s "$sha" --arg at "$at" \
            '{fileName: $f, sizeBytes: $n, sha256: $s, recordedAt: $at, imported: true}')" >/dev/null
    dispatch setMeetingType SetMeetingTypeCommandInput "$(jq -cn --arg s "$sha" --arg t "$type" '{sha256: $s, type: $t}')" >/dev/null
    upload "$sha" "$file"
    dispatch recordingUploaded RecordingUploadedInput "$(jq -cn --arg s "$sha" '{sha256: $s}')" >/dev/null
    out=$(dispatch editMeeting EditMeetingInput \
        "$(jq -cn --arg s "$sha" --arg t "$title" --arg at "$at" --arg p "$key" '{sha256: $s, title: $t, recordedAt: $at, projectKey: $p, tags: []}')")
    [ "$(jq -r '.problem // empty' <<<"$out")" = "" ] || echo "  filing it said: $out" >&2
    wait_for "$sha" "$title"
done <<<"$MEETINGS"

echo
echo "Seeded. The meetings now:"
timeline | jq -r '.meetings[] | "  \(.state)\t\(.meetingType // "-")\t\(.title)"'
