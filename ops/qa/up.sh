#!/bin/bash
# ---------------------------------------------------------------------------
# A throwaway Ollo in Docker for QA, built from this checkout's current tree, fully apart from your own Ollo:
#   compose project ollo-qa (ops/qa/compose.yaml): containers, images, networks and volumes named ollo-qa*;
#   the page on http://127.0.0.1:5499 (OLLO_QA_PORT); networks under 172.29 (OLLO_QA_SUBNET);
#   its data in the ollo-qa_data volume, its inbox and notes in ops/qa/.qa/home (never ~/Ollo);
#   a fresh random user key made here and kept in ops/qa/.qa/user-key (QA only; gitignored).
#
#   bash ops/qa/up.sh             build (10-15 minutes the first time) and start; prints the page, a sign-in link, MCP
#   bash ops/qa/up.sh --no-build  start what was built last
#   bash ops/qa/signin.sh         a new one-time sign-in link (each is good once, for 60 seconds)
#   bash ops/qa/seed.sh           test meetings;  bash ops/qa/down.sh  removes all of it
#
# Summaries use a model server on this Mac if one answers (LM Studio on 1234, else Ollama on 11434), found as
# ops/docker/local.sh finds it; otherwise meetings are transcribed and wait for their summary. Nothing is installed on
# this Mac: every build step runs in Docker, through the same allowlist proxy as the real setup.
# ---------------------------------------------------------------------------
set -euo pipefail
. "$(dirname "$0")/lib.sh"
cd "$QA_ROOT"

BUILD=yes
case "${1:-}" in
    --no-build) BUILD=no ;;
    "") ;;
    *) echo "usage: bash ops/qa/up.sh [--no-build]" >&2; exit 2 ;;
esac
need_docker
command -v jq >/dev/null || { echo "jq is missing (macOS 15 ships it as /usr/bin/jq)." >&2; exit 1; }

if ! docker ps --format '{{.Names}}' | grep -qx ollo-qa-ingress &&
    lsof -nP -iTCP:"$OLLO_QA_PORT" -sTCP:LISTEN >/dev/null 2>&1; then
    echo "Port $OLLO_QA_PORT is in use. Pick another: OLLO_QA_PORT=5498 bash ops/qa/up.sh" >&2
    exit 1
fi

(umask 077 && mkdir -p "$QA" "$QA_HOME/inbox" "$QA_HOME/notes")
chmod 0700 "$QA"

# The keys: 40 random letters and digits each, made once, kept only in the QA folder.
for f in "$QA_KEY" "$QA_SYNC_KEY"; do
    [ -s "$f" ] || (set +o pipefail; umask 077 && LC_ALL=C tr -dc A-Za-z0-9 </dev/urandom | head -c 40 >"$f")
done

