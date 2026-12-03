#!/bin/bash
# ---------------------------------------------------------------------------
# The decision-model evaluation (docs/development.md#the-decision-model-evaluation): Ollo's live questions, labelled
# (src/Ollo/tests/Ollo.Tests/Eval/live-decisions.json), put to the models of a model server on this Mac through Ollo's
# own trains, deciders and batches, in the test workbench. Not part of the tests or CI: it needs the model server, and
# takes a few minutes per model.
#
#   bash ops/test/decision-eval.sh                                   today's path: the chat model answers
#   bash ops/test/decision-eval.sh qwen/qwen3.5-4b google/gemma-4-e4b   each as Ollo:DecisionChatModel
#   OLLO_EVAL_CHAT_MODEL=qwen/qwen3.6-35b-a3b   the chat model (Ollo:Model); naming it above is today's path
#   OLLO_EVAL_MODES=tick,single                 some modes only (tick, full, small, single; default all)
#   OLLO_EVAL_SCENES=standup-cert,planning-risk some scenes only
#   OLLO_EVAL_PORT=1234                         the model server's port on this Mac (LM Studio 1234, Ollama 11434)
#   OLLO_EVAL_TAG=strict                        a word added to each model's name, to keep a variant's results apart
#   OLLO_EVAL_FRESH=1                           start the report over instead of adding to it
#
# Load the models in the model server first, with room for a tick's questions (LM Studio:
# `lms load qwen/qwen3.5-4b --context-length 16384`); this loads, unloads and downloads nothing.
# Results: TestResults/decision-eval/<model>.json, one per model (a model run again replaces its own), and report.md,
# written from every JSON there.
#
# The workbench reaches only the proxy's build allowlist, and the shared proxy lets only the app network reach the model
# server, so this starts a proxy of its own (the same image and squid.conf), on a network of its own, given
# host.docker.internal's IPv4 address only (as ops/docker/local.sh does), both named ${OLLO_EVAL_NAME:-ollo-eval}-*, and
# removes both, and its test container, at the end.
# ---------------------------------------------------------------------------
set -euo pipefail
cd "$(dirname "$0")/../.."
NAME=${OLLO_EVAL_NAME:-ollo-eval}
SUBNET=${OLLO_EVAL_SUBNET:-172.28}
PORT=${OLLO_EVAL_PORT:-1234}
CHAT=${OLLO_EVAL_CHAT_MODEL:-qwen/qwen3.6-35b-a3b}
[ $# -gt 0 ] || set -- "$CHAT"
MODELS=$(IFS=,; echo "$*")
MODES=${OLLO_EVAL_MODES:-} SCENES=${OLLO_EVAL_SCENES:-} TAG=${OLLO_EVAL_TAG:-}
# They go into the command the workbench runs: names only.
for value in "$NAME" "$MODELS" "$CHAT" "$MODES" "$SCENES" "$TAG" "$PORT" "$SUBNET"; do
    if ! [[ "$value" =~ ^[A-Za-z0-9._:/,@-]*$ ]]; then
        echo "Not a name: $value" >&2
        exit 2
    fi
done
[ -z "${OLLO_EVAL_FRESH:-}" ] || rm -rf TestResults/decision-eval

docker compose build -q egress
GATEWAY=$(docker run --rm --network none --add-host host.docker.internal:host-gateway \
    --entrypoint cat ollo-egress:latest /etc/hosts | awk '$2 == "host.docker.internal" && $1 ~ /^[0-9.]+$/ { print $1; exit }')
cleanup() {
    docker rm -f "$NAME-egress" >/dev/null 2>&1 || true
    docker network rm "$NAME-models" >/dev/null 2>&1 || true
}
trap cleanup EXIT
cleanup
docker network create --internal --subnet "$SUBNET.10.0/24" "$NAME-models" >/dev/null
docker run -d --name "$NAME-egress" --read-only --cap-drop ALL --security-opt no-new-privileges:true \
    --tmpfs /tmp --tmpfs /var/spool/squid --tmpfs /run -e OLLO_SUBNET="$SUBNET" \
    --add-host "host.docker.internal:${GATEWAY:-host-gateway}" ollo-egress:latest >/dev/null
docker network connect --ip "$SUBNET.10.2" "$NAME-models" "$NAME-egress"

OLLO_TEST_NETWORK="$NAME-models" OLLO_TEST_CONTAINER="$NAME-test" \
    bash ops/test/run.sh --in TestResults/decision-eval --out TestResults/decision-eval \
    "OLLO_EVAL_PROXY=http://$SUBNET.10.2:3128 OLLO_EVAL_URL=http://host.docker.internal:$PORT/v1 OLLO_EVAL_CHAT_MODEL=$CHAT \
     OLLO_EVAL_MODELS=$MODELS OLLO_EVAL_MODES=$MODES OLLO_EVAL_SCENES=$SCENES OLLO_EVAL_TAG=$TAG bash ops/test/decision-eval-run.sh"
echo "Report: TestResults/decision-eval/report.md"
