#!/bin/sh
# Starts the proxy. squid.conf names the Docker-only networks under 172.30; OLLO_SUBNET (set in .env, passed on by
# compose.yaml) moves them when that range is already taken on this machine. The server's build network never moves.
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
exec squid -N -f /tmp/squid.conf
