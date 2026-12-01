# Security

Ollo handles recordings of conversations, so this page says plainly where they go, who can reach them, and what
the setup protects against.

## Reporting a vulnerability

Please report it privately, through GitHub's **Report a vulnerability** button on
[this repository's Security tab](https://github.com/TraxSharp/Ollo/security), not in a public issue. Include what
you found, how to reproduce it, and which setup it affects (Docker-only, server, or the Mac app's "This Mac").

If that button isn't there, open an issue that only asks for a private way to reach the maintainer, with no details
of the problem, and you'll get one.

Only the latest release is supported: fixes go into a new release, not into older ones.

## What it protects against

This section is about the Docker-only and server setups. The Mac app's "This Mac" mode protects less, and
[its own section](#this-mac-the-mac-app) says how.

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
- **The sync key** is for the sync job. It can deliver recordings, report on the vault, and send back what you
  changed in Obsidian: a meeting's title, date, project, tags, your notes and ticked action items, or a whole meeting
  brought back from its note, transcript included. So whoever holds it can change those details of a meeting, or add
  one. It cannot list, search, archive or discard meetings, or read them through GraphQL. It can read the notes
  waiting to go to your vault: each is the meeting's whole Obsidian note, with
  its summary, decisions, action items, your notes and the transcript. The app deletes its copy of a note once the
  sync job has fetched it, so a stolen sync key reads only the notes still in flight, and a meeting changed later
  becomes readable again until its new note is fetched.

In the Docker-only and server setups the app reads both from files mounted read-only, never from environment
variables (the Mac app hands them to its server on its stdin instead). It checks them on every request, and never
logs them.

- **Docker-only:** `ops/docker/local.sh` makes the keys inside a throwaway container with no network. It writes them
  straight into their volumes, readable only by the user that needs each one, and prints the user key once.
  `--rotate-keys` replaces both.
- **Server:** you keep the keys wherever you like, such as a password manager or the macOS Keychain.
  `ops/server/keys.sh` gets each from a command that prints it (`OLLO_SYNC_KEY_COMMAND`, `OLLO_USER_KEY_COMMAND`:
  for example `op read …`, `bw get password …`, `pass show …` or `security find-generic-password … -w`), or asks for it
  at a hidden prompt, and sends them over ssh's standard input to a file only the stack user can read. It shows a
  command's error output if it fails, never what it printed. No key is ever a command-line argument.
- **The sync job without the Mac app:** it reads the sync key from a command (`OLLO_SYNC_KEY_COMMAND`), run only on
  a run that has something to send, or from a file (`OLLO_SYNC_KEY_FILE`). It never logs the key or anything else
  the command printed.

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

## This Mac (the Mac app)

In this mode the Mac app runs Ollo's server itself, on your Mac, with no container around it.

- **What runs unsandboxed.** The server (the same .NET app as in the image, built in Docker by `mac/build-server.sh`
  and shipped inside the app), ffmpeg and the sherpa-onnx speech tools, and the sync job (`ops/mac/ollo-sync.sh`)
  all run as your own user. There is no seccomp profile, no egress proxy and no firewall: they can reach anything
  your user can, the network included. The server listens on `127.0.0.1` only, and every request still needs a key.
  The app you download from the releases is built from a tagged commit by this repository's release workflow
  (`.github/workflows/release.yml`) on GitHub's runners; you can also build it yourself (`mac/build.sh`). Releases are
  signed ad hoc for now, not with an Apple Developer ID, so macOS asks you to approve the first launch. Transcripts go
  only to the model server you choose in Settings → AI Models.
- **What is downloaded, once you agree.** About 600 MB of speech tools and models, into
  `~/Library/Application Support/Ollo/stt`: sherpa-onnx and the models from sherpa-onnx's GitHub releases, and
  ffmpeg from ffmpeg.martin-riedl.de. Every file is checked against a SHA-256 sum that ships inside the app (the same
  `ops/docker/models.sha256` the image uses, and `mac/Resources/stt-macos.sha256` for the macOS tools). The folder
  is put in place only once every file matches; anything that doesn't is deleted, never run. ffmpeg and ffprobe are
  GPL builds, run as separate programs and never shipped inside the app; [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)
  lists what each download is and its license.
- **Updates.** The app checks for updates with [Sparkle](https://sparkle-project.org): it fetches `appcast.xml`
  from this repository's latest release on GitHub, once a day if the automatic check is on (Settings → General; the
  app asks the first time), or when you choose **Check for Updates…**. It sends no data of yours, only what any
  download sends (and Sparkle's system profile is off). An update is installed only when you agree, and only if its
  signature matches the EdDSA public key inside the app ([docs/releasing.md](docs/releasing.md)). This and the first
  start's downloads are the app's only calls out, besides the model server you choose.
- **Where the keys can be kept** (Settings → General → *Keep them in*):
  - **This Mac's Keychain** (the default): generic passwords of service "Ollo" in your login Keychain.
  - **Nowhere:** in memory only. In this mode, two random keys made each launch; with a server, typed when the app
    opens and kept until it quits.
  - **A command:** one per key, such as your password manager's (`op read …`, `bw get password …`, `pass show …`,
    `security find-generic-password … -w`). Ollo runs it with `/bin/sh -c`, no input and a 60-second limit, and the
    first line it prints is the key. It shows a failing command's error output, never what it printed. Ollo only
    reads keys this way and never writes them: in this mode it makes the keys once and shows them for you to save.

  Wherever they come from, the server gets both keys on its stdin, and the sync job gets the sync key on its stdin.
  With a command, the sync job runs the sync key's command itself, only on a run that has something to send: the
  command is in its environment, the key never is. Keys are never on a command line, in an environment variable or in
  a file the app writes.
- **Where your data and logs live:**

  | What | Where |
  |---|---|
  | Meetings: the database, transcripts, summaries, notes waiting to be fetched | `~/Library/Application Support/Ollo/data` |
  | Speech tools and models | `~/Library/Application Support/Ollo/stt` |
  | Logs (`server.log`, `sync.log`) | `~/Library/Logs/Ollo` |
  | Inbox, Obsidian notes, the sync job's state | `~/Ollo` |
  | Settings | the app's preferences (`net.traxsharp.ollo`) |
  | The notes repo's access token (an `https://` remote) | your login Keychain, through git's `osxkeychain` helper, for that repo only |

- **Wiping it.** In Settings → Storage, choose **Uninstall Ollo…** and tick **Also delete my meetings**. That
  removes the app, its data, speech tools, logs and settings, Ollo's two keys in your Keychain, and the notes
  repo's access token if Ollo saved it (a git login you set up yourself stays). It leaves your notes and any keys
  in your password manager, so then run `rm -rf ~/Ollo`, delete the two keys from your password manager if you kept
  them there, and clear the site data for `127.0.0.1` in any browser you opened Ollo in.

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
