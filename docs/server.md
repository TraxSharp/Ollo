# Running Ollo on a server

In the [Docker setup](../README.md#or-run-it-in-docker), everything runs in Docker on your Mac. You can instead run the app
on a Linux machine on your [Tailscale](https://tailscale.com) network. The server then does the transcription and
the summaries, and keeps the meetings. Each Mac runs only the browser page and a small sync job for the inbox and the
notes. This frees the Mac's CPU and memory, and lets you use a bigger model.

```
 Mac                                        Server (rootless Podman, user podstacks)
 ─────────────────────────                  ──────────────────────────────────────────────────────
 Firefox: the page          ──HTTPS──┐      pod "ollo"
 sync job (every 30 s)      ──HTTPS──┼──▶     ts      tailnet node; HTTPS on 443 → 127.0.0.1:5400
   ~/Ollo/inbox, notes           │        netfw   the app's user may use loopback, nothing else
 the two keys (yours)         Tailscale       app     transcribes, summarizes, writes notes
                                              └── Unix socket ──▶ your model server on 127.0.0.1
```

One server holds one set of meetings, and anyone with its keys sees all of them. Share a server only with people who
should see every meeting on it.

## What you need

- **On the server:**
  - Linux with systemd, rootless Podman 4.4 or later (with Quadlet), Python 3, and Tailscale;
  - an OpenAI-compatible model server listening on its loopback, such as llama-server, Ollama or vLLM, with a model
    loaded.
- **In your tailnet:** HTTPS certificates turned on (admin console → DNS).
- **On your Mac:** this checkout, ssh access to the server as your own account, and somewhere to keep two keys: a
  password manager, the macOS Keychain, or your memory (step 4). Nothing is installed on the Mac.

## Set up the server (once)

### 1. Make a user to own the stack

The stack runs as **podstacks**, a system user with no login shell and no password, and not in `wheel`. If a
container is ever broken out of, it lands in that empty account, not yours. Your account may run commands as
podstacks; podstacks can't act as you.

The sudo rule below is the boundary between your account and the stack. The scripts run their commands as podstacks
over ssh, without a terminal to type a password in, so the rule needs no password. Anything that runs as your account
on the server can then become podstacks too, and read both keys and every transcript. If you also use that account
for other things (editors, dev tools, other projects), make a separate account just for this, put only it in the rule,
and name it in `OLLO_SERVER` (step 3).

Pick a range of subordinate IDs that no other user has. `cat /etc/subuid` shows what's taken. The range below is an
example.

```bash
sudo useradd --system --create-home --home-dir /var/lib/podstacks --shell /usr/sbin/nologin podstacks
sudo usermod --add-subuids 300000-365535 --add-subgids 300000-365535 podstacks
sudo loginctl enable-linger podstacks
echo "$USER ALL=(podstacks) NOPASSWD: ALL" | sudo tee /etc/sudoers.d/podstacks
sudo chmod 0440 /etc/sudoers.d/podstacks && sudo visudo -c
```

### 2. Let the node join your tailnet

In the tailnet policy file:
- **Add a tag** for the node: `"tagOwners": {"tag:ollo": ["autogroup:admin"]}`.
- **Allow your Macs to reach it on 443, and nothing else:**
  `"grants": [{"src": ["<your Macs>"], "dst": ["tag:ollo"], "ip": ["tcp:443"]}]`.

Then make a **one-time auth key** that carries that tag (admin console → Settings → Keys).

### 3. Fill in `server.env`

On your Mac, in this checkout:

```bash
cp ops/server/server.env.example server.env
```

Fill it in:
- **`OLLO_SERVER`:** how you ssh to the server.
- **`OLLO_TS_TAG`:** the tag from step 2.
- **`OLLO_TS_HOSTNAME`:** the node's name, which becomes the page's address. Pick a neutral one, such as `box3`,
  not `meetings` or `ollo`: the node's HTTPS certificate puts `<name>.<tailnet>.ts.net` in public Certificate
  Transparency logs, where anyone can read it and the tailnet's name.
- **`OLLO_TS_TAILNET`:** optional; your tailnet's DNS name (admin console → DNS, such as `tail1234.ts.net`). The
  app then answers only to its own address; without it, to any `*.ts.net` name.
- **`OLLO_MODEL`:** the model, as the model server lists it.
- **`OLLO_LLM_PORT`:** the model server's port.
- **`OLLO_LLM_KEY_FILE`:** optional; a file on the server whose first line is the model server's API key.
- **`OLLO_DECISION_MODEL`:** optional; a decision model on the same server that answers `POST /v1/systemone`,
  such as Nimble in llama-server (1.0 or later). See [Decisions](design.md#decisions).
- **`OLLO_EMBEDDING_MODEL`:** optional; an embedding model on the same server, for search by meaning.

With llama-server, one router process can serve all three models: give each a section in a `--models-preset` file
and start it with `--models-memory-margin` so it unloads whichever ones the next model needs room for. Each section's
name is the model id that goes in these settings.

`server.env` is gitignored.

#### A cloud model

The server deployment doesn't support the opt-in cloud model yet: the app refuses to start if `Ollo:Cloud:Provider`
is set while it reaches its model server through the socket. That keeps the guarantee below exact (the app reaches
nothing but the socket). Admitting a provider would take more than a setting: the app's container has no network, the
pod's firewall allows its user loopback only, and the providers' addresses change behind their CDNs, so they can't be
pinned in nftables. It needs an allowlist proxy inside the pod, like Docker's, that admits the one host by name. Until
that is built, use the Mac app on This Mac or the Docker setup if you want a cloud model
([SECURITY.md](../SECURITY.md#the-opt-in-cloud-model)).

### 4. Make the keys, then deploy

The app has two keys, each 40 random letters and digits: the user key for the page, and the sync key for the sync
job ([SECURITY.md](../SECURITY.md#keys)). Make each one with

```bash
LC_ALL=C tr -dc A-Za-z0-9 </dev/urandom | head -c 40; echo
```

and save it wherever you keep secrets. `keys.sh` gets each key in one of two ways:

- **From a command** that prints it, when you set `OLLO_SYNC_KEY_COMMAND` and `OLLO_USER_KEY_COMMAND`. Each runs
  with `/bin/sh -c` and no input; the first line it prints, trimmed, is the key. Only its error output is ever shown.
  For the sync key, for example (the user key's is the same with its own item):

  | Kept in | `OLLO_SYNC_KEY_COMMAND` |
  |---|---|
  | 1Password | `op read "op://<vault>/Ollo sync key/password"` |
  | Bitwarden | `bw get password "Ollo sync key"` |
  | pass | `pass show ollo/sync-key` |
  | The macOS Keychain | `security find-generic-password -s "Ollo sync key" -w` |

  To save a key in the Keychain that way, run `security add-generic-password -a "$USER" -s "Ollo sync key" -w`,
  which asks for it.
- **Typed,** for a key with no command: `keys.sh` asks at a hidden prompt, or reads it from standard input (the sync
  key first, then the user key, one per line).

```bash
# optional: where the keys come from
export OLLO_SYNC_KEY_COMMAND='pass show ollo/sync-key' OLLO_USER_KEY_COMMAND='pass show ollo/user-key'
bash ops/server/deploy.sh
bash ops/server/keys.sh --tailscale
```

**`deploy.sh`:**
1. Installs `~/.local/bin/podstacks` for your account on the server. It's a small wrapper that runs a command as
   podstacks.
2. Copies the source to `/var/lib/podstacks/Ollo/src`, along with your settings. The keys aren't part of this.
3. Builds the image there, as podstacks. Every download in the build goes through the allowlist proxy.
4. Tries to install the pod. The first time, this stops at "no secrets.yaml yet". That's expected.

**`keys.sh --tailscale`:**
1. Gets the two keys from their commands, or asks for them, and asks for the Tailscale auth key at a hidden prompt.
2. Sends them over ssh's standard input to a file that only podstacks can read. The model server's key is added on
   the server itself.
3. Installs the pod and starts it. The first time, it pulls the Tailscale image, pinned by its digest in `pod.yaml.in`.

The node then appears in your tailnet, and the page is at `https://<hostname>.<tailnet>.ts.net/`.

**Later:**
- After changing the code, run `bash ops/server/deploy.sh`.
- After changing the keys, run `bash ops/server/keys.sh`.

### What these scripts do with sudo

Only the server setup uses sudo, and only on the server. Nothing in this repository installs software or uses sudo
on your Mac.

- **Step 1** is the one time you run sudo as root yourself: to make podstacks and the rule that lets your account
  run commands as it.
- **`deploy.sh`** runs over ssh as your account. It writes `~/.local/bin/podstacks`, which runs a command with
  `sudo -u podstacks` under that rule, and runs everything else through it: the copy, the build and `install.sh`.
  Never as root.
- **`keys.sh`** runs `make-secrets.sh` and `install.sh` on the server the same way, as podstacks. On your Mac it runs
  only ssh and your key commands.
- **`install.sh`** (on the server) runs as podstacks and uses no sudo: Podman and `systemctl --user` in podstacks's
  own session.

## Each Mac

You install the apps yourself: Tailscale, signed in to the same tailnet and allowed to reach the node; Firefox or
Chrome; and Obsidian, if you want the notes there. To record the other side of calls in a browser, set up
[BlackHole](recording-calls.md).

### With the Mac app

Choose **A server** at first launch and give it the page's address. Settings → General → *Keep them in* is where it
gets the two keys ([mac/README.md](../mac/README.md)):

- **Nowhere** (the default): it asks each time it opens, and keeps them in memory until it quits.
- **This Mac's Keychain** (opt-in): it asks for them once, and keeps them there. macOS asks for your password the
  first time Ollo reads them, and again after each update while Ollo has no Developer ID.
- **A command:** one per key, as for `keys.sh` above, such as `op read …`, `bw get password …`, `pass show …` or
  `security find-generic-password … -w`. Ollo only reads keys this way, never writes them. **Test** in Settings runs
  a command and says whether it printed a valid key.

The app runs the sync job itself. With keys from a command and a [sync LaunchAgent](#a-launchagent-for-the-sync-job)
you set up, the LaunchAgent is the job instead, so it also runs while the app is closed, and the app keeps the sync
key's command in it current.

### Without the Mac app

The sync job is one shell script, `ops/mac/ollo-sync.sh`, built from what macOS ships (bash, curl, jq, shasum and
git; jq comes with macOS 15 and later). Each run sends what is waiting and exits. Run it by hand with the server's
address and a command for the sync key:

```bash
OLLO_URL=https://<hostname>.<tailnet>.ts.net/trax/graphql \
OLLO_SYNC_KEY_COMMAND='pass show ollo/sync-key' \
bash ops/mac/ollo-sync.sh
```

The command runs only on a run that has something to send, so an idle run never asks your password manager.
Before the key goes anywhere, the job checks that the server holds the same key (`POST /identity`, worked out with
`openssl`), so nothing else at that address ever gets it.
`OLLO_SYNC_KEY_FILE=<a file with the key>` works instead of a command.

To run it every 30 seconds, make it a LaunchAgent (next section), pointed at a copy of the script that stays put,
such as `~/Library/Application Support/Ollo/ollo-sync.sh`.

### A LaunchAgent for the sync job

Ollo never installs a LaunchAgent itself; with the Mac app it only reads and updates one you made. Save this as
`~/Library/LaunchAgents/net.traxsharp.ollo.sync.plist`, with your home folder, server and command in it (launchd
doesn't expand `~` or `$HOME`). It runs the script inside the Mac app; without the app, put your copy's path there
instead.

```xml
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>Label</key><string>net.traxsharp.ollo.sync</string>
  <key>ProgramArguments</key><array>
    <string>/bin/bash</string><string>/Applications/Ollo.app/Contents/Resources/ollo-sync.sh</string>
  </array>
  <key>EnvironmentVariables</key><dict>
    <key>OLLO_URL</key><string>https://box3.tail1234.ts.net/trax/graphql</string>
    <key>OLLO_SYNC_KEY_COMMAND</key><string>pass show ollo/sync-key</string>
  </dict>
  <key>StartInterval</key><integer>30</integer>
  <key>StandardOutPath</key><string>/Users/you/Library/Logs/Ollo/sync.log</string>
  <key>StandardErrorPath</key><string>/Users/you/Library/Logs/Ollo/sync.log</string>
</dict></plist>
```

```bash
mkdir -p ~/Library/Logs/Ollo
plutil -lint ~/Library/LaunchAgents/net.traxsharp.ollo.sync.plist
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/net.traxsharp.ollo.sync.plist
```

launchd runs the command with no terminal, so your password manager must be able to ask in a window of its own, or
be unlocked already; one that needs a terminal to unlock fails, and the log says so. To stop the job, run
`launchctl bootout gui/$(id -u)/net.traxsharp.ollo.sync` and delete the plist.

### Then, on every Mac

1. **Open the page** and paste the user key once.
2. **For the notes,** open `~/Ollo/notes` as an Obsidian vault. To back them up or share them, give the folder a
   private git repo on any git server (GitHub, Gitea, GitLab, your own). With the Mac app, use
   **Settings → Notes & Sync → Connect a Repo…**: an `https://` address keeps its access token in the Keychain, and an
   SSH address uses your SSH key. Without it, add the remote by hand. The sync job then commits, merges and pushes
   when you press **Sync** on the page, or on its own when auto-sync is on. A repo that already has commits (a README,
   or another Mac's notes) is merged with the vault the first time.
   ```bash
   git -C ~/Ollo/notes init
   git -C ~/Ollo/notes remote add origin <your repo's address>
   ```
   Don't put a password or token in the address: git keeps it in `.git/config` in plain text. The sync job leaves
   any user and password out of what it reports, but git's credential helper is the place for them. Each note carries
   the meeting's full transcript, anyone with access to the repo reads every one, auto-sync is on once it's
   connected, and a discarded meeting's note stays in the repo's history: read
   [Your notes repo](data.md#your-notes-repo) first.

## Running it

On the server, as your own account:

| | |
|---|---|
| Status | `podstacks systemctl --user status ollo` |
| Logs | `podstacks podman logs -f ollo-app` (or `ollo-ts`, `ollo-netfw`) |
| Restart | `podstacks systemctl --user restart ollo` |
| The node | `podstacks podman exec ollo-ts tailscale status` |

It starts at boot: linger is on, and the Quadlet unit is wanted by `default.target`.

## What the server sends out

- **The app:** nothing. Its container's only way out is the Unix socket to your model server. (The opt-in cloud model
  isn't supported here: [A cloud model](#a-cloud-model).)
- **The Tailscale node** (the `ts` container) talks to Tailscale's coordination server and, when two devices can't
  reach each other directly, its relay (DERP) servers. tailscaled would also upload its own logs to Tailscale; the
  pod turns that off (`--no-logs-no-support` in `pod.yaml.in`), which also opts the node out of Tailscale's support.
- **DNS** from the pod goes to 1.1.1.1 (Cloudflare) and 9.9.9.9 (Quad9), as `pod.yaml.in` sets.
- **The firewall** (`netfw.sh`) asks `https://1.1.1.1/cdn-cgi/trace` for the router's public address when it starts
  and every 5 minutes after, to block that address (a connection to it would reach the router's admin page from the
  LAN side). That tells Cloudflare, which already answers the pod's DNS, the server's public address and that it's up.
  It can't safely be done less often: the public address can change without anything on the server noticing, and the
  router would be open until the next look. To skip it, delete the lookup from `netfw.sh` and block your router's
  public address yourself.
- **The certificate:** `tailscale serve` gets the node an HTTPS certificate from Let's Encrypt, and every certificate
  is published in Certificate Transparency logs, so the node's full name is public. Pick a name that says nothing
  (step 3).

## What runs where

- **`ops/server/pod.yaml.in`:** the pod. `install.sh` fills in your settings and writes `deploy/pod.yaml`.
- **`ops/server/netfw.sh`:** the pod's firewall. It blocks the tailnet, your LAN, other Podman networks and your
  router's public address (looked up every 5 minutes, above). It refuses the app's user everything but loopback.
- **`ollo-llm.socket` and `ollo-llm.service`:** a systemd socket that only this pod mounts. It forwards to
  the model server on the host's loopback, which a rootless pod can't otherwise reach.
- **`make-apps-nouserns.py`:** builds the app's seccomp profile from Podman's default. It refuses new user
  namespaces, the mount API and the kernel keyring.
- **`build.sh`:** builds the image through the egress proxy. Rootless Podman can't put a build on a named network, so
  the build steps run in the network namespace of a "jail" container whose only way out is the proxy.
