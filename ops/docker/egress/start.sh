#!/bin/sh
# Starts the proxy. squid.conf names the Docker-only networks under 172.30; OLLO_SUBNET (set in .env, passed on by
# compose.yaml) moves them when that range is already taken on this machine. The server's build network never moves.
# OLLO_CLOUD_HOST (set by ops/docker/local.sh --cloud) is the opt-in cloud model's one host: the app may then open an
# HTTPS tunnel (CONNECT to port 443) to exactly that name, and nothing else on the internet. Unset: no such rule.
set -eu
prefix=${OLLO_SUBNET:-172.30}
case $prefix in
    *[!0-9.]* | *.*.* | .* | *.) prefix=bad ;;
esac
case $prefix in
    *.*) ;;
    *) echo "OLLO_SUBNET must be the first two numbers of an address, such as 172.30" >&2; exit 1 ;;
esac
sed "s/^\(acl [a-z_]* src \)172\.30\./\1$prefix./" /etc/squid/squid.conf >/tmp/squid.conf

host=${OLLO_CLOUD_HOST:-}
if [ -n "$host" ]; then
    # A host name only: letters, digits, dots and dashes, with a dot, no leading dot (which would allow every
    # subdomain) and not an address.
    case $host in
        *[!a-z0-9.-]* | .* | -* | *. | *..* | [0-9]*.[0-9]*.[0-9]*.[0-9]*) host=bad ;;
        *.*) ;;
        *) host=bad ;;
    esac
    if [ "$host" = bad ]; then
        echo "OLLO_CLOUD_HOST must be the cloud model's host name, such as api.anthropic.com" >&2
        exit 1
    fi
    # Before "deny all": the cloud host, by the name asked for, over HTTPS only.
    awk -v host="$host" '
        /^http_access deny all/ {
            print "acl cloud_host dstdomain -n " host
            print "http_access allow app_net CONNECT cloud_host SSL_ports"
        }
        { print }' /tmp/squid.conf >/tmp/squid.cloud && mv /tmp/squid.cloud /tmp/squid.conf
    echo "The cloud model's host is allowed for the app: $host (HTTPS only)" >&2
fi
exec squid -N -f /tmp/squid.conf
