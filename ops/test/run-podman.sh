#!/bin/bash
# ---------------------------------------------------------------------------
# ops/test/run.sh for a Linux machine with rootless Podman and no Docker. Same arguments, same workbench image:
#   bash ops/test/run-podman.sh                                  the host's tests, then the sync job's checks
#   bash ops/test/run-podman.sh 'bash ops/test/host-tests.sh'    one script (run from the copy's root)
#   bash ops/test/run-podman.sh --out web/src/trax '...'         copy a file or folder back afterwards
#   bash ops/test/run-podman.sh --clean                          remove the workbench image afterwards
#   OLLO_WORKBENCH=localhost/ollo-workbench:latest         use this image instead (built if missing)
# The workbench's tag is a hash of what it is built from (ops/test/workbench-tag.sh), as in run.sh.
#
# Downloads go through the egress proxy (ops/docker/egress) on an internal network, ollo-build, as in
# ops/server/build.sh: rootless Podman cannot put a build on a named network, so the build runs in a jail container's
# network namespace, whose only way out is the proxy. The test container sits on that network too.
# ---------------------------------------------------------------------------
set -euo pipefail
cd "$(dirname "$0")/../.."
OUT=() CLEAN=no
while [ $# -gt 0 ]; do
    case "$1" in
        --out) OUT+=("$2"); shift 2 ;;
        --clean) CLEAN=yes; shift ;;
        *) break ;;
    esac
done
CMD=${1:-'bash ops/test/host-tests.sh && bash ops/test/sync-test.sh'}
PROXY=10.89.250.2

podman build -q -t localhost/ollo-egress:current ops/docker/egress >/dev/null
# No DNS of its own (--disable-dns): the proxy then asks only the public resolvers. With the network's DNS listed first,
# names outside the network came back NXDOMAIN and the proxy answered 503. The test container reaches the proxy by
# --add-host instead.
podman network exists ollo-build || podman network create --internal --disable-dns --subnet 10.89.250.0/24 ollo-build >/dev/null
podman rm -f -t 1 ollo-build-egress ollo-build-jail ollo-test >/dev/null 2>&1 || true
podman run -d --name ollo-build-egress --network "ollo-build:ip=$PROXY" --network podman \
    --dns 1.1.1.1 --dns 9.9.9.9 --read-only --tmpfs /tmp --tmpfs /var/spool/squid --tmpfs /run --cap-drop ALL \
    localhost/ollo-egress:current >/dev/null
cleanup() {
    podman rm -f -t 1 ollo-test ollo-build-egress ollo-build-jail >/dev/null 2>&1 || true
}
trap cleanup EXIT
for _ in $(seq 30); do podman logs ollo-build-egress 2>&1 | grep -q "Accepting HTTP" && break; sleep 1; done

IMAGE=${OLLO_WORKBENCH:-localhost/ollo-workbench:$(bash ops/test/workbench-tag.sh)}
if ! podman image exists "$IMAGE"; then
    podman run -d --name ollo-build-jail --network ollo-build --cap-drop ALL \
        --entrypoint sleep localhost/ollo-egress:current infinity >/dev/null
    JAIL=$(podman inspect -f '{{.NetworkSettings.SandboxKey}}' ollo-build-jail)
    podman build --network "ns:$JAIL" \
        --build-arg HTTP_PROXY=http://$PROXY:3128 --build-arg HTTPS_PROXY=http://$PROXY:3128 \
        --build-arg http_proxy=http://$PROXY:3128 --build-arg https_proxy=http://$PROXY:3128 \
        -f ops/docker/Dockerfile --target workbench -t "$IMAGE" .
    if [ -z "${OLLO_WORKBENCH:-}" ]; then # the workbenches built from older files
        podman image ls localhost/ollo-workbench --format '{{.Repository}}:{{.Tag}}' | grep -vxF "$IMAGE" | xargs -r podman rmi >/dev/null 2>&1 || true
    fi
fi

AMI=()
podman volume exists ollo_ami && AMI=(-v ollo_ami:/opt/stt/ami:ro)
# The image's proxy.sh names the proxy "egress", as Docker's DNS would.
podman run -d --name ollo-test --network ollo-build --add-host "egress:$PROXY" ${AMI[@]+"${AMI[@]}"} \
    --cap-drop ALL --security-opt no-new-privileges --entrypoint sleep "$IMAGE" infinity >/dev/null
tar --no-xattrs --exclude bin --exclude obj --exclude node_modules --exclude wwwroot --exclude .git \
    --exclude TestResults --exclude .env --exclude server.env -cf - . |
    podman exec -i ollo-test sh -c 'mkdir -p /home/agent/Ollo && tar -xf - -C /home/agent/Ollo'

status=0
podman exec ollo-test bash -c "source /etc/profile.d/proxy.sh; cd /home/agent/Ollo && $CMD" || status=$?
for path in ${OUT[@]+"${OUT[@]}"}; do
    podman exec ollo-test tar -cf - -C /home/agent/Ollo "$path" | tar -xf - && echo "copied back: $path"
done
[ "$CLEAN" = no ] || podman rmi "$IMAGE" >/dev/null
exit $status
