#!/bin/bash
# ---------------------------------------------------------------------------
# Ollo on this Mac with nothing but Docker Desktop (no Tailscale, no password manager, no server). Run from anywhere:
#   bash ops/docker/local.sh              build (the first time, or after an update) and start; prints the page
#   bash ops/docker/local.sh --no-build   start what was built last
#   bash ops/docker/local.sh --user-key   print the key the page asks for
#   bash ops/docker/local.sh --rotate-keys  make new keys (the page then asks for the new user key) and restart
#   bash ops/docker/local.sh --stop       stop it (data and keys stay; start again with --no-build)
#
# Nothing is built or run on the Mac itself. The images are built in Docker's VM on a builder whose only network is
# the build network, so every download goes through the egress proxy's allowlist (ops/docker/egress/squid.conf); the
# builder is removed afterwards. The keys are made in Docker's VM, straight into their own volumes (ollo_keys for
# the app, ollo_synckey for the sync container), and never written on the Mac.
#
# Settings (in .env beside compose.yaml, which this writes the first time, with the model server it finds; edit and
# run again):
#   OLLO_TIMEZONE   for the notes' times and file names (default: this Mac's)
#   OLLO_MODEL_URL  an OpenAI-compatible server on this Mac, for summaries (found: LM Studio on 1234 or Ollama on
#                       11434; else http://host.docker.internal:1234/v1)
#   OLLO_MODEL      the model's name there (found from its list; else qwen3.6-35b-a3b)
#   OLLO_DECISION_MODEL, OLLO_EMBEDDING_MODEL  optional models on the same server (docs/install.md)
#   OLLO_HOME       the folder for the inbox and the Obsidian notes (default ~/Ollo)
#   OLLO_KEEP_AUDIO true to keep each recording after it is transcribed, so the page can play it (default false)
# ---------------------------------------------------------------------------
set -euo pipefail
cd "$(dirname "$0")/../.."
dc() { docker compose --profile local "$@"; }

user_key() {
    docker run --rm -v ollo_keys:/keys:ro -u 0 --entrypoint cat ollo-egress:latest /keys/Ollo__Keys__User
    echo
}
ROTATE=no
case "${1:-}" in
    --user-key) user_key; exit 0 ;;
    --rotate-keys) ROTATE=yes; set -- --no-build ;;
    --stop) dc stop app ingress sync; exit 0 ;;
esac

command -v docker >/dev/null && docker info >/dev/null 2>&1 || { echo "Start Docker Desktop first." >&2; exit 1; }
if [ ! -f .env ]; then
    printf 'OLLO_TIMEZONE=%s\n' "$(readlink /etc/localtime | sed 's#.*/zoneinfo/##')" >.env
fi
set -a; . ./.env; set +a

# The model server, looked for while .env names none: LM Studio (port 1234) or Ollama (11434) on this Mac, whichever
# answers, and a chat model it lists (the default if it has it, else the first that isn't an embedding model). What it
# finds is written to .env, so it is found once and stays as you edit it.
find_model() {
    [ -z "${OLLO_MODEL_URL:-}" ] && [ -z "${OLLO_MODEL:-}" ] || return 0
    local port ids pick
    for port in 1234 11434; do
        ids=$(curl -fs --max-time 2 "http://127.0.0.1:$port/v1/models" | grep -o '"id" *: *"[^"]*"' |
            sed 's/.*"\([^"]*\)"$/\1/' | grep -v -i embed) || continue
        pick=$(grep -x -m1 'qwen3.6-35b-a3b' <<<"$ids" || head -1 <<<"$ids")
        [ -n "$pick" ] || continue
        printf 'OLLO_MODEL_URL=http://host.docker.internal:%s/v1\nOLLO_MODEL=%s\n' "$port" "$pick" >>.env
        OLLO_MODEL_URL=http://host.docker.internal:$port/v1 OLLO_MODEL=$pick
        export OLLO_MODEL_URL OLLO_MODEL
        echo "Found a model server on port $port: summaries will use $pick (to change it, edit .env and run this again)."
        return 0
    done
    echo "No model server answered on port 1234 (LM Studio) or 11434 (Ollama). Start one and run this again;"
    echo "until then meetings are transcribed and wait for their summary (docs/install.md)."
}
find_model
# The inbox and the notes hold recordings and transcripts: yours only, as is the folder they're in.
(umask 077 && mkdir -p "${OLLO_HOME:-$HOME/Ollo}/inbox" "${OLLO_HOME:-$HOME/Ollo}/notes")
chmod 0700 "${OLLO_HOME:-$HOME/Ollo}" "${OLLO_HOME:-$HOME/Ollo}/inbox" "${OLLO_HOME:-$HOME/Ollo}/notes"
for v in ollo_data ollo_keys ollo_synckey; do docker volume create "$v" >/dev/null; done

