#!/bin/bash
# ---------------------------------------------------------------------------
# Writes ~podstacks/Ollo/deploy/secrets.yaml (mode 600): two Kubernetes Secrets. Runs as podstacks; every key
# comes in on stdin, one per line (ops/server/keys.sh), never in argv:
#   ollo-keys  the app's keys, mounted read-only into the app as files under /keys:
#                    line 1 Ollo__Keys__Sync, line 2 Ollo__Keys__User   (from where you keep them, by way of your Mac)
#                    line 4 Ollo__ModelApiKey   (optional: the model server's API key, which your account's side
#                                                    of the ssh command appends from OLLO_LLM_KEY_FILE, since
#                                                    podstacks cannot read your files)
#   ollo-ts    line 3 TS_AUTHKEY for the ts container (may be empty: then kept from the old file; once the
#                  node has joined, its state volume is what matters and the key is spent)
# ---------------------------------------------------------------------------
set -euo pipefail
umask 077
[ "$(id -un)" = podstacks ] || { echo "run this as podstacks" >&2; exit 1; }
D=~/Ollo/deploy
mkdir -p "$D"
read -r sync || true
read -r user || true
read -r ts || true
read -r model || true
for k in "$sync" "$user"; do [[ $k =~ ^[A-Za-z0-9]{32,128}$ ]] || { echo "the app keys must be 32-128 letters and digits" >&2; exit 1; }; done
model=${model%$'\r'}
[[ -z $model || $model =~ ^[A-Za-z0-9._~+/=-]+$ ]] || { echo "line 4 is not a model-server API key" >&2; exit 1; }
if [ -z "$ts" ] && [ -f "$D/secrets.yaml" ]; then
    ts=$(sed -n 's/^  TS_AUTHKEY: "\(.*\)"$/\1/p' "$D/secrets.yaml")
fi
[[ -z $ts || $ts =~ ^tskey-[A-Za-z0-9-]+$ ]] || { echo "that is not a Tailscale auth key" >&2; exit 1; }
cat >"$D/secrets.yaml.new" <<YAML
# Secrets for the Ollo pod. Not in version control; mode 600. Rewrite with make-secrets.sh, not by hand.
apiVersion: v1
kind: Secret
metadata:
  name: ollo-keys
stringData:
  Ollo__Keys__Sync: "$sync"
  Ollo__Keys__User: "$user"
  Ollo__ModelApiKey: "$model"
---
apiVersion: v1
kind: Secret
metadata:
  name: ollo-ts
stringData:
  TS_AUTHKEY: "$ts"
YAML
mv "$D/secrets.yaml.new" "$D/secrets.yaml"
echo "wrote $D/secrets.yaml"
