#!/bin/bash
# ---------------------------------------------------------------------------
# Installs (or updates) the Ollo pod on the server and (re)starts it. Runs as the stack user, podstacks
# (~ is /var/lib/podstacks); ops/server/deploy.sh and keys.sh run it for you from your Mac:
#   deploy/   pod.yaml (from pod.yaml.in and deploy/settings.env), netfw.sh, serve.json, the Quadlet units
#             (secrets.yaml is made by make-secrets.sh and kept)
#   run/      the model server's socket (ollo-llm.socket)
#   links     ~/.config/containers/systemd/ollo.{kube,network}, ~/.config/systemd/user/ollo-llm.{socket,service}
# ---------------------------------------------------------------------------
set -euo pipefail
[ "$(id -un)" = podstacks ] || { echo "run this as podstacks: ~/.local/bin/podstacks bash $0" >&2; exit 1; }
ROOT=~/Ollo
SRC=$ROOT/src/ops/server
D=$ROOT/deploy
mkdir -p "$D" "$ROOT/run" ~/.config/containers/systemd ~/.config/systemd/user
[ -s "$D/settings.env" ] || { echo "no $D/settings.env yet: run ops/server/deploy.sh on your Mac" >&2; exit 1; }
[ -s "$D/secrets.yaml" ] || { echo "no $D/secrets.yaml yet: run ops/server/keys.sh --tailscale on your Mac (it finishes this install)" >&2; exit 1; }

# The settings, read as data (never sourced), each held to a shape that is safe inside YAML and a unit file.
setting() { # $1: name, $2: the pattern its value must match
    local v
    v=$(sed -n "s/^$1=//p" "$D/settings.env" | tail -1)
    [[ $v =~ $2 ]] || { echo "settings.env: $1 is missing or malformed" >&2; exit 1; }
    printf '%s' "$v"
}
TS_TAG=$(setting TS_TAG '^tag:[a-z0-9-]+$')
TS_HOSTNAME=$(setting TS_HOSTNAME '^[a-z0-9-]+$')
MODEL=$(setting MODEL '^[A-Za-z0-9._:/-]+$')
TIMEZONE=$(setting TIMEZONE '^[A-Za-z0-9_+/-]+$')
THREADS=$(setting THREADS '^[0-9]+$')
LIVE_THREADS=$(setting LIVE_THREADS '^[0-9]+$')
LLM_PORT=$(setting LLM_PORT '^[0-9]+$')
# Added later than the rest: a settings.env from an older deploy has none, which means off.
KEEP_AUDIO=$(setting KEEP_AUDIO '^(true|false)?$')
KEEP_AUDIO=${KEEP_AUDIO:-false}
# Also later, and optional: empty means none.
DECISION_MODEL=$(setting DECISION_MODEL '^([A-Za-z0-9._:/-]+)?$')
EMBEDDING_MODEL=$(setting EMBEDDING_MODEL '^([A-Za-z0-9._:/-]+)?$')
# The names the app answers to: its own loopback (health checks), and the node's HTTPS name, which tailscale serve
# passes on as the Host header. Without the tailnet's name, any *.ts.net name.
TS_TAILNET=$(setting TS_TAILNET '^([a-z0-9-]+(\.[a-z0-9-]+)*\.ts\.net)?$')
if [ -n "$TS_TAILNET" ]; then NAME=$TS_HOSTNAME.$TS_TAILNET; else NAME='*.ts.net'; fi
ALLOWED_HOSTS="localhost;127.0.0.1;[::1];$NAME"
fill() {
    sed -e "s|@TS_TAG@|$TS_TAG|g" -e "s|@TS_HOSTNAME@|$TS_HOSTNAME|g" -e "s|@MODEL@|$MODEL|g" \
        -e "s|@TIMEZONE@|$TIMEZONE|g" -e "s|@THREADS@|$THREADS|g" -e "s|@LIVE_THREADS@|$LIVE_THREADS|g" \
        -e "s|@LLM_PORT@|$LLM_PORT|g" -e "s|@KEEP_AUDIO@|$KEEP_AUDIO|g" \
        -e "s|@DECISION_MODEL@|$DECISION_MODEL|g" -e "s|@EMBEDDING_MODEL@|$EMBEDDING_MODEL|g" \
        -e "s|@ALLOWED_HOSTS@|$ALLOWED_HOSTS|g" "$1"
}
fill "$SRC/pod.yaml.in" >"$D/pod.yaml"
fill "$SRC/ollo-llm.service" >"$D/ollo-llm.service"
install -m 0644 "$SRC"/{serve.json,ollo.kube,ollo.network,ollo-llm.socket} "$D/"
install -m 0755 "$SRC/netfw.sh" "$D/"

# The app's seccomp profile: podman's default minus new user namespaces, the mount API and the keyring. Made from
# this host's own default profile the first time (re-run make-apps-nouserns.py after a podman update).
if [ ! -s ~/.config/containers/seccomp/apps-nouserns.json ]; then
    mkdir -p ~/.config/containers/seccomp
    python3 -I "$SRC/make-apps-nouserns.py" >~/.config/containers/seccomp/apps-nouserns.json.new
    mv ~/.config/containers/seccomp/apps-nouserns.json.new ~/.config/containers/seccomp/apps-nouserns.json
fi

# The pod never pulls (imagePullPolicy: Never), so the images it doesn't build here (the Tailscale sidecar) are pulled
# now, by the digest pod.yaml.in pins, and only when missing.
for image in $(sed -n 's/^ *image: *\([^ ]*@sha256:[0-9a-f]\{64\}\) *$/\1/p' "$SRC/pod.yaml.in" | sort -u); do
    podman image exists "$image" || podman pull -q "$image" >/dev/null
done

ln -sf "$D/ollo.kube" "$D/ollo.network" ~/.config/containers/systemd/
ln -sf "$D/ollo-llm.socket" "$D/ollo-llm.service" ~/.config/systemd/user/
systemctl --user daemon-reload
systemctl --user enable --now ollo-llm.socket
systemctl --user restart ollo
for _ in $(seq 60); do
    podman exec ollo-app curl -fs http://127.0.0.1:5400/trax/health >/dev/null 2>&1 && { echo "ollo is up"; exit 0; }
    sleep 3
done
echo "ollo did not come up; see: podstacks systemctl --user status ollo; podstacks podman logs ollo-app" >&2
exit 1
