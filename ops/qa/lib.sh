# Shared by the ops/qa scripts (sourced, never run). Everything QA makes is named ollo-qa* or lives in $QA.
QA_ROOT=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
QA="$QA_ROOT/ops/qa/.qa"                 # the QA folder: keys, settings, the inbox and notes, seeded audio (gitignored)
QA_KEY="$QA/user-key"                    # the QA instance's user key: made by up.sh, QA only, never anyone's real key
QA_SYNC_KEY="$QA/sync-key"
QA_ENV="$QA/env"                         # what up.sh found (model, port), for the other scripts
QA_HOME="$QA/home"                       # the sync container's ~/Ollo: inbox/ and notes/ (open notes/ in Obsidian)
QA_BUILDER=ollo-qa
QA_VOLUMES=(ollo-qa_data ollo-qa_keys ollo-qa_synckey)
QA_IMAGES=(ollo-qa-app:latest ollo-qa-sync:latest ollo-qa-egress:latest)

[ ! -f "$QA_ENV" ] || . "$QA_ENV"
export OLLO_QA_PORT=${OLLO_QA_PORT:-5499}
export OLLO_QA_SUBNET=${OLLO_QA_SUBNET:-172.29}
export OLLO_QA_HOME=$QA_HOME
QA_URL="http://127.0.0.1:$OLLO_QA_PORT"

dc() { docker compose -f "$QA_ROOT/ops/qa/compose.yaml" "$@"; }

need_docker() {
    command -v docker >/dev/null && docker info >/dev/null 2>&1 || { echo "Start Docker Desktop first." >&2; exit 1; }
}

need_key() {
    [ -s "$QA_KEY" ] || { echo "No QA instance: run bash ops/qa/up.sh first." >&2; exit 1; }
}

# One GraphQL call to the QA instance with the QA key: gql '<query>' ['<variables json>']. Prints the JSON answer.
# The key goes to curl in a config on stdin, never in argv.
gql() {
    local body vars=${2:-}
    [ -n "$vars" ] || vars='{}'
    body=$(jq -cn --arg q "$1" --argjson v "$vars" '{query: $q, variables: $v}')
    printf 'header = "X-Api-Key: %s"\n' "$(cat "$QA_KEY")" |
        curl -fsS --max-time 60 -K - -H 'Content-Type: application/json' --data-binary "$body" "$QA_URL/trax/graphql"
}

# A one-time sign-in link for a browser: the page's own "Open in Browser" handoff (POST /key-handoff with the user
# key gives a code good once, for 60 seconds; the page trades it for the key and drops it from the address).
signin_link() {
    local code
    code=$(printf 'header = "X-Api-Key: %s"\n' "$(cat "$QA_KEY")" |
        curl -fsS --max-time 10 -K - -X POST "$QA_URL/key-handoff" | jq -r '.code // empty')
    [ -n "$code" ] || { echo "the QA instance did not give a sign-in code" >&2; return 1; }
    echo "$QA_URL/#handoff=$code"
}

# The model server on this Mac, found as ops/docker/local.sh finds it (LM Studio on 1234, else Ollama on 11434, a chat
# model it lists, qwen3.6-35b-a3b if it has it), but preferring a model LM Studio already has loaded. Prints
# "<port>|<model>", or fails when none answers.
find_model() {
    local port ids loaded pick
    for port in 1234 11434; do
        ids=$(curl -fs --max-time 2 "http://127.0.0.1:$port/v1/models" | jq -r '.data[].id' 2>/dev/null | grep -vi embed) || continue
        [ -n "$ids" ] || continue
        loaded=$(curl -fs --max-time 2 "http://127.0.0.1:$port/api/v0/models" 2>/dev/null |
            jq -r '.data[] | select(.state == "loaded" and .type != "embeddings") | .id' 2>/dev/null | head -1 || true)
        pick=${loaded:-$(grep -m1 -E '(^|/)qwen3.6-35b-a3b$' <<<"$ids" || head -1 <<<"$ids")}
        echo "$port|$pick"
        return 0
    done
    return 1
}