# The proxy first: built from Ubuntu's archive on Docker's normal network; starting it makes the networks.
docker compose build -q egress
# host.docker.internal's IPv4 address, for the proxy. Docker Desktop also gives the name an IPv6 address, which squid
# dials first and which doesn't reach a model server listening on the Mac's 127.0.0.1: every summary got a 503. Empty
# (Linux, or no IPv4 found) leaves Docker's own host-gateway.
OLLO_HOST_GATEWAY=$(docker run --rm --network none --add-host host.docker.internal:host-gateway \
    --entrypoint cat ollo-egress:latest /etc/hosts | awk '$2 == "host.docker.internal" && $1 ~ /^[0-9.]+$/ { print $1; exit }')
# Kept in .env, so every docker compose run (ops/test/run.sh's too) starts the proxy the same way.
grep -v '^OLLO_HOST_GATEWAY=' .env >.env.new || true
[ -z "$OLLO_HOST_GATEWAY" ] || printf 'OLLO_HOST_GATEWAY=%s\n' "$OLLO_HOST_GATEWAY" >>.env.new
mv .env.new .env
export OLLO_HOST_GATEWAY=${OLLO_HOST_GATEWAY:-host-gateway}
docker compose up -d egress

if [ "${1:-}" != --no-build ]; then
    docker buildx inspect ollo >/dev/null 2>&1 ||
        docker buildx create --name ollo --driver docker-container --driver-opt network=ollo_build \
            --driver-opt env.http_proxy=http://egress:3128 --driver-opt env.https_proxy=http://egress:3128 >/dev/null
    dc build --builder ollo app sync
    docker buildx rm ollo >/dev/null   # it keeps a multi-GB cache; a rebuild makes a new one
fi

# The keys, once: 40 random letters and digits each, made in a throwaway container. The app's two in ollo_keys,
# readable only by its user (1654); a copy of the sync key in ollo_synckey, readable only by the sync user (1655).
new=$(docker run --rm -u 0 --network none -e ROTATE=$ROTATE -v ollo_keys:/keys -v ollo_synckey:/sk \
    --entrypoint sh ollo-egress:latest -c '
    set -e; umask 077
    [ "$ROTATE" = no ] || rm -f /keys/Ollo__Keys__Sync /keys/Ollo__Keys__User
    gen() { LC_ALL=C tr -dc A-Za-z0-9 </dev/urandom | head -c 40; }
    made=no
    for k in Sync User; do
        [ -s /keys/Ollo__Keys__$k ] || { gen >/keys/Ollo__Keys__$k; made=yes; }
    done
    cp /keys/Ollo__Keys__Sync /sk/sync
    chown 1654:1654 /keys/Ollo__Keys__Sync /keys/Ollo__Keys__User; chown 1655:1655 /sk/sync
    chmod 0400 /keys/Ollo__Keys__Sync /keys/Ollo__Keys__User /sk/sync
    echo $made')

dc up -d --force-recreate app ingress sync
printf 'waiting for the app'
for _ in $(seq 60); do
    curl -fs --max-time 2 http://127.0.0.1:5400/trax/health >/dev/null 2>&1 && break
    printf '.'; sleep 2
done
echo
curl -fs --max-time 2 http://127.0.0.1:5400/trax/health >/dev/null || { echo "it did not come up: docker logs ollo-app" >&2; exit 1; }

cat <<MSG
Ollo is running: http://127.0.0.1:5400/ (Firefox or Chrome).
  Recordings: the page's Record button, or drop audio files in ${OLLO_HOME:-~/Ollo}/inbox
  Notes:      open ${OLLO_HOME:-~/Ollo}/notes as an Obsidian vault
  Summaries:  ${OLLO_MODEL:-qwen3.6-35b-a3b} at ${OLLO_MODEL_URL:-http://host.docker.internal:1234/v1}
              (until a model server answers there, meetings are transcribed and wait for their summary)
  Logs:       Docker Desktop, or docker logs ollo-app / ollo-sync
MSG
if [ "$new" = yes ]; then
    echo
    echo "The page will ask for this key once (bash ops/docker/local.sh --user-key prints it again):"
    user_key
fi
bash ops/mac/blackhole-check.sh
