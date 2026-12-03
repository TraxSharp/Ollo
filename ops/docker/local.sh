#!/bin/bash
# ---------------------------------------------------------------------------
# Ollo on this Mac with nothing but Docker Desktop (no Tailscale, no password manager, no server). Run from anywhere:
#   bash ops/docker/local.sh              build (the first time, or after an update) and start; prints the page
#   bash ops/docker/local.sh --no-build   start what was built last
#   bash ops/docker/local.sh --user-key   print the key the page asks for
#   bash ops/docker/local.sh --rotate-keys  make new keys (the page then asks for the new user key) and restart
#   bash ops/docker/local.sh --stop       stop it (data and keys stay; start again with --no-build)
#   bash ops/docker/local.sh --cloud      turn on a cloud model (off by default): shows what it is sent, asks you to
#                                         agree, takes its API key, and restarts
#   bash ops/docker/local.sh --cloud-off  back to local only: forgets the cloud settings and the key, and restarts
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
#   OLLO_DECISION_MODEL, OLLO_DECISION_CHAT_MODEL, OLLO_EMBEDDING_MODEL  optional models on the same server
#                       (docs/install.md)
#   OLLO_HOME       the folder for the inbox and the Obsidian notes (default ~/Ollo)
#   OLLO_KEEP_AUDIO true to keep each recording after it is transcribed, so the page can play it (default false)
#   OLLO_CLOUD_*    the opt-in cloud model, written by --cloud (docs/install.md): OLLO_CLOUD_PROVIDER (anthropic, openai
#                       or custom), OLLO_CLOUD_URL (custom only), OLLO_CLOUD_HOST (the one host the proxy then lets the
#                       app reach), OLLO_CLOUD_MODEL, OLLO_CLOUD_DECISION_MODEL, OLLO_CLOUD_EMBEDDING_MODEL, and
#                       OLLO_CLOUD_CONSENT (the day you agreed). Its key is a file in ollo_keys, never in .env.
#                       --cloud takes the key from OLLO_CLOUD_KEY_COMMAND (say, a password manager's CLI) or asks.
# ---------------------------------------------------------------------------
set -euo pipefail
cd "$(dirname "$0")/../.."
dc() { docker compose --profile local "$@"; }

user_key() {
    docker run --rm -v ollo_keys:/keys:ro -u 0 --entrypoint cat ollo-egress:latest /keys/Ollo__Keys__User
    echo
}
ROTATE=no CLOUD=keep
case "${1:-}" in
    --user-key) user_key; exit 0 ;;
    --rotate-keys) ROTATE=yes; set -- --no-build ;;
    --stop) dc stop app ingress sync; exit 0 ;;
    --cloud) CLOUD=on; set -- --no-build ;;
    --cloud-off) CLOUD=off; set -- --no-build ;;
esac

command -v docker >/dev/null && docker info >/dev/null 2>&1 || { echo "Start Docker Desktop first." >&2; exit 1; }
if [ ! -f .env ]; then
    printf 'OLLO_TIMEZONE=%s\n' "$(readlink /etc/localtime | sed 's#.*/zoneinfo/##')" >.env
fi

