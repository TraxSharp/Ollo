#!/bin/bash
# ---------------------------------------------------------------------------
# Checks of the proxy's configuration that need Docker itself, so they run beside the workbench,
# not in it (from a Mac or Linux with Docker; nothing is built or run on the machine itself):
#   bash ops/test/images-test.sh
# - the egress proxy's squid.conf parses, and a CONNECT to an address is never let through because that address's
#   reverse DNS name is on an allowlist (`dstdomain -n`).
# Its containers and network are its own (named ollo-images-test-*) and are removed afterwards; the running egress
# proxy is never touched.
# ---------------------------------------------------------------------------
set -uo pipefail
cd "$(dirname "$0")/../.."
NAME=ollo-images-test
IMG=ollo-egress:images-test
pass=0 fail=0
check() { # $1: description, then a command
    local what=$1; shift
    if "$@"; then echo "  ok    $what"; pass=$((pass + 1)); else echo "  FAIL  $what"; fail=$((fail + 1)); fi
}
cleanup() {
    docker rm -f "$NAME-proxy" >/dev/null 2>&1
    docker network rm "$NAME" >/dev/null 2>&1
    docker rmi "$IMG" >/dev/null 2>&1
}
cleanup
trap cleanup EXIT

echo "1. the egress proxy"
docker build -q -t "$IMG" ops/docker/egress >/dev/null
check "squid.conf parses" bash -c "docker run --rm --entrypoint squid '$IMG' -k parse -f /etc/squid/squid.conf >/dev/null 2>&1"
# The build network's server range, on a network of the test's own with no way out. The proxy's hosts file says
# 198.51.100.7 is registry.npmjs.org, as a PTR record on someone's own address could.
docker network create --internal --subnet 10.89.250.0/24 "$NAME" >/dev/null
docker run -d --name "$NAME-proxy" --network "$NAME" --ip 10.89.250.2 \
    --add-host registry.npmjs.org:198.51.100.7 "$IMG" >/dev/null
connect() { # $1: host:port → the proxy's status line for a CONNECT to it, from the build network
    docker run --rm --network "$NAME" --ip 10.89.250.9 --entrypoint bash "$IMG" -c '
        exec 3<>/dev/tcp/10.89.250.2/3128 || exit 1
        printf "CONNECT %s HTTP/1.1\r\nHost: %s\r\n\r\n" "$1" "$1" >&3
        IFS= read -r -t 20 line <&3 && printf "%s\n" "${line%$'"'"'\r'"'"'}"' _ "$1"
}
for _ in $(seq 30); do docker exec "$NAME-proxy" sh -c 'exec 3<>/dev/tcp/127.0.0.1/3128' 2>/dev/null && break; sleep 0.5; done
by_name=$(connect registry.npmjs.org:443)
check "an allowed name is let through to be tried ($by_name)" bash -c "[[ '$by_name' != *' 403 '* ]]"
by_address=$(connect 198.51.100.7:443)
check "an address whose reverse name is allowed is still refused ($by_address)" bash -c "[[ '$by_address' == *' 403 '* ]]"

echo
echo "$pass passed, $fail failed"
[ "$fail" = 0 ]
