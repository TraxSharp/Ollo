#!/usr/bin/env bash
# ---------------------------------------------------------------------------
# Builds the Ollo server for the Mac app's "This Mac" mode: the host and the page, self-contained for Apple
# Silicon, into mac/build/server. Built in Docker (ops/docker/Dockerfile, target mac-server) through the egress proxy,
# like every other build here; nothing is compiled on the Mac itself. mac/build.sh puts it inside Ollo.app.
#   bash mac/build-server.sh
# ---------------------------------------------------------------------------
set -euo pipefail
cd "$(dirname "$0")/.."
OUT=mac/build/server

docker compose build -q egress
docker compose up -d egress
# The proxy's address on the build network (OLLO_SUBNET in .env decides it).
PROXY=http://$(docker inspect -f '{{(index .NetworkSettings.Networks "ollo_build").IPAddress}}' ollo-egress):3128
docker buildx inspect ollo-mac >/dev/null 2>&1 ||
    docker buildx create --name ollo-mac --driver docker-container --driver-opt network=ollo_build \
        --driver-opt env.http_proxy=http://egress:3128 --driver-opt env.https_proxy=http://egress:3128 >/dev/null
trap 'docker buildx rm ollo-mac >/dev/null 2>&1 || true' EXIT

rm -rf "$OUT"
docker buildx build --builder ollo-mac --target mac-server --output "type=local,dest=$OUT" \
    --build-arg HTTP_PROXY="$PROXY" --build-arg HTTPS_PROXY="$PROXY" \
    --build-arg http_proxy="$PROXY" --build-arg https_proxy="$PROXY" \
    -f ops/docker/Dockerfile .
[ -x "$OUT/Ollo" ] || { echo "no $OUT/Ollo: the build didn't produce the server" >&2; exit 1; }
echo "built $OUT ($(du -sh "$OUT" | cut -f1))"