# .env without the cloud model's lines, then with the ones given (NAME=value each).
cloud_env() {
    grep -v '^OLLO_CLOUD_' .env >.env.new || true
    [ $# = 0 ] || printf '%s\n' "$@" >>.env.new
    mv .env.new .env
}

# The cloud model, turned on: what it is sent, your agreement, and its key. Nothing goes to it before you agree.
cloud_on() {
    local provider=${OLLO_CLOUD_PROVIDER:-} url=${OLLO_CLOUD_URL:-} host answer
    [ -t 0 ] || { echo "--cloud asks you to agree first: run it in a terminal." >&2; exit 1; }
    if [ -z "$provider" ]; then
        read -r -p "Cloud provider (anthropic, openai or custom): " provider
    fi
    case $provider in
        anthropic) host=api.anthropic.com; url="" ;;
        openai) host=api.openai.com; url="" ;;
        custom)
            [ -n "$url" ] || read -r -p "The API's https:// address (such as https://llm.example.com/v1): " url
            host=$(printf '%s' "$url" | sed -n 's#^https://\([a-zA-Z0-9.-]*\)\(/.*\)\{0,1\}$#\1#p' | tr 'A-Z' 'a-z')
            case $host in
                *.*) ;;
                *) echo "The address must be https://<a host name>/..., on port 443 (the proxy lets nothing else out)." >&2; exit 1 ;;
            esac
            # A custom API has no default model: the app refuses to start without one.
            [ -n "${OLLO_CLOUD_MODEL:-}" ] || read -r -p "The model's name, as the API lists it: " OLLO_CLOUD_MODEL
            [ -n "${OLLO_CLOUD_MODEL:-}" ] || { echo "A custom API needs a model name." >&2; exit 1; } ;;
        *) echo "The provider must be anthropic, openai or custom." >&2; exit 1 ;;
    esac
    cat <<WARN

A cloud model sends your meetings to $host, outside this Mac. It is sent, for every meeting outside a project you
mark "Keep local":
  - the full transcript, with the names you gave the speakers, your title, the date, your notes and your notes at
    moments in the meeting, the tags you use, your corrections' spellings and your projects' names, to write the summary;
  - the summary's points with the lines they cite, and the project's open action items and decisions from earlier
    meetings (its memory), to check and follow them up; for a meeting with no project, your projects' recent meeting
    titles and gists, to suggest where it belongs;
  - while you record: the newest lines of the live transcript every 20 seconds, with the project's memory, for the
    live agenda; the whole live transcript every 5 minutes, for its "so far"; and the stretch you ask Catch me up about;
  - your Ask questions, with the notes and passages of your meetings found for them;
  - with the provider's embedding model (OpenAI's) and none of your own: the text of your meetings, earlier ones too,
    and of what is searched for, to search by meaning.
A Keep-local project's meetings, name and tags are never sent.
Speech recognition stays on this Mac: the audio is never sent.
The provider's terms decide how long it keeps what it is sent and whether it trains on it: read them.
The people on your calls should know their words go to $host.

WARN
    read -r -p "Type yes to agree and turn it on: " answer
    [ "$answer" = yes ] || { echo "Nothing changed: the cloud model stays off."; exit 0; }
    CLOUD_KEY=""
    if [ -n "${OLLO_CLOUD_KEY_COMMAND:-}" ]; then
        CLOUD_KEY=$(bash -c "$OLLO_CLOUD_KEY_COMMAND") || { echo "OLLO_CLOUD_KEY_COMMAND failed." >&2; exit 1; }
    else
        read -r -s -p "Its API key (not shown, not saved on this Mac): " CLOUD_KEY
        echo
    fi
    [ -n "$CLOUD_KEY" ] || { echo "No key: the cloud model stays off." >&2; exit 1; }
    local lines=("OLLO_CLOUD_PROVIDER=$provider" "OLLO_CLOUD_HOST=$host" "OLLO_CLOUD_CONSENT=$(date +%F)")
    [ -z "$url" ] || lines+=("OLLO_CLOUD_URL=$url")
    # Models other than the provider's defaults, when given as you ran this.
    [ -z "${OLLO_CLOUD_MODEL:-}" ] || lines+=("OLLO_CLOUD_MODEL=$OLLO_CLOUD_MODEL")
    [ -z "${OLLO_CLOUD_DECISION_MODEL:-}" ] || lines+=("OLLO_CLOUD_DECISION_MODEL=$OLLO_CLOUD_DECISION_MODEL")
    [ -z "${OLLO_CLOUD_EMBEDDING_MODEL:-}" ] || lines+=("OLLO_CLOUD_EMBEDDING_MODEL=$OLLO_CLOUD_EMBEDDING_MODEL")
    cloud_env "${lines[@]}"
    echo "The cloud model is on: $provider, at $host. To go back to local only: bash ops/docker/local.sh --cloud-off"
}
case $CLOUD in
    on)
        # The provider, address and models are the ones given as you run this (else asked, or the provider's
        # defaults), never a previous --cloud's from .env.
        given=("${OLLO_CLOUD_PROVIDER:-}" "${OLLO_CLOUD_URL:-}" "${OLLO_CLOUD_MODEL:-}" "${OLLO_CLOUD_DECISION_MODEL:-}" "${OLLO_CLOUD_EMBEDDING_MODEL:-}")
        set -a; . ./.env; set +a
        OLLO_CLOUD_PROVIDER=${given[0]} OLLO_CLOUD_URL=${given[1]}
        OLLO_CLOUD_MODEL=${given[2]} OLLO_CLOUD_DECISION_MODEL=${given[3]} OLLO_CLOUD_EMBEDDING_MODEL=${given[4]}
        cloud_on ;;
    off) cloud_env; echo "The cloud model is off: everything stays on this Mac." ;;
