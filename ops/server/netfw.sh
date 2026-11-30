#!/bin/sh
# Egress lockdown for the Ollo pod's shared network namespace, plus the APP_UID rules: the Ollo app itself may
# use loopback and nothing else, IPv4 or IPv6. The ts sidecar keeps plain internet (it must reach Tailscale).
#
# A rootless-Podman container on a host that is itself on the tailnet reaches
# 100.x peers by exiting through the HOST network stack (pasta), so its traffic
# rides the host's kernel tailscale — NOT this pod's own tailscale node. A
# Tailscale ACL therefore CANNOT confine it. The only thing that can is a
# firewall inside this pod's network namespace, which is what this installs.
#
# Runs in a NET_ADMIN sidecar that shares the pod's netns. The app containers
# are cap_drop:ALL and cannot read or alter these rules. Blocks the tailnet
# (100.64/10), RFC1918 LAN, AND every co-located podman bridge (other stacks);
# leaves plain internet open (package feeds, DERP relay, etc.). DNS is allowed
# ONLY to this netns's gateway resolver, on port 53. Kernel uses nftables -> call
# iptables-nft.
set -eu

# Fail closed while we (re)build: block any NEW egress until OUT_LOCK is in place,
# so there is no open window during this script's own run. ESTABLISHED traffic
# (e.g. ts node's live DERP session) is left untouched.
iptables-nft -I OUTPUT -m conntrack --ctstate NEW -j REJECT 2>/dev/null || true

# DNS egress is allowed ONLY to the netns default gateway (podman's aardvark
# resolver lives there) on port 53. This replaces a former blanket ACCEPT of
# 10.88.0.0/14 that — because podman allocates every bridge network inside
# 10.88.0.0/14 (10.88/16 default, 10.89.x/24 per stack) — silently exposed every
# co-located stack on the host to this untrusted pod. Scoping to gateway:53 keeps
# name resolution working while closing that lateral path; all other in-range
# dsts fall through to the RFC1918 REJECTs below.
GW=$(ip route 2>/dev/null | awk '/^default/{print $3; exit}')

iptables-nft -N OUT_LOCK 2>/dev/null || true
iptables-nft -F OUT_LOCK
iptables-nft -A OUT_LOCK -o lo -j ACCEPT
iptables-nft -A OUT_LOCK -m conntrack --ctstate ESTABLISHED,RELATED -j ACCEPT
# The Ollo app (container uid 1654) has no business off loopback: it is served by ts on 127.0.0.1:5400 and
# reaches llama-server through a Unix socket, which no rule here sees. Anything else it opens is refused.
iptables-nft -A OUT_LOCK -m owner --uid-owner 1654 -j REJECT
# Only open DNS to the gateway when it is podman's INTERNAL bridge resolver
# (10.88.0.0/14 = the four /16s podman puts bridge gateways in). Under bridge
# networking the gateway IS the aardvark resolver, so this is the real DNS path.
# Under rootless PASTA the "default gateway" is the LAN ROUTER instead — opening
# :53 to it would poke a hole in the very LAN lockdown netfw enforces, so skip it
# there (pasta pods resolve via their public --dns servers, allowed by the final
# ACCEPT below).
case "${GW:-}" in
  10.88.*|10.89.*|10.90.*|10.91.*)
    iptables-nft -A OUT_LOCK -d "$GW" -p udp --dport 53 -j ACCEPT
    iptables-nft -A OUT_LOCK -d "$GW" -p tcp --dport 53 -j ACCEPT
    echo "[netfw] DNS egress allowed to podman bridge resolver $GW:53 only" ;;
  "") echo "[netfw] WARNING: no default gateway found — DNS may fail" >&2 ;;
  *)  echo "[netfw] gateway $GW not a podman bridge (pasta/LAN) — no gateway DNS rule (public resolvers via final ACCEPT)" ;;
esac
iptables-nft -A OUT_LOCK -d 100.64.0.0/10   -j REJECT   # tailnet (CGNAT) — no lateral movement
iptables-nft -A OUT_LOCK -d 10.0.0.0/8      -j REJECT   # private LAN + ALL podman bridges (10.88/14)
iptables-nft -A OUT_LOCK -d 172.16.0.0/12   -j REJECT   # private LAN / docker
iptables-nft -A OUT_LOCK -d 192.168.0.0/16  -j REJECT   # private LAN
iptables-nft -A OUT_LOCK -d 169.254.0.0/16  -j REJECT   # link-local / cloud metadata
iptables-nft -A OUT_LOCK -j ACCEPT                       # everything else = plain internet

