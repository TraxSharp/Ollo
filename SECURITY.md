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
[its own section](#this-mac-the-mac-app) says how. Everything here assumes the cloud model is off, as it is by default;
[The opt-in cloud model](#the-opt-in-cloud-model) says what changes when you turn one on.

- **Your recordings leaving your machine.** The app has no route to the internet (with a cloud model on, one HTTPS
  host, and only for meetings outside Keep-local projects). In the Docker-only setup its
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
- **Something else answering at the app's address.** Before the page, the Mac app or the sync job sends its key, the
  app has to prove it holds the same key (see [The app proves who it is](#the-app-proves-who-it-is)). A program that
  took the port while Ollo was down gets no key. AI apps you connect to `/mcp` don't check this
  ([AI apps](#ai-apps-mcp)).
- **Transcripts going to a model server on the internet.** The model server must be on the same machine or a private
  network: 127.0.0.0/8 and ::1, 10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16, fc00::/7, fe80::/10, Tailscale
  (100.64.0.0/10 and fd7a:115c:a1e0::/48), or the names `localhost`, `host.docker.internal`, `*.ts.net` and
  `*.local`. 169.254.0.0/16 (where cloud metadata services live) is refused, and so is every other address, except
  the one host of a cloud model you turned on ([below](#the-opt-in-cloud-model)). The
  server refuses anything else at startup, and checks the resolved address of every connection it makes, so a DNS
  answer can't swap in a public one later. The Mac app's Settings applies the same table, and refuses other host
  names (such as `gpu-box.lan`): use the machine's IP address, or its `.local` or `.ts.net` name.
- **A compromised container.** Containers run as non-root users, with read-only file systems, every Linux capability
  dropped, and `no-new-privileges`. On a server they also run under a dedicated no-login user with its own range of
  user IDs, and the app gets a seccomp profile that refuses new user namespaces, the mount API and the kernel keyring.

It does not protect against someone who already controls your Mac or the server, or who has your user key. And it
can't stop an AI app you connect from sending what it reads to its model's provider.

The Docker-only setup relies on Docker's internal networks: use Docker Engine 26 or later (or 25.0.4 or later in
25.x; Docker Desktop 4.29 or later ships 26). Older versions let a container on an internal network send DNS queries
out through the host (CVE-2024-29018).

## What goes over the network

- **The Mac app, running everything on this Mac:** the speech tools and models, once you agree (GitHub, and
  ffmpeg.martin-riedl.de, a third-party build host for ffmpeg); the update check against this repository's GitHub
  releases, without cookies; your model server, on this Mac or your own network; the cloud model's host, if you turn
  one on; your notes repo, if you connect one.
- **The Mac app with a server:** the update check, your notes repo, and the server over Tailscale (HTTPS).
- **Docker only:** the app reaches the model server on your Mac and nothing else, apart from the cloud model's host
  if you turn one on. The image build downloads through the allowlist proxy.
- **A server:** the app reaches only the model server, through a Unix socket. The Tailscale node talks to Tailscale's
  coordination and relay servers, with its log upload turned off (`--no-logs-no-support`); the pod's DNS goes to
  1.1.1.1 and 9.9.9.9; and the pod's firewall asks 1.1.1.1 for the router's public address every 5 minutes. The node's
  HTTPS certificate puts its name (`<name>.<tailnet>.ts.net`) in public Certificate Transparency logs, so pick a name
  that says nothing ([docs/server.md](docs/server.md#what-the-server-sends-out)).

## Where your data lives, and for how long

| What | Where | For how long |
|---|---|---|
| A recording in progress | Your browser's IndexedDB | Until it's uploaded, then deleted |
| A file in `~/Ollo/inbox` | That folder | Until the app has it, then deleted (`OLLO_KEEP_RECORDINGS=1` keeps it in `~/Ollo/sent`) |
| The recording in the app | `intake/` in the app's data volume | Until the transcript is written, or the meeting is discarded, then deleted (`Ollo__KeepAudio=true` keeps it) |
| Transcripts, summaries, notes, the database | The app's data volume | Until you delete them |
| A recording the app refused | `~/Ollo/refused` | Until you delete it |
| Notes in Obsidian | `~/Ollo/notes` | Yours. If you give that folder a git remote, the sync job pushes it there (below). |
| The app's run history | The database | Each run is kept, but not its input or output: no transcript, summary or question |

The folders under `~/Ollo` are readable by your user only, and so is each note the sync job writes.

**The model server** reads whole transcripts: [docs/data.md](docs/data.md#what-the-model-server-sees) lists what it's
sent. It runs on your Mac, your server or your own network, and may keep its own logs of it: LM Studio keeps every
request in `~/.lmstudio/server-logs` until you delete it ([docs/data.md](docs/data.md#the-model-servers-own-logs)).
On a Mac, the Mac app checks that whatever listens on a loopback model port runs as your own user, so another account
on the Mac can't take the port and receive transcripts. The server in Docker or on a Linux machine can't see other
users' processes, so it can't check this: on a shared server, start your model server before Ollo and keep it
running, or give it a Unix socket as the server setup does.

**Your notes repo,** if you connect one, gets each meeting's full transcript, and anyone with access to it reads every
meeting. Auto-sync is on once a repo is connected. A discarded meeting's note leaves the repo's files on the next push
but stays in its git history, in every clone, until you purge it by hand
([docs/data.md](docs/data.md#purging-a-note-from-the-repos-history)).

## Keys

There are two keys, each 40 random letters and digits.

- **The user key** is for the page. It is kept in your browser's session storage for the app's address (gone when
  you close the tab), and the page sends it with every request. An AI app you connect to `/mcp` holds it too, in
  its own settings ([AI apps](#ai-apps-mcp)).
- **The sync key** is for the sync job. It can deliver recordings, report on the vault, and send back what you
  changed in Obsidian: a meeting's title, date, project, tags, your notes and ticked action items, or a whole meeting
  brought back from its note, transcript included. So whoever holds it can change those details of a meeting, or add
  one. It cannot list, search, archive or discard meetings, or read them through GraphQL. It can read the notes
  waiting to go to your vault: each is the meeting's whole Obsidian note, with
  its summary, decisions, action items, your notes and the transcript. The app deletes its copy of a note once the
  sync job has fetched it, so a stolen sync key reads only the notes still in flight, and a meeting changed later
  becomes readable again until its new note is fetched.

A cloud model's API key, if you turn one on, is kept the same way ([The opt-in cloud model](#the-opt-in-cloud-model)).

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

## The app proves who it is

The page, the Mac app and the sync job each check, before they send their key, that the app at the other end holds
the same key. Each sends `POST /identity` with a fresh random nonce (32 bytes, base64url) and which key it means
(`user` or `sync`), and the app answers `HMAC-SHA256(key, "ollo-identity:" + nonce)`. The answer proves the app holds
the key without revealing it, and a fresh nonce means an old answer can't be replayed.

- **The Mac app** checks with the user key after the server is healthy and after every restart, before it loads the
  page or starts the sync job. On a wrong or missing answer it shows the failure and sends no key. When the server
  stops, the window shows the status page at once and the sync job stops.
- **The page** checks with WebCrypto before its first request with the key, and again after a failed request or a
  reconnect. On a wrong answer it stops and says "This isn't your Ollo server".
- **The sync job** checks with the sync key before the first request in a run that carries it, using `openssl`. On a
  wrong or missing answer it logs why and sends nothing.

## What answers without a key

- **`/trax/health`:** "Healthy", or not.
- **`/sync/state`:** three values: an opaque random token that changes when there are new notes (it says nothing
  about when), the id of the last "Sync now" request, and whether auto-sync is on. It lets the sync job stay idle
  without asking for its key. It reveals no meeting content.
- **`POST /identity`:** the proof described above, for a nonce of exactly 43 base64url characters. It reveals nothing
  about the key, and is rate-limited.
- **`POST /key-handoff/redeem`:** the user key, for a one-time code the Mac app asked for with that key in the last
  60 seconds. Any other code gets 404.
- **`/` and the operations console's page:** the page's code only. Every piece of data they show comes through
  GraphQL, which needs a key.

- **`GET /.well-known/oauth-protected-resource` and `/.well-known/oauth-authorization-server`:** 404. An AI app that
  is refused looks there for a sign-in; there is none.

Every GraphQL operation needs a key, and the server checks what that key's role may do. Operations aren't limited to
a fixed, registered list, so anyone holding the user key can send any query their role allows.

## The opt-in cloud model

Off by default. When it is off, nothing on this page changes: the model server must be on your machine or your own
network, and every other address is refused. You can turn on one cloud model for the summaries, the checks, Ask and
the live agenda: **Anthropic** (Claude, `https://api.anthropic.com/v1`), **OpenAI** (`https://api.openai.com/v1`), or
**another OpenAI-compatible API** at an `https://` address you give. Speech recognition never uses it.

- **You agree first, once.** The Mac app (Settings → AI Models → Turn On…) and `ops/docker/local.sh --cloud` show
  the same warning before anything is sent. It lists what is sent, says the provider's terms decide how long it keeps
  it and whether it trains on it, and says that the people on your calls should be told. The day you agree is kept
  as a setting (`Ollo:Cloud:Consent`), and without it the server refuses to start with a cloud provider set. Turning it
  off (Settings → Turn Off, or `local.sh --cloud-off`) forgets the agreement and the key (a key command you gave
  the Mac app stays in its settings, unused).
- **What is sent, for each meeting outside a Keep-local project:** the transcript, with the names you gave the
  speakers, your title, the date, your notes and your notes at moments in the meeting, the tags you use, your
  corrections' spellings and your projects' names, to write the summary; the summary's points with the lines they
  cite, and the project's open action items and decisions from earlier meetings, to check and follow them up; for a
  meeting with no project, your projects' recent meeting titles and gists, to suggest where it belongs; while
  recording, the newest lines every 20 seconds with the project's memory (the live agenda), the whole live transcript
  every 5 minutes ("so far"), and the stretch you ask Catch me up about; your Ask questions, with the notes and
  passages of the meetings found for them; and, with the provider's embedding model (OpenAI's, when you have no local
  one), the text of your meetings, earlier ones included, and of what is searched for, to search by meaning. The audio
  is never sent. [docs/data.md](docs/data.md#what-the-model-server-sees) lists each request. The health check also
  asks the provider for its model list (`GET /models`) every 5 minutes, which carries the key and nothing of yours.
- **Exactly one more address.** The server allows the cloud model's one host and port, and only over HTTPS with the
  certificate checked against the system's roots: no plain HTTP, no other host, no redirect followed (a 3xx is an
  error), no cookies. The check happens on every connection, before the host name is even looked up
  (`Cloud/CloudConnections.cs`). Every address other than that host stays as before: on your machine or your own
  network, or refused. In Docker the app still has no route out: the allowlist proxy gets one more rule, generated
  from `OLLO_CLOUD_HOST` when the cloud model is on (`acl cloud_host dstdomain -n <host>` and
  `http_access allow app_net CONNECT cloud_host SSL_ports`), and none when it is off.
- **The key.** It is a secret like Ollo's own keys: in the Mac app, kept where you keep those (nowhere, the Keychain,
  or a command such as your password manager's) and handed to the server on its stdin (`Cloud=` beside `Sync=` and
  `User=`); in Docker, a file in the `ollo_keys` volume (`Ollo__Cloud__ApiKey`, readable by the app's user only),
  written by `local.sh --cloud` over stdin from `OLLO_CLOUD_KEY_COMMAND` or a hidden prompt. It is never a command-line
  argument or an environment variable, never in a URL (it goes in the `x-api-key` or `Authorization` header), never
  logged, and the page's Settings shows only "set".
- **Keep local.** A project marked Keep local (its ⋯ menu) never reaches the cloud model: its summaries and checks,
  Ask within it, and its recordings' live agenda go to your own model server only. With no local model, they wait,
  and the page says "Local only: no local model connected". Ask across projects leaves Keep-local meetings out and
  says how many. The cloud model isn't told that Keep-local projects exist: their names, tags and meetings are left
  out of what it sees with other meetings, and so are their memory and Brief when a recording is moved out of one. A
  meeting with no project isn't kept local. A recording goes where the project it is filed under at that moment says,
  so file it before you start: lines said while it had no project may already have gone. Keep local works from when
  you turn it on; what was sent before stays with the provider.
- **You can see it.** While a cloud model is on, the sidebar says so on every view (*Summaries: Claude (cloud)*),
  and each summary and Ask answer says which model wrote it, and whether in the cloud.
- **What it can't protect.** What you send is then under the provider's terms and control: its retention, its
  training, its staff and its security. Whoever holds the API key can spend on your account. And Ollo can't tell what
  a custom endpoint does with what it gets.
- **Not on a server yet.** The server deployment refuses to start with a cloud model (`Ollo:Cloud:Provider` set
  while `Ollo:ModelSocket` is): its app container has no network at all, and reaches the model server through a Unix
  socket. Admitting one host there would mean a proxy inside the pod, since the providers' addresses change behind
  their CDNs and can't be pinned in the firewall. Until that is built, a server's meetings stay on the server.

## AI apps (MCP)

`/mcp` serves your meetings to AI apps (Claude Code, Claude Desktop, Cursor…) over the Model Context Protocol's
Streamable HTTP transport ([docs/using.md](docs/using.md#use-your-meetings-from-claude-and-other-ai-apps)). It is
on the app's own listener, so it is reachable exactly where the page is: `127.0.0.1` in the Docker-only setup and the
Mac app, your tailnet on a server.

- **It needs the user key,** as `X-Api-Key`, on every request. No key or a wrong one is 401; the sync key is 403.
- **It only reads.** Its five tools search and list meetings, and read one meeting's notes and transcript. None of
  them moves a machine or writes a file, and no tool takes a free-form query: each reads what the page shows, without
  the items you dismissed in Review and without discarded meetings.
- **Held to what every route is:** the Host allowlist (`Ollo:AllowedHosts`), which also stops DNS rebinding. On top
  of that it refuses a request whose `Origin` is another site (a browser page elsewhere), anything but
  `application/json`, a body over 64 KB, and more than 120 requests a minute. It keeps no session and sends nothing
  unasked (`GET` and `DELETE` are 405).
- **Answers are bounded:** at most 25 meetings a search, 200 action items or 50 meetings a list, 1,000 transcript
  lines (and about 60,000 characters) a page, with the offset of the next page.
- **What it can't protect.** The AI app sends what it fetches to its model, so with a cloud model your meetings go
  to that provider ([docs/data.md](docs/data.md#ai-apps-you-connect)). The app keeps the user key in its own
  settings, usually in plain text, and anything that reads them can read every meeting. And unlike the page, the
  Mac app and the sync job, an AI app doesn't check that Ollo answers before it sends the key: a program that took
  Ollo's port while Ollo was down would get it. Rotate the user key if you think that happened.

## This Mac (the Mac app)

In this mode the Mac app runs Ollo's server itself, on your Mac, with no container around it.

- **What runs unsandboxed.** The server (the same .NET app as in the image, built in Docker by `mac/build-server.sh`
  and shipped inside the app), ffmpeg and the sherpa-onnx speech tools, and the sync job (`ops/mac/ollo-sync.sh`)
  all run as your own user. There is no seccomp profile, no egress proxy and no firewall: they can reach anything
  your user can, the network included. The server listens on `127.0.0.1` only, and every request still needs a key.
  The model server it talks to must be on this Mac or your own network; Settings refuses any other address. A cloud
  model you turn on is the one exception, enforced by the server ([above](#the-opt-in-cloud-model)). Your
  files are made readable by you only (the app runs with umask 077, and `~/Ollo` and its folders are 0700).
  The app you download from the releases is built from a tagged commit by this repository's release workflow
  (`.github/workflows/release.yml`) on GitHub's runners; you can also build it yourself (`mac/build.sh`). Releases are
  signed ad hoc for now, not with an Apple Developer ID, so macOS asks you to approve the first launch. Transcripts go
  only to the model server you choose in Settings → AI Models, and, if you turn one on, to the cloud model, for
  meetings outside Keep-local projects.
- **What is downloaded, once you agree.** About 600 MB of speech tools and models, into
  `~/Library/Application Support/Ollo/stt`: sherpa-onnx and the models from sherpa-onnx's GitHub releases, and
  ffmpeg from ffmpeg.martin-riedl.de, a third-party build host for ffmpeg. Every archive and every file is checked
  against a SHA-256 sum that ships inside the app (the same `ops/docker/models.sha256` the image uses, and
  `mac/Resources/stt-macos.sha256` for the macOS tools). Each archive is unpacked into a folder of its own, and only
  the pinned files it should hold are installed; anything else is deleted, never run. The tools are hashed again
  before they run. ffmpeg and ffprobe are
  GPL builds, run as separate programs and never shipped inside the app; [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)
  lists what each download is and its license.
- **Updates.** The app checks for updates with [Sparkle](https://sparkle-project.org): it fetches `appcast.xml`
  from this repository's latest release on GitHub, once a day if the automatic check is on (Settings → General; the
  app asks the first time), or when you choose **Check for Updates…**. It sends no data of yours, only what any
  download sends: no cookies are stored or sent, and Sparkle's system profile is off. The appcast carries the release
  notes as text, so the update dialog loads nothing else, and it is itself signed. An update is installed only when
  you agree, and only if its signature matches the EdDSA public key inside the app
  ([docs/releasing.md](docs/releasing.md)). That key's private half is a secret of this repository's `release`
  environment on GitHub, and is in the maintainer's own Keychain: someone who took over the maintainer's GitHub
  account could sign an update. Each release waits for the maintainer's approval, and you can turn the check off.
- **The app's only calls out** are these: the first start's downloads (once you agree), the update check, the model
  server you choose, the cloud model's host if you turn one on, and your notes repo if you connect one.
- **`ollo://` links** that record, mute or sync always ask first, whichever app is in front, since a link can come
  from any app or web page. Shortcuts actions and Ollo's own menus act at once.
- **What the page can ask the app for.** The window takes messages only from the server's own page, in its main
  frame, and only a fixed few: open a Settings tab or a System Settings page, record this Mac's sound, report the
  recording and the vault, the calendar event happening now, share text (with an `http`/`https` link), print the
  page, and add items to Reminders. Each is checked for its fields, their types, lengths and counts, and anything
  else is ignored (`mac/Sources/Ollo/PageBridge.swift`). Links in the page open other apps only for `http`, `https`,
  `mailto`, `things`, `omnifocus` and `todoist`. Someone who could change the page (the server) could share or
  print what it shows through macOS's own panels, add reminders, or read the event happening now (its title, times
  and the people invited), if the calendar is on.
- **The live panel** is a second web view of the same page, at `/?view=live-panel` on the same server, signed in
  the same way (the user key in memory, never in its address or a file) and sharing the window's website data store.
  It is held to the same rules, and to narrower ones: it goes nowhere on the server but that page, takes messages
  only from it in its main frame through the same checks, and acts only on the calendar event, Settings tabs and
  places on the Mac, its own reload and a sync request. It never gets the microphone and never downloads. It drops
  its page and key whenever the window does (the server stopped). It floats above other apps, so what it shows (the
  meeting's agenda and live notes) can be seen by anyone who sees your screen, a shared screen included: hide it
  (its close button, or Settings → Recording) before sharing your screen.
- **The calendar and Reminders** are reached with EventKit, on this Mac. The calendar is off until you turn it on in
  Settings → Calendar, and macOS asks for each (calendars when you turn it on, Reminders the first time the page
  adds one). A reminder to record only offers a Record button; nothing records without your press.
- **Where the keys can be kept** (Settings → General → *Keep them in*):
  - **Nowhere** (the default): in memory only. On this Mac, two random keys made each launch; with a server, typed
    when the app opens and kept until it quits. Nothing is stored, and no password is asked.
  - **This Mac's Keychain** (opt-in): generic passwords of service "Ollo" in your login Keychain. macOS asks for your
    password the first time Ollo reads them, and again after each update while Ollo has no Developer ID.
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
  | Logs (`app.log`, `server.log`, `sync.log`; the sync log names meetings by hash, never by title) | `~/Library/Logs/Ollo` |
  | Inbox, Obsidian notes, refused recordings, the sync job's state (readable by your user only) | `~/Ollo` |
  | The page's storage and caches (a recording in progress until it's uploaded) | `~/Library/WebKit/net.traxsharp.ollo`, `~/Library/Caches/net.traxsharp.ollo`, `~/Library/HTTPStorages/net.traxsharp.ollo` |
  | Settings | the app's preferences (`net.traxsharp.ollo`) |
  | The notes repo's access token (an `https://` remote) | your login Keychain, through git's `osxkeychain` helper, for that repo only |

- **Spotlight and Time Machine.** The app keeps Spotlight out of its data folder; the notes vault stays indexed like
  any folder of yours. Time Machine backs both up, so a discarded meeting stays in older backups
  ([docs/data.md](docs/data.md#spotlight-and-time-machine) says how to exclude them).
- **A failed transcription** keeps its recording and work files until you press **Retry** or **Discard**.
- **Wiping it.** In Settings → Storage, choose **Uninstall Ollo…** and tick **Also delete my meetings**. That
  removes the app, its data, speech tools, logs and settings, the page's WebKit storage and caches, Ollo's two keys in your Keychain, and the notes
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
the node from your Tailscale admin console. The node's name stays in public Certificate Transparency logs
([docs/server.md](docs/server.md#what-the-server-sends-out)).

**Anywhere:** a model server's own logs (LM Studio's `~/.lmstudio/server-logs`), Time Machine backups, and your notes
repo's history are outside Ollo: [docs/data.md](docs/data.md) says how to clear each.