esac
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
# The cloud model's key, given with --cloud, goes over stdin (never on a command line) into ollo_keys; --cloud-off
# deletes it.
if [ "$CLOUD" = on ]; then
    printf '%s' "$CLOUD_KEY" | docker run --rm -i -u 0 --network none -v ollo_keys:/keys --entrypoint sh ollo-egress:latest -c '
        set -e; umask 077; cat >/keys/Ollo__Cloud__ApiKey
        chown 1654:1654 /keys/Ollo__Cloud__ApiKey; chmod 0400 /keys/Ollo__Cloud__ApiKey'
    CLOUD_KEY=""
elif [ "$CLOUD" = off ]; then
    docker run --rm -u 0 --network none -v ollo_keys:/keys --entrypoint rm ollo-egress:latest -f /keys/Ollo__Cloud__ApiKey
fi
# Restarted with the cloud host in the proxy's allowlist, or without it.
[ "$CLOUD" = keep ] || docker compose up -d --force-recreate egress

dc up -d --force-recreate app ingress sync
printf 'waiting for the app'
for _ in $(seq 60); do
    curl -fs --max-time 2 http://127.0.0.1:5400/trax/health >/dev/null 2>&1 && break
    printf '.'; sleep 2
done
echo
curl -fs --max-time 2 http://127.0.0.1:5400/trax/health >/dev/null || { echo "it did not come up: docker logs ollo-app" >&2; exit 1; }

CLOUD_LINE="off: everything stays on this Mac (bash ops/docker/local.sh --cloud to turn a cloud model on)"
[ -z "${OLLO_CLOUD_PROVIDER:-}" ] || CLOUD_LINE="on: $OLLO_CLOUD_PROVIDER at ${OLLO_CLOUD_HOST:-?}, for meetings outside Keep-local projects"
cat <<MSG
Ollo is running: http://127.0.0.1:5400/ (Firefox or Chrome).
  Recordings: the page's Record button, or drop audio files in ${OLLO_HOME:-~/Ollo}/inbox
  Notes:      open ${OLLO_HOME:-~/Ollo}/notes as an Obsidian vault
  Summaries:  ${OLLO_MODEL:-qwen3.6-35b-a3b} at ${OLLO_MODEL_URL:-http://host.docker.internal:1234/v1}
              (until a model server answers there, meetings are transcribed and wait for their summary)
  Cloud:      $CLOUD_LINE
  Logs:       Docker Desktop, or docker logs ollo-app / ollo-sync
MSG
if [ "$new" = yes ]; then
    echo
    echo "The page will ask for this key once (bash ops/docker/local.sh --user-key prints it again):"
    user_key
fi
bash ops/mac/blackhole-check.sh
