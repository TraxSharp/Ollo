#!/bin/bash
# ---------------------------------------------------------------------------
# Builds localhost/ollo-app:current on the server (rootless Podman, as podstacks), from the source copy that
# ops/server/deploy.sh put in ~podstacks/Ollo/src. Every download a build step makes goes through the egress proxy
# (ops/docker/egress: squid with the build allowlist) on an internal network, ollo-build, which has no other way
# out. Podman itself pulls the base images (pinned by digest in the Dockerfile).
# ---------------------------------------------------------------------------
set -euo pipefail
cd ~/Ollo/src
PROXY=10.89.250.2

podman build -q -t localhost/ollo-egress:current ops/docker/egress >/dev/null
# No DNS of its own: with the network's DNS listed first, the proxy got NXDOMAIN for every name outside the network
# and answered 503. Build steps reach the proxy by address, so nothing here needs it. An older network that has DNS on
# is made again.
if podman network exists ollo-build && [ "$(podman network inspect -f '{{.DNSEnabled}}' ollo-build)" = true ]; then
    podman network rm -f ollo-build >/dev/null
fi
podman network exists ollo-build || podman network create --internal --disable-dns --subnet 10.89.250.0/24 ollo-build >/dev/null
podman rm -f -t 1 ollo-build-egress ollo-build-jail >/dev/null 2>&1 || true
# The proxy: on the build network and the outside. Logs to a file (podman logs cannot read a system user's journal), and
# public resolvers, because the internal network's own DNS
# answers only for names on it.
podman run -d --name ollo-build-egress --log-driver k8s-file --network "ollo-build:ip=$PROXY" --network podman \
    --dns 1.1.1.1 --dns 9.9.9.9 --read-only --tmpfs /tmp --tmpfs /var/spool/squid --tmpfs /run --cap-drop ALL \
    localhost/ollo-egress:current >/dev/null
# The jail: on the build network only. Rootless Podman cannot put a build on a named network, but a build step can
# run in this container's network namespace, whose only way out is the proxy (checked: a direct connection fails).
podman run -d --name ollo-build-jail --network ollo-build --cap-drop ALL \
    --entrypoint sleep localhost/ollo-egress:current infinity >/dev/null
cleanup() {
    [ "$1" = 0 ] || { echo "--- the proxy's last lines:"; podman logs ollo-build-egress 2>&1 | grep -E "TCP_|ERROR|WARNING" | grep -vE "TCP_DENIED/403 .*(ocsp|crl)" | tail -15; } >&2
    podman rm -f -t 1 ollo-build-egress ollo-build-jail >/dev/null 2>&1 || true
}
trap 'cleanup $?' EXIT
JAIL=$(podman inspect -f '{{.NetworkSettings.SandboxKey}}' ollo-build-jail)
for _ in $(seq 30); do podman logs ollo-build-egress 2>&1 | grep -q "Accepting HTTP" && break; sleep 1; done

podman build --network "ns:$JAIL" \
    --build-arg HTTP_PROXY=http://$PROXY:3128 --build-arg HTTPS_PROXY=http://$PROXY:3128 \
    --build-arg http_proxy=http://$PROXY:3128 --build-arg https_proxy=http://$PROXY:3128 \
    -f ops/docker/Dockerfile --target runtime -t localhost/ollo-app:current .
echo "built localhost/ollo-app:current"
{ podman logs ollo-build-egress 2>&1 | grep -c TCP_DENIED || true; } | sed 's/^/requests the proxy refused: /'
