#!/bin/bash
# ---------------------------------------------------------------------------
# Checks of the proxy's and the server pod's configuration that need Docker itself, so they run beside the workbench,
# not in it (from a Mac or Linux with Docker; nothing is built or run on the machine itself):
#   bash ops/test/images-test.sh
# - the egress proxy's squid.conf parses, and a CONNECT to an address is never let through because that address's
#   reverse DNS name is on an allowlist (`dstdomain -n`);
# - the pod's Tailscale container starts tailscaled with log uploads off.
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
    docker rm -f "$NAME-proxy" "$NAME-ts" >/dev/null 2>&1
    docker network rm "$NAME" >/dev/null 2>&1
    docker rmi "$IMG" >/dev/null 2>&1
}
cleanup
trap cleanup EXIT

echo "1. the egress proxy"
docker build -q -t "$IMG" ops/docker/egress >/dev/null
check "squid.conf parses" bash -c "docker run --rm --entrypoint squid '$IMG' -k parse -f /etc/squid/squid.conf >/dev/null 2>&1"
# The opt-in cloud model's host, as start.sh writes it in: the conf it makes, parsed instead of run.
made() { # $1: OLLO_CLOUD_HOST → the rules start.sh made, or its refusal
    docker run --rm -e OLLO_CLOUD_HOST="$1" --entrypoint sh "$IMG" -c \
        'sed "s/^exec squid -N -f/squid -k parse -f/" /usr/local/bin/start-proxy >/tmp/s.sh && sh /tmp/s.sh >/dev/null 2>&1 && grep "cloud_host" /tmp/squid.conf' 2>&1
}
cloud=$(made api.anthropic.com)
check "with a cloud model on, its one host is allowed for the app, HTTPS only, and the conf parses" \
    bash -c "grep -qx 'acl cloud_host dstdomain -n api.anthropic.com' <<<'$cloud' && grep -qx 'http_access allow app_net CONNECT cloud_host SSL_ports' <<<'$cloud'"
check "with none, no cloud rule is made" test -z "$(made '')"
for bad in .anthropic.com 203.0.113.9 'api.anthropic.com all' localhost; do
    check "a cloud host like '$bad' is refused" bash -c "! docker run --rm -e OLLO_CLOUD_HOST='$bad' --entrypoint sh '$IMG' /usr/local/bin/start-proxy >/dev/null 2>&1"
done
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
# Docker Hub hands out its layers from whichever store is near the client: GitHub's runners get S3, a Mac often gets
# Cloudflare. Every one of them must be reachable, and nothing else on the same clouds.
for host in production.cloudfront.docker.com docker-images-prod.6aa30f8b08e16409b46e0173d6de2f56.r2.cloudflarestorage.com \
    docker-images-prod.s3.dualstack.us-east-1.amazonaws.com docker-images-prod.s3.us-east-1.amazonaws.com \
    docker-images-prod.s3.amazonaws.com; do
    got=$(connect "$host:443")
    check "Docker Hub's layer store $host is let through ($got)" bash -c "[[ '$got' != *' 403 '* ]]"
done
other=$(connect someone-elses-bucket.s3.dualstack.us-east-1.amazonaws.com:443)
check "another S3 bucket is refused ($other)" bash -c "[[ '$other' == *' 403 '* ]]"

echo "2. the server pod's Tailscale container"
TS=$(sed -n 's/^ *image: \(docker\.io\/tailscale\/tailscale@sha256:[0-9a-f]\{64\}\)$/\1/p' ops/server/pod.yaml.in | head -1)
docker image inspect "$TS" >/dev/null 2>&1 || docker pull -q "$TS" >/dev/null
# Its environment as pod.yaml.in sets it, in userspace mode and with no auth key, serve config or network.
envs=()
while IFS=$'\t' read -r k v; do
    case "$k" in TS_USERSPACE | TS_SERVE_CONFIG | TS_STATE_DIR | TS_DEBUG_FIREWALL_MODE) continue ;; esac
    envs+=(-e "$k=$v")
done < <(sed -n '/^    - name: ts$/,/^    - name: netfw$/p' ops/server/pod.yaml.in |
    sed -n 's/^ *- {name: \(TS_[A-Z_]*\), value: "\(.*\)"}$/\1\t\2/p')
docker run -d --name "$NAME-ts" --network none "${envs[@]}" -e TS_USERSPACE=true -e TS_STATE_DIR=/tmp/ts \
    "$TS" >/dev/null
args=""
for _ in $(seq 30); do
    args=$(docker exec "$NAME-ts" sh -c 'for p in /proc/[0-9]*; do tr "\0" " " <"$p/cmdline"; echo; done' 2>/dev/null |
        grep '^tailscaled ' | head -1)
    [ -n "$args" ] && break
    sleep 0.5
done
check "tailscaled runs ($args)" test -n "$args"
check "with log uploads off (--no-logs-no-support)" grep -q -- "--no-logs-no-support" <<<"$args"

echo
echo "$pass passed, $fail failed"
[ "$fail" = 0 ]
