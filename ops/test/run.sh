#!/bin/bash
# ---------------------------------------------------------------------------
# Runs the tests in a container, never on your machine itself (Docker Desktop, or any Docker):
#   bash ops/test/run.sh                       the host's unit and integration tests, the page scenarios, then the sync job's
#                                              and keys.sh's checks, then (beside the workbench, with Docker) images-test.sh
#   bash ops/test/run.sh 'bash ops/test/host-tests.sh'          one script (run from the copy's root)
#   bash ops/test/run.sh --out src/Ollo/packages.lock.json 'dotnet restore src/Ollo'
#                                              copy a file or folder back from the container afterwards
#                                              (--out TestResults/page: a failed page scenario's trace and screenshot)
#   bash ops/test/run.sh --in TestResults/decision-eval '...'
#                                              copy a file or folder in too, after the repository (TestResults and
#                                              other ignored paths are otherwise left out)
#   bash ops/test/run.sh --clean               remove the workbench image afterwards (about 4 GB)
#   OLLO_TEST_CONTAINER=name                the test container's name, to run several copies at once
#   OLLO_TEST_NETWORK=name                  also attach the test container to this network (ops/test/decision-eval.sh:
#                                              its own proxy's, the one way to a model server)
#   OLLO_WORKBENCH=ollo-workbench:latest use this image instead (built if missing), e.g. to skip a rebuild
#
# The workbench image (ops/docker/Dockerfile, target workbench: the .NET SDK, Node, ffmpeg, the speech models, Playwright's
# Chromium) is built in Docker's VM through the egress proxy. Its tag is a hash of the Dockerfile and the checksum files
# (ops/test/workbench-tag.sh), so a change to a base image, a pin or a model builds it again; older ones are removed.
# The repository is copied in (never mounted), so nothing the tests do can touch your checkout except what --out names.
# The container's one way out is the proxy's build allowlist.
# The recording, live and sync checks also need AMI meeting audio in the ollo_ami volume (docs/development.md);
# without it they say so and are skipped.
# ---------------------------------------------------------------------------
set -euo pipefail
cd "$(dirname "$0")/../.."
OUT=() IN=() CLEAN=no
while [ $# -gt 0 ]; do
    case "$1" in
        --out) OUT+=("$2"); shift 2 ;;
        --in) IN+=("$2"); shift 2 ;;
        --clean) CLEAN=yes; shift ;;
        *) break ;;
    esac
done
ALL=no
[ $# -gt 0 ] || ALL=yes
CMD=${1:-'bash ops/test/host-tests.sh && bash ops/test/page-tests.sh && bash ops/test/ops-test.sh && bash ops/test/sync-test.sh && bash ops/test/keys-test.sh'}

docker compose build -q egress
docker compose up -d egress
# The proxy by its address on the build network (OLLO_SUBNET in .env moves it): build steps don't get Docker's DNS.
PROXY=http://$(docker inspect -f '{{(index .NetworkSettings.Networks "ollo_build").IPAddress}}' ollo-egress):3128
IMAGE=${OLLO_WORKBENCH:-ollo-workbench:$(bash ops/test/workbench-tag.sh)}
if ! docker image inspect "$IMAGE" >/dev/null 2>&1; then
    docker buildx inspect ollo >/dev/null 2>&1 ||
        docker buildx create --name ollo --driver docker-container --driver-opt network=ollo_build \
            --driver-opt env.http_proxy=http://egress:3128 --driver-opt env.https_proxy=http://egress:3128 >/dev/null
    docker buildx build --builder ollo --load -t "$IMAGE" --target workbench \
        --build-arg HTTP_PROXY="$PROXY" --build-arg HTTPS_PROXY="$PROXY" \
        --build-arg http_proxy="$PROXY" --build-arg https_proxy="$PROXY" \
        -f ops/docker/Dockerfile .
    docker buildx rm ollo >/dev/null
    if [ -z "${OLLO_WORKBENCH:-}" ]; then # the workbenches built from older files: about 3.5 GB each
        docker image ls ollo-workbench --format '{{.Repository}}:{{.Tag}}' | grep -vxF "$IMAGE" | xargs -r docker rmi >/dev/null 2>&1 || true
    fi
fi

AMI=()
docker volume inspect ollo_ami >/dev/null 2>&1 && AMI=(-v ollo_ami:/opt/stt/ami:ro)
NAME=${OLLO_TEST_CONTAINER:-ollo-test} # set it to run several copies at once
docker rm -f "$NAME" >/dev/null 2>&1 || true
docker run -d --name "$NAME" --network ollo_build ${AMI[@]+"${AMI[@]}"} \
    --cap-drop ALL --security-opt no-new-privileges:true --entrypoint sleep "$IMAGE" infinity >/dev/null
trap 'docker rm -f "$NAME" >/dev/null 2>&1 || true' EXIT
[ -z "${OLLO_TEST_NETWORK:-}" ] || docker network connect "$OLLO_TEST_NETWORK" "$NAME"
# macOS's tar (bsdtar) packs extended attributes and ._ AppleDouble files unless told not to; GNU tar (Linux, CI)
# packs neither and doesn't know --no-mac-metadata.
MAC_TAR=()
tar --version 2>/dev/null | grep -q bsdtar && MAC_TAR=(--no-xattrs --no-mac-metadata)
COPYFILE_DISABLE=1 tar ${MAC_TAR[@]+"${MAC_TAR[@]}"} --exclude bin --exclude obj --exclude node_modules \
    --exclude wwwroot --exclude .git --exclude TestResults --exclude .env --exclude server.env --exclude .DS_Store \
    -cf - . | docker exec -i "$NAME" sh -c 'mkdir -p /home/agent/Ollo && tar -xf - -C /home/agent/Ollo'
for path in ${IN[@]+"${IN[@]}"}; do
    [ ! -e "$path" ] || COPYFILE_DISABLE=1 tar ${MAC_TAR[@]+"${MAC_TAR[@]}"} -cf - "$path" | docker exec -i "$NAME" tar -xf - -C /home/agent/Ollo
done

status=0
docker exec "$NAME" bash -c "source /etc/profile.d/proxy.sh; cd /home/agent/Ollo && $CMD" || status=$?
for path in ${OUT[@]+"${OUT[@]}"}; do
    # A path the command never wrote (no page scenario failed, or the tests stopped first) has nothing to copy.
    docker exec "$NAME" test -e "/home/agent/Ollo/$path" || continue
    docker exec "$NAME" tar -cf - -C /home/agent/Ollo "$path" | tar -xf - && echo "copied back: $path"
done
[ "$CLEAN" = no ] || docker rmi "$IMAGE" >/dev/null
# The checks that need Docker itself (the proxy's and the server pod's images) run here, not in the workbench.
[ "$ALL" = no ] || bash ops/test/images-test.sh || status=$?
exit $status
