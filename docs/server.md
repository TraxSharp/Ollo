# Running Ollo on a server

In the [Docker setup](../README.md#run-it-in-docker), everything runs in Docker on your Mac. You can instead run the app
on a Linux machine on your [Tailscale](https://tailscale.com) network. The server then does the transcription and
the summaries, and keeps the meetings. Each Mac runs only the browser page and a small sync job for the inbox and the
notes. This frees the Mac's CPU and memory, and lets you use a bigger model.

```
 Mac                                        Server (rootless Podman, user podstacks)
 ─────────────────────────                  ──────────────────────────────────────────────────────
 Firefox: the page          ──HTTPS──┐      pod "ollo"
 sync job (launchd, 30 s)   ──HTTPS──┼──▶     ts      tailnet node; HTTPS on 443 → 127.0.0.1:5400
   ~/Ollo/inbox, notes           │        netfw   the app's user may use loopback, nothing else
 1Password (the two keys)     Tailscale       app     transcribes, summarizes, writes notes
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
- **On your Mac:** this checkout, and ssh access to the server as your own account. Optionally 1Password with its CLI
  (Settings → Developer → "Integrate with 1Password CLI"), to keep the keys there (step 4).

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
- **`OLLO_TS_HOSTNAME`:** the node's name, which becomes the page's address.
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

### 4. Make the keys, then deploy

The app has two keys, each 40 random letters and digits: the user key for the page, and the sync key for the sync
job ([SECURITY.md](../SECURITY.md#keys)). Keep them in one of two places:

- **1Password.** Two Password items in your Private vault (or the vault `OLLO_VAULT` names), "Ollo sync key"
  and "Ollo user key". The Mac installer creates them if they're missing (see [Each Mac](#each-mac)), so you can
  run it first, or create them by hand. `keys.sh` reads them with `op read`.
- **Anywhere else**, such as another password manager. Make each key with
  `LC_ALL=C tr -dc A-Za-z0-9 </dev/urandom | head -c 40; echo` and keep it. Without the 1Password CLI, `keys.sh` asks
  for both at hidden prompts (`OLLO_KEYS=prompt` makes it ask even with the CLI installed).

```bash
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
1. Reads the two keys with `op read`, or asks for them, and asks for the Tailscale auth key at a hidden prompt.
2. Sends them over ssh's standard input to a file that only podstacks can read. The model server's key is added on
   the server itself.
3. Installs the pod and starts it. The first time, it pulls the Tailscale image, pinned by its digest in `pod.yaml.in`.

The node then appears in your tailnet, and the page is at `https://<hostname>.<tailnet>.ts.net/`.

**Later:**
- After changing the code, run `bash ops/server/deploy.sh`.
- After changing the keys, run `bash ops/server/keys.sh`.

## Each Mac

**With the Mac app,** choose **A server** at first launch and give it the page's address. In Settings → General,
*Keep them in* is where it gets the two keys: 1Password, this Mac's Keychain (it asks for them once), or nowhere (it
asks each time it opens); see [mac/README.md](../mac/README.md#keys-you-choose-where-theyre-kept). With the Keychain
or nowhere, the app runs the sync job itself, so you only need Tailscale (and Obsidian, for the notes). With
1Password, run the installer below too.

**Without the Mac app, or with the keys in 1Password,** the sync job runs as a LaunchAgent and reads the sync key from
1Password:

1. **Install the apps:**
   - Tailscale, signed in to the same tailnet, and allowed to reach the node;
   - Firefox or Chrome;
   - 1Password, with its CLI integration turned on;
   - Obsidian, if you want the notes there.
2. **To record the other side of calls,** set up [BlackHole](recording-calls.md).
3. **Run the installer:**
   ```bash
   OLLO_URL=https://<hostname>.<tailnet>.ts.net bash ops/mac/install.sh
   ```
   It checks that the server answers, and makes sure "Ollo sync key" and "Ollo user key" are in 1Password.
   It creates them if they're missing. A second person gets them shared from the host's 1Password. It then installs
   one shell script and a LaunchAgent, `net.traxsharp.ollo.sync`, which runs it every 30 seconds. Nothing from the
   project is built or run on the Mac.
4. **Open the page** and paste the user key once.
5. **For the notes,** open `~/Ollo/notes` as an Obsidian vault. To back them up or share them, give the folder a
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
   any user and password out of what it reports, but git's credential helper is the place for them.

To undo, run `bash ops/mac/uninstall.sh`. It removes the sync job, and leaves `~/Ollo` and the 1Password items.

## Running it

On the server, as your own account:

| | |
|---|---|
| Status | `podstacks systemctl --user status ollo` |
| Logs | `podstacks podman logs -f ollo-app` (or `ollo-ts`, `ollo-netfw`) |
| Restart | `podstacks systemctl --user restart ollo` |
| The node | `podstacks podman exec ollo-ts tailscale status` |

It starts at boot: linger is on, and the Quadlet unit is wanted by `default.target`.

## What runs where

- **`ops/server/pod.yaml.in`:** the pod. `install.sh` fills in your settings and writes `deploy/pod.yaml`.
- **`ops/server/netfw.sh`:** the pod's firewall. It blocks the tailnet, your LAN, other Podman networks and your
  router's public address. It refuses the app's user everything but loopback.
- **`ollo-llm.socket` and `ollo-llm.service`:** a systemd socket that only this pod mounts. It forwards to
  the model server on the host's loopback, which a rootless pod can't otherwise reach.
- **`make-apps-nouserns.py`:** builds the app's seccomp profile from Podman's default. It refuses new user
  namespaces, the mount API and the kernel keyring.
- **`build.sh`:** builds the image through the egress proxy. Rootless Podman can't put a build on a named network, so
  the build steps run in the network namespace of a "jail" container whose only way out is the proxy.