if found=$(find_model); then
    port=${found%%|*} OLLO_QA_MODEL=${found#*|}
    OLLO_QA_MODEL_URL=http://host.docker.internal:$port/v1
    MODEL_NOTE="$OLLO_QA_MODEL on this Mac's port $port" OLLO_QA_MODEL_FOUND=yes
else
    OLLO_QA_MODEL_URL=http://host.docker.internal:1234/v1 OLLO_QA_MODEL=qwen3.6-35b-a3b
    OLLO_QA_MODEL_FOUND=no
    MODEL_NOTE="none: no model server answered on 1234 (LM Studio) or 11434 (Ollama); meetings are transcribed and wait for their summary"
    echo "No model server answered on port 1234 or 11434; going on without summaries."
fi
OLLO_QA_TIMEZONE=$(readlink /etc/localtime | sed 's#.*/zoneinfo/##')
export OLLO_QA_MODEL_URL OLLO_QA_MODEL OLLO_QA_TIMEZONE
cat >"$QA_ENV" <<EOF
OLLO_QA_PORT=$OLLO_QA_PORT
OLLO_QA_SUBNET=$OLLO_QA_SUBNET
OLLO_QA_MODEL_URL=$OLLO_QA_MODEL_URL
OLLO_QA_MODEL=$OLLO_QA_MODEL
OLLO_QA_TIMEZONE=$OLLO_QA_TIMEZONE
OLLO_QA_MODEL_FOUND=$OLLO_QA_MODEL_FOUND
EOF

for v in "${QA_VOLUMES[@]}"; do docker volume create "$v" >/dev/null; done

# The proxy first (built from Ubuntu's archive on Docker's normal network); starting it makes the networks.
dc build -q egress
# host.docker.internal's IPv4 address. Docker Desktop also gives it an IPv6 one, which squid tries first and which
# doesn't reach a model server listening on the Mac's 127.0.0.1 (squid answers 503), so the proxy gets the IPv4 only.
OLLO_QA_HOST_GATEWAY=$(docker run --rm --network none --add-host host.docker.internal:host-gateway \
    --entrypoint cat ollo-qa-egress:latest /etc/hosts | awk '$2 == "host.docker.internal" && $1 ~ /^[0-9.]+$/ { print $1; exit }')
export OLLO_QA_HOST_GATEWAY=${OLLO_QA_HOST_GATEWAY:-host-gateway}
dc up -d egress

if [ "$BUILD" = yes ] || ! docker image inspect ollo-qa-app:latest ollo-qa-sync:latest >/dev/null 2>&1; then
    # Built in Docker's VM on a builder whose only network is the QA build network, so every download goes through the
    # proxy's allowlist; the builder (and its multi-GB cache) is removed afterwards.
    docker buildx inspect "$QA_BUILDER" >/dev/null 2>&1 ||
        docker buildx create --name "$QA_BUILDER" --driver docker-container --driver-opt network=ollo-qa_build \
            --driver-opt env.http_proxy=http://egress:3128 --driver-opt env.https_proxy=http://egress:3128 >/dev/null
    trap 'docker buildx rm "$QA_BUILDER" >/dev/null 2>&1 || true' EXIT
    echo "Building the QA images from this checkout (10-15 minutes the first time)..."
    dc build --builder "$QA_BUILDER" app sync
    docker buildx rm "$QA_BUILDER" >/dev/null 2>&1 || true
    trap - EXIT
fi

# The keys into their volumes, from the QA folder, through stdin: the app's two readable only by its user (1654), the
# sync key's copy only by the sync user (1655).
{ cat "$QA_SYNC_KEY"; echo; cat "$QA_KEY"; echo; } |
    docker run --rm -i -u 0 --network none -v ollo-qa_keys:/keys -v ollo-qa_synckey:/sk \
        --entrypoint sh ollo-qa-egress:latest -c '
        set -e; umask 077
        read -r sync; read -r user
        printf %s "$sync" >/keys/Ollo__Keys__Sync; printf %s "$user" >/keys/Ollo__Keys__User; printf %s "$sync" >/sk/sync
        chown 1654:1654 /keys/Ollo__Keys__Sync /keys/Ollo__Keys__User; chown 1655:1655 /sk/sync
        chmod 0400 /keys/Ollo__Keys__Sync /keys/Ollo__Keys__User /sk/sync'

dc up -d --force-recreate app ingress sync
printf 'waiting for the app'
for _ in $(seq 90); do
    curl -fs --max-time 2 "$QA_URL/trax/health" >/dev/null 2>&1 && break
    printf '.'; sleep 2
done
echo
curl -fs --max-time 2 "$QA_URL/trax/health" >/dev/null || { echo "it did not come up: docker logs ollo-qa-app" >&2; exit 1; }

cat <<MSG

QA Ollo is running (not yours: its own containers, volumes and key).
  Page:       $QA_URL/
  Sign in:    $(signin_link)
              (good once, for 60 seconds; bash ops/qa/signin.sh makes another)
  Key file:   $QA_KEY  (a QA-only key, made by up.sh; readable for QA tooling)
  MCP:        $QA_URL/mcp  (X-Api-Key: the QA key; bash ops/qa/mcp.sh prints a claude mcp add command)
  Summaries:  $MODEL_NOTE
  Inbox:      $QA_HOME/inbox   Notes: $QA_HOME/notes
  Logs:       docker logs ollo-qa-app   (and ollo-qa-sync)
  Next:       bash ops/qa/seed.sh   ...   bash ops/qa/down.sh removes everything
MSG
