# Security

Ollo handles recordings of conversations, so this page says plainly where they go, who can reach them, and what
the setup protects against.

## Reporting a vulnerability

Please report it privately, through GitHub's **Report a vulnerability** button on this repository's Security tab,
not in a public issue. Include what you found, how to reproduce it, and which setup it affects (Docker-only or
server).

## What it protects against

- **Your recordings leaving your machine.** The app has no route to the internet. In the Docker-only setup its
  network is internal, and its one way out is a proxy that lets it reach a model server on your Mac (ports 1234 and
  11434) and nothing else. On a server, the app's container has no network at all: a firewall in its pod refuses
  everything but loopback, and it reaches the model server through a Unix socket.
- **Something in the build stealing from your machine.** Nothing from this repository is built or run on your Mac
  itself. Images are built in Docker's VM, or on the server, and every download goes through an allowlist proxy
  (`ops/docker/egress/squid.conf`). The base images are pinned by digest. NuGet packages are pinned by content hash
  (`packages.lock.json`, restored in locked mode). npm packages come from `package-lock.json` with install scripts
  off. The speech models and sherpa-onnx are checked against SHA-256 sums in the repository.
- **Other people on your network.** In the Docker-only setup the page listens on `127.0.0.1` only. On a server it's
  reachable only over your Tailscale network, through HTTPS, and only from the devices your tailnet policy allows.
- **A compromised container.** Containers run as non-root users, with read-only file systems, every Linux capability
  dropped, and `no-new-privileges`. On a server they also run under a dedicated no-login user with its own range of
  user IDs, and the app gets a seccomp profile that refuses new user namespaces, the mount API and the kernel keyring.

It does not protect against someone who already controls your Mac or the server, or who has your user key.

## Where your data lives, and for how long

| What | Where | For how long |
|---|---|---|
| A recording in progress | Your browser's IndexedDB | Until it's uploaded, then deleted |
| A file in `~/Ollo/inbox` | That folder | Until the app has it, then deleted (`OLLO_KEEP_RECORDINGS=1` keeps it in `~/Ollo/sent`) |
| The recording in the app | `intake/` in the app's data volume | Until the transcript is written, or the meeting is discarded, then deleted (`Ollo__KeepAudio=true` keeps it) |
| Transcripts, summaries, notes, the database | The app's data volume | Until you delete them |
| Notes in Obsidian | `~/Ollo/notes` | Yours. If you give that folder a git remote, the sync job pushes it there. |

Transcripts are sent to the model server you configure, to be summarized. It runs on your Mac or your server; if you
point `OLLO_MODEL_URL` somewhere else, they go there.

## Keys

There are two keys, each 40 random letters and digits.

- **The user key** is for the page. It is kept in your browser's local storage for the app's address, and the page
  sends it with every request.
- **The sync key** is for the sync job. It can deliver recordings and notes, but it cannot list, search, discard or
  change meetings. It can read the notes waiting to go to your vault: each is the meeting's whole Obsidian note, with
  its summary, decisions, action items, your notes and the transcript. The app deletes its copy of a note once the
  sync job has fetched it, so a stolen sync key reads only the notes still in flight, and a meeting changed later
  becomes readable again until its new note is fetched.

The app reads both from files mounted read-only, never from environment variables. It checks them on every request,
and never logs them.

- **Docker-only:** `ops/docker/local.sh` makes the keys inside a throwaway container with no network. It writes them
  straight into their volumes, readable only by the user that needs each one, and prints the user key once.
  `--rotate-keys` replaces both.
- **Server:** the keys live in 1Password on your Mac. `ops/server/keys.sh` reads them with `op read` and sends them
  over ssh's standard input to a file only the stack user can read. No key is ever a command-line argument.

When the Mac app opens the page in your browser (**Open in Browser**), it never puts the user key in the address.
It asks the server for a one-time code (`POST /key-handoff`, with the user key) and opens `<server>/#handoff=<code>`.
The page removes the code from the address at once and trades it for the key (`POST /key-handoff/redeem`). A code
works once, within 60 seconds, so the browser's history keeps nothing that opens Ollo.

## What answers without a key

- **`/trax/health`:** "Healthy", or not.
- **`/sync/state`:** three opaque values: a counter that changes when there are new notes, the id of the last "Sync
  now" request, and whether auto-sync is on. It lets the sync job stay idle without asking for its key. It reveals no
  meeting content.
- **`POST /key-handoff/redeem`:** the user key, for a one-time code the Mac app asked for with that key in the last
  60 seconds. Any other code gets 404.
- **`/` and the operations console's page:** the page's code only. Every piece of data they show comes through
  GraphQL, which needs a key.

Every GraphQL operation needs a key, and the server checks what that key's role may do. Operations aren't limited to
a fixed, registered list, so anyone holding the user key can send any query their role allows.

## Wiping everything

**Docker-only:**
```bash
docker compose --profile local down
docker volume rm ollo_data ollo_keys ollo_synckey
rm -rf ~/Ollo
```
Then clear the site data for `127.0.0.1:5400` in your browser.

**Server:** run `podstacks systemctl --user stop ollo`, then
`podstacks podman volume rm ollo_data ollo_ts-state`, then `sudo rm -rf /var/lib/podstacks/Ollo`. Remove
the node from your Tailscale admin console.