iptables-nft -D OUTPUT -j OUT_LOCK 2>/dev/null || true
iptables-nft -I OUTPUT -j OUT_LOCK

# OUT_LOCK is live; drop the fail-closed bootstrap rule.
iptables-nft -D OUTPUT -m conntrack --ctstate NEW -j REJECT 2>/dev/null || true

# IPv6: mirror the policy. This netns currently has no global IPv6 address, so
# these rules are no-ops today — but they keep the lockdown airtight if a future
# pasta/podman config ever grants the container IPv6. fc00::/7 covers the
# Tailscale ULA (fd7a:115c:a1e0::/48), podman v6 ULAs, and any ULA LAN; fe80::/10
# is link-local.
if command -v ip6tables-nft >/dev/null 2>&1; then
  ip6tables-nft -N OUT_LOCK6 2>/dev/null || true
  ip6tables-nft -F OUT_LOCK6
  ip6tables-nft -A OUT_LOCK6 -o lo -j ACCEPT
  ip6tables-nft -A OUT_LOCK6 -m conntrack --ctstate ESTABLISHED,RELATED -j ACCEPT
  ip6tables-nft -A OUT_LOCK6 -m owner --uid-owner 1654 -j REJECT
  ip6tables-nft -A OUT_LOCK6 -d fc00::/7   -j REJECT   # ULA: tailnet (fd7a::/48) + podman/LAN ULA
  ip6tables-nft -A OUT_LOCK6 -d fe80::/10  -j REJECT   # link-local
  ip6tables-nft -A OUT_LOCK6 -j ACCEPT                  # else = plain IPv6 internet
  ip6tables-nft -D OUTPUT -j OUT_LOCK6 2>/dev/null || true
  ip6tables-nft -I OUTPUT -j OUT_LOCK6
  echo "[netfw] IPv6 egress lockdown applied"
else
  echo "[netfw] ip6tables-nft absent; skipping IPv6 (no v6 in netns)"
fi

echo "[netfw] egress lockdown applied"
iptables-nft -S OUT_LOCK

# --- Router WAN-IP hairpin ---------------------------------------------------
# The ranges above miss one path to the router: its own PUBLIC address. Pod
# egress leaves the host as the host's LAN IP (pasta), so a connection to the
# WAN IP can hairpin into the router from the LAN side and reach its admin page
# and DNS exactly as the host would. A home address can change, so look it up
# and re-check every 5 minutes. A failed lookup keeps the last known rule rather
# than opening anything; a changed address is added before the old one is
# dropped. The chain is not flushed on start, so a recreated netfw keeps the
# previous container's rule until the first lookup lands.
iptables-nft -N OUT_WAN 2>/dev/null || true
iptables-nft -D OUT_LOCK -j OUT_WAN 2>/dev/null || true
iptables-nft -I OUT_LOCK 1 -j OUT_WAN

refresh_wan() {
  ip=$(wget -qO- -T 10 https://1.1.1.1/cdn-cgi/trace 2>/dev/null |
       sed -n 's/^ip=\([0-9]\{1,3\}\(\.[0-9]\{1,3\}\)\{3\}\)$/\1/p')
  [ -n "$ip" ] || { echo "[netfw] WAN IP lookup failed; keeping current OUT_WAN" >&2; return 0; }
  if ! iptables-nft -C OUT_WAN -d "$ip/32" -j REJECT 2>/dev/null; then
    iptables-nft -A OUT_WAN -d "$ip/32" -j REJECT
    echo "[netfw] router WAN IP $ip blocked (hairpin)"
  fi
  iptables-nft -S OUT_WAN | grep -- '^-A OUT_WAN -d ' | grep -v -- "-d $ip/32 " |
    while read -r _ _ rule; do iptables-nft -D OUT_WAN $rule; done
}

# Stay alive (netfw owns the rules) but exit promptly on SIGTERM: as PID 1 a
# bare sleep ignores it and every teardown eats a 10s SIGKILL.
trap 'exit 0' TERM INT
refresh_wan || true
while :; do
  sleep 300 &
  wait $!
  refresh_wan || true
done
