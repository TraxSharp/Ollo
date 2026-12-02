#!/bin/bash
# ---------------------------------------------------------------------------
# Removes everything ops/qa/up.sh and seed.sh made, and prints what it removed: the ollo-qa containers, networks and
# volumes, the images built for QA (ollo-qa-*), the QA builders, and the QA folder (ops/qa/.qa: keys, inbox, notes,
# seeded audio). Only names starting with ollo-qa: your own Ollo's containers, images and volumes are never touched,
# and nothing is pruned. The Mac app's QA build has its own: bash ops/qa/mac-down.sh.
#   bash ops/qa/down.sh
# ---------------------------------------------------------------------------
set -uo pipefail
. "$(dirname "$0")/lib.sh"
need_docker
removed=()

containers=$(docker ps -a --format '{{.Names}}' | grep '^ollo-qa-' | tr '\n' ' ')
networks=$(docker network ls --format '{{.Name}}' | grep '^ollo-qa_' | tr '\n' ' ')
OLLO_QA_HOST_GATEWAY=host-gateway dc down --remove-orphans >/dev/null 2>&1 || true
# Anything compose didn't know about (a run stopped halfway), by name.
for c in $(docker ps -a --format '{{.Names}}' | grep '^ollo-qa-'); do docker rm -f -v "$c" >/dev/null; done
for n in $(docker network ls --format '{{.Name}}' | grep '^ollo-qa_'); do docker network rm "$n" >/dev/null; done
[ -z "$containers" ] || removed+=("containers: $containers")
[ -z "$networks" ] || removed+=("networks: $networks")

for v in "${QA_VOLUMES[@]}"; do
    docker volume inspect "$v" >/dev/null 2>&1 && docker volume rm "$v" >/dev/null && removed+=("volume $v")
done
for b in "$QA_BUILDER" ollo-qa-mac; do
    docker buildx inspect "$b" >/dev/null 2>&1 && docker buildx rm "$b" >/dev/null 2>&1 && removed+=("builder $b")
done
for i in "${QA_IMAGES[@]}"; do
    docker image inspect "$i" >/dev/null 2>&1 && docker image rm "$i" >/dev/null && removed+=("image $i")
done
if [ -d "$QA" ]; then
    [ ! -d "$QA/mac" ] || echo "Note: $QA/mac (Ollo QA's server build) goes too; bash ops/qa/mac-down.sh removes the rest of Ollo QA."
    rm -rf "$QA" && removed+=("$QA (QA key, inbox, notes, seeded audio)")
fi

if [ ${#removed[@]} = 0 ]; then echo "Nothing of the QA instance was left."; else
    echo "Removed:"; printf '  %s\n' "${removed[@]}"
fi
echo "Kept: the small layer cache Docker's default builder keeps for the proxy image (the same layers as your own"
echo "  ollo-egress image's); the app's and sync's build cache went with the ollo-qa builder up.sh removed."
