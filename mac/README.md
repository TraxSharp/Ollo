# Ollo for Mac

One app: Ollo in a window of its own, an item in the menu bar, and shortcuts from any app. It runs Ollo in one
of two ways, chosen on first launch and changed in Settings (⌘,):

- **This Mac.** The app runs Ollo's own server, listening only on 127.0.0.1, and transcribes here. Summaries and Ask
  use your model server (LM Studio, Ollama, llama-server: any OpenAI-compatible API). No server, Tailscale or Docker.
- **A server.** The app shows the page of Ollo running on another machine on your tailnet ([docs/server.md](../docs/server.md)).

The browser keeps working as before in both: the page is the same.

## Build

```bash
bash mac/build-server.sh      # the server for "This Mac", built in Docker → mac/build/server (once per change to it)
bash mac/build.sh --install   # → /Applications/Ollo.app, and opens it
swift test --package-path mac # the app's tests (swift-testing; git ones use temporary folders, never your config)
```

A release (the Release workflow runs these from the tag it cuts, [docs/releasing.md](../docs/releasing.md)):

```bash
bash mac/build.sh --release --version 1.2.3 --build 45   # version and build number stamped into the app's Info.plist
bash mac/make-dmg.sh                                     # → mac/build/Ollo-1.2.3.dmg: the app and an Applications link
bash mac/test-dmg.sh                                     # mounts it and checks the window's layout (CI runs both)
```

The disk image's window (a background drawn by `Resources/render-dmg-background.swift`, with the icons placed on
its arrow) is written by dmgbuild. The scripts never install it; set it up once, from the hash-pinned wheels:

```bash
python3 -m venv mac/.venv-dmg && mac/.venv-dmg/bin/pip install --require-hashes --no-deps --only-binary :all: -r mac/dmg-requirements.txt
```

`--release` needs mac/build/server and `THIRD_PARTY_NOTICES.md` at the repo root (`ops/licenses/notices.sh`), which
the app carries with `LICENSE` (Ollo → Acknowledgements). The build number must grow with every release: updates
compare it. Both scripts sign with `MAC_SIGN_IDENTITY`, ad hoc (`-`) by default; with a Developer ID identity, every
Mach-O inside gets the hardened runtime and a secure timestamp, and the server `Resources/OlloServer.entitlements`
(.NET's JIT), ready for notarization.

If `swift test` fails with "plugin for module 'TestingMacros' not found" (SwiftPM in the Swift 6.4 command line
tools sometimes loses it, often after a plain `swift build` or a new file), remove
`mac/.build/out/Intermediates.noindex/SwiftExplicitPrecompiledModules` and run it again.

The server is built in Docker through the egress proxy, like everything else here; only the Swift app is compiled on
the Mac (Xcode command line tools). Without mac/build/server, the app can only connect to a server. Signed ad hoc,
which is enough on your own Mac; someone else opening an ad hoc build meets Gatekeeper once (see Updates).

### QA build

`bash ops/qa/mac-up.sh` builds and opens **Ollo QA** (`bash mac/build.sh --qa` → `mac/build/Ollo QA.app`), a copy for
trying changes by hand that never meets your real Ollo or its data: bundle id `net.traxsharp.ollo.qa` (its own
defaults, Keychain service "Ollo QA", permissions and notifications), links `ollo-qa://`, no updates, no global
shortcuts, the sync LaunchAgent left alone; meetings, speech tools and notes in `~/Library/Application Support/Ollo QA`,
logs in `~/Library/Logs/Ollo QA`, the server on port 5420, and its server built from the checkout into `ops/qa/.qa`.
The calendar and Reminders are fakes: the calendar is `ops/qa/calendar.json` with fresh times (`mac-up.sh --calendar`
renews them), and Reminders writes to `reminders.json` in that folder. All of this is compiled in only with
`-DOLLO_QA` (`QA` and `Flavor` in `Sources/Ollo/Paths.swift`, `QAFakeCalendar` in `MeetingCalendar.swift`); without it
the app compiles to the same bytes as before the QA build existed, so keep `Flavor`'s uses on the lines they replace.
`bash ops/qa/mac-down.sh` removes all of it, permissions included (`.claude/skills/qa/SKILL.md` has the rest).

## Updates

The app updates itself with [Sparkle](https://sparkle-project.org) 2 (pinned in `Package.swift`). It reads the latest
GitHub release's `appcast.xml` (`SUFeedURL` in `Resources/Info.plist`) and installs an update only if it is signed
with the private half of the key in `Resources/sparkle-public-key.txt`, which `build.sh --release` writes into the app
(`SUPublicEDKey`). A build without that key (any build made without `--release`, or before the key exists) doesn't
update itself, and *Check for Updates…* says so. Making the key and a release: [docs/releasing.md](../docs/releasing.md).

What Sparkle does with an app signed ad hoc, as releases are until there is a Developer ID:

- **Updates work.** Sparkle accepts an update when *either* its EdDSA signature matches the running app's
  `SUPublicEDKey` *or* the old and new apps have the same code-signing identity (`SUUpdateValidator`). An ad hoc app
  has no identity that stays the same between builds, so the EdDSA signature alone is what lets an update in; without
  `SUPublicEDKey` no update could be checked, which is why such a build has updates off. Sparkle doesn't need a
  Developer ID (its maintainer says so); Apple's Gatekeeper is what makes one worth having.
- **Library validation.** Under the hardened runtime, an ad hoc app can't load an ad hoc Sparkle.framework (dyld:
  "mapping process and mapped file (non-platform) have different Team IDs"; checked on this Mac). So an ad hoc build,
  and only that, is signed with `com.apple.security.cs.disable-library-validation`. Signed with a Developer ID, the
  app and Sparkle share a Team ID and validation stays on. Sparkle's XPC services are only for sandboxed apps and are
  left out.
- **Quarantine.** The docs don't say; Sparkle's maintainer confirms that the installed update carries no quarantine
  flag, though macOS still runs some checks on its first launch. Only the first copy, from the downloaded DMG, meets
  Gatekeeper: on macOS 15 and later an ad hoc app needs System Settings → Privacy & Security → *Open Anyway* once.
- **Translocation and read-only volumes.** Sparkle can't replace an app that runs from the DMG or from a translocated
  copy (a quarantined app opened where it was downloaded), and by default doesn't tell you. So Ollo offers to move
  itself to Applications when it runs from either.
- **No cookies, no profile.** Sparkle fetches the feed with URLSession's shared cookie storage, and GitHub sets
  cookies. Ollo refuses all cookies there before Sparkle starts (and forgets any kept from before), so the update
  check neither keeps nor sends any. `SUEnableSystemProfiling` is off: no system profile goes with it.
- **Checking on its own.** Sparkle asks on the second launch whether to check automatically (*Check Automatically*
  is the default button); Settings → General changes it later.

## What "This Mac" needs, and where it goes

The app is about 190 MB (the server, self-contained). The speech tools and models are not inside it, and nothing is
downloaded until you say so. The first start on this Mac asks first, listing what it would fetch:

| What | From | Size |
|---|---|---|
| Speech tools (sherpa-onnx 2.0.3) | github.com (sherpa-onnx's releases) | 20 MB |
| Audio converter (ffmpeg 9.1) | ffmpeg.martin-riedl.de | 29 MB |
| Audio reader (ffprobe 9.1) | ffmpeg.martin-riedl.de | 29 MB |
| Speech model (Parakeet TDT 0.6B v3) | github.com | 487 MB |
| Speaker model (pyannote 3.0) | github.com | 7 MB |
| Voice model (CAM++) | github.com | 30 MB |
| Voice activity model (Silero) | github.com | 0.6 MB |
| **In all** | | **about 602 MB** |

They go in `~/Library/Application Support/Ollo/stt`, from the same places the server image gets them. Each download
is checked against its own SHA-256 pinned in `SpeechTools.swift`, and every file Ollo uses against one that ships with
the app (`ops/docker/models.sha256`, `mac/Resources/stt-macos.sha256`). Each archive is unpacked in a folder of its
own, and only the pinned files (and the models' READMEs and licence) are taken from it: sherpa-onnx's other tools,
its headers and the models' scripts and samples are left behind. The folder is put in place only once everything
matches, and anything that doesn't is thrown away, never run. Before each start, Ollo removes anything else that
has appeared in the folder and hashes the tools and libraries again (only those changed since it last did).

*Download* fetches them and remembers the yes. *Not Now* is remembered too: Ollo starts without them, and everything
works but transcription. Settings → AI Models → *Download…* asks again, and so does starting a recording without them
(once per launch). Once they're downloaded, Ollo never asks again.

| What | Where |
|---|---|
| Meetings (`meetings.db`, transcripts) | `~/Library/Application Support/Ollo/data` (Spotlight skips it: `.metadata_never_index`) |
| Speech tools and models | `~/Library/Application Support/Ollo/stt` |
| Logs | `~/Library/Logs/Ollo/server.log`, `sync.log` |
| Inbox and Obsidian notes | `~/Ollo`, as before |

The app makes `~/Ollo` and its `inbox`, `notes`, `refused` and `sent` folders for you alone (0700), and tightens
them if they're looser. It runs with umask 077, so every file it, the server and the sync job write is yours only.

The notes and inbox sync is the same script as the sync job's (`ops/mac/ollo-sync.sh`), run by the app every 30
seconds against 127.0.0.1. If the sync job for a server (`net.traxsharp.ollo.sync`) is on, the app offers to turn it off, so
recordings and notes don't go to both; switching back to a server turns it on again.

## Keys: you choose where they're kept

Ollo has two keys: the user key opens it, the sync key sends recordings and notes. Settings → General → *Keep them
in* chooses one place, and a failed read says so: it never falls back to another place.

| Where | | |
|---|---|---|
| **Nowhere** (the default) | This Mac | Two random keys each launch, in memory only. They only keep other apps and websites from reaching Ollo on 127.0.0.1. Nothing is stored and no password is asked. |
| | A server | The app asks for them when it opens and keeps them until it quits. |
| **This Mac's Keychain** (opt-in) | Either mode | Generic passwords "Ollo user key" and "Ollo sync key" in the login Keychain. On this Mac they're made once; for a server, the app asks for the ones its setup printed. macOS asks for your password the first time Ollo reads them, and again after each update while Ollo has no Developer ID. |
| **A command** | Either mode | Two commands you set, one per key, such as your password manager's command-line tool. Ollo only reads them: it never writes a key there. |

A command runs as `/bin/sh -c '<command>'`, with no stdin, `/opt/homebrew/bin` and `/usr/local/bin` added to the
PATH (an app opened from Finder doesn't get your shell's), and a minute to finish, so a password manager can ask to be
unlocked. The first line it prints, trimmed, is the key, and it must look like one (32 or more letters and digits).
A command that fails, takes too long, prints nothing or prints something else shows the end of its stderr, never what
it printed. *Test*, next to each command in Settings, runs it and says only "OK, a valid key" or what went wrong.

Examples, for the user key (the sync key's are the same with "sync"):

| Password manager | Command |
|---|---|
| 1Password | `op read "op://<vault>/Ollo user key/password"` |
| Bitwarden | `bw get password "Ollo user key"` (`bw` needs an unlocked session, `BW_SESSION`, which an app doesn't have; a wrapper script that unlocks it works) |
| pass | `pass show ollo/user-key` (gpg asks for its passphrase through pinentry-mac) |
| macOS Keychain, an item of your own | `security find-generic-password -s "Ollo user key" -w` |

On this Mac, before the commands are set, Ollo makes two new keys and shows them once, with a Copy button each and
these examples: save them in your password manager, then set the commands. It uses them until it quits.

Wherever they come from, the page gets the user key in memory, and the server gets both on its stdin when the app
starts it. The sync job gets the sync key on its stdin, or, with commands, the sync key's command
(`OLLO_SYNC_KEY_COMMAND`), which it runs itself only on a run that has something to send. Never a key on a command
line, in an environment or in a file. With a server and commands, a LaunchAgent you set up for the sync job
(`net.traxsharp.ollo.sync`, [docs/server.md](../docs/server.md)) is the job, and the app writes the command into it;
without one, or with any other source, the app runs the job, since only the app holds the key.

Settings from before these three: keys in 1Password became commands (`op read --no-newline "<the item>"`), and
"new keys each time" and "ask each time" became *Nowhere*. That happens once, on the first launch of this version,
with a line in `~/Library/Logs/Ollo/app.log`.

## Shortcuts and links (Raycast, Alfred, Shortcuts)

| Command | Link |
|---|---|
| Show or hide Ollo | `ollo://open` |
| Record, or stop recording | `ollo://record` |
| Note at this moment | `ollo://note` |
| Mute or unmute me | `ollo://mute` |
| Sync notes now | `ollo://sync` |
| Search | `ollo://search` |
| Ask your meetings | `ollo://ask` |
| Show or hide the live panel | `ollo://panel` |

- **Global shortcuts** are set in Settings, and none is set by default, so nothing clashes with Raycast, Alfred or
  macOS. A shortcut another app already holds is reported in Settings rather than taken. They need no Accessibility
  permission.
- **Links** do the same from anything that opens a URL: a Raycast Quicklink (then give it a hotkey in Raycast), a
  Shortcut, or `open ollo://record` in a script. Since any web page or app can open a link, `ollo://record`,
  `ollo://mute` and `ollo://sync` always ask first, whatever app is in front; shortcuts and the menus never ask.
- The menu bar icon turns red while recording, and orange while you're muted, even with the window closed.

## Live panel

During a call the call app is in front and Ollo's window is hidden, so the live help goes in a small panel that
floats above it (`Sources/Ollo/LivePanel.swift`): the server's own page at `/?view=live-panel`, which follows the
live session by itself (`GET /live/current`).

- **When it shows.** By default it opens when a recording starts and closes a minute after it stops (a recording
  started again within that minute keeps it open). Settings → Recording → *Show the live panel while recording*
  turns both off. Any time: the menu bar item's *Live Panel* (ticked while it's up), Window → *Live Panel* (⌥⌘L), a
  global shortcut set in Settings → Shortcuts (none by default), or `ollo://panel`. Its close button hides it until
  the next recording.
- **Where it shows.** Above normal windows, a full-screen call included, on every Space; not in the Dock, ⌘-Tab,
  ⌘` or the Window list. 360×560 points the first time, in the top right corner of the screen with the menu bar;
  resizable from 280×320 to 720×1400, and it comes back where you left it, moved onto a screen if that one is gone.
- **Focus.** Clicking it doesn't make Ollo the active app or take the keyboard from the call (a button works on the
  first click). Only a text field in it, once focused, makes it take the keyboard; clicking the call app takes it back.
- **Signed in as the window is.** It gets the user key in memory with the same script as the window
  (`MainWindow.handOver`), never in its address or a file, and shares the window's website data store. It loads when
  it first shows after the window's page does, and drops its page and key whenever the window shows one of the app's
  status pages (the server stopped). Its page may only be `/?view=live-panel` on the server: elsewhere on the server
  brings up the window instead, other links go through the same allowlist as the window's, and downloads and the
  microphone are refused (the window's page records). It takes the page's messages only from the server's page in its
  main frame, through the same checks (`PageMessage`), and acts on a few: the event happening now, Settings tabs and
  places on the Mac, Reload (its own page, never the window's) and a sync request. Opened during a recording, it is
  sent the calendar event (`window.olloCalendarNow`) as the window is.

## Calendar, sharing, printing and Reminders

All of it stays on this Mac: EventKit and AppKit, no Google or Microsoft sign-in, nothing sent anywhere.

- **Calendar** (Settings → Calendar, off by default). It reads the calendars macOS already has (iCloud, Google,
  Exchange: whatever is in Internet Accounts). macOS asks for access only when you turn it on. When you record, the
  app finds the meeting happening now and hands it to the page: its title, start and end, the people invited (name
  and email), the calendar, the place, and a series id for a repeating event.
  - **Which event:** one happening now, or starting within 5 minutes. All-day events and ones you declined are
    skipped. An event with other people beats one without; then the one whose start is nearest now wins (the one
    just started, or about to).
  - **What the page does with it:** a meeting without a title takes the event's. The meeting's panel suggests the
    event's title if the meeting has another, and the project of earlier meetings of the same series or title, with
    **Use** (then Save). **Name speakers** offers the people's names. The Brief names the event and picks that
    project. The page keeps the event with the meeting, in its own storage on this Mac, for 30 days
    ([docs/data.md](../docs/data.md)); only the title reaches the server.
  - **Calendars that count:** untick the ones to leave out (a birthday or holiday calendar, say).
  - **Remind me to record:** about a minute before an event with other people, a notification says "Design review
    starts at 2:00 PM. Record?". Its **Record** button brings the window up and starts recording, as the Record
    shortcut does: the note about telling people still comes before the first recording. Ollo never records without
    that press. macOS asks once to allow Ollo's notifications when you turn this on. Ollo checks every 15 seconds
    while it runs; nothing is scheduled ahead.
- **Share, Print and Reminders**, for the page's buttons (`web/src/appBridge.ts`):
  - **Share** opens the macOS share menu (Mail, Messages, Notes, AirDrop…) with the text, and a link if there is one.
  - **Print** prints the page with its print stylesheet; the print panel's **PDF** menu saves it as a PDF.
  - **Add to Reminders** adds action items to Apple Reminders, in the list the page names if you have one by that
    name, or else your default list. macOS asks for access to Reminders the first time.
- **Links to task apps** clicked in the page (`things:`, `omnifocus:`, `todoist:`, and `mailto:`) open in their
  apps, as `http` and `https` links open in your browser. No other kind of link opens anything.

The app checks every one of these messages strictly before acting: the right fields, the right types, and limits on
lengths and counts (`PageBridge.swift`). It takes them only from the server's own page, in the window's main frame.

## Settings

Settings (⌘,) has seven tabs:

- **General**: where Ollo runs (this Mac or a server) and its port, opening at login, checking for updates on its
  own, and where the keys are kept (with commands, the two commands and a *Test* for each).
- **Recording**: the microphone and where the other people come from (*Everything this Mac plays*, BlackHole, or
  nobody), with a *Test* showing both levels, and the buttons for the permissions they need. Record uses these every
  time and just starts; its ▾ picks other inputs for one meeting. The page gets them by the inputs' names.
  Before the first recording, Ollo says once that you should tell the people on the call you're recording, that
  recording may need everyone's consent where you or they are, and that *Everything this Mac plays* records all the
  sound the Mac plays, not just the call. It remembers that you've read it.
  *Show the live panel while recording* (on by default) opens the live panel as a recording starts and closes it a
  minute after it stops ([Live panel](#live-panel)).
- **Calendar**: off by default. Turn on *Use the calendars on this Mac* (macOS asks then), untick the calendars that
  shouldn't count, and turn on *Remind me to record*. See [Calendar, sharing, printing and
  Reminders](#calendar-sharing-printing-and-reminders).
- **AI Models**: finds LM Studio or Ollama, lists their models, and says in plain words what's missing, with the button
  that fixes it: *Get LM Studio*, *Start LM Studio's Server*, *Load It Now*, or *Reload With More Room* when a model is
  loaded with too little context for long meetings (it uses LM Studio's `lms`). The server sends the model as much
  transcript at once as the model has room for (`Ollo:SummaryPartChars`). Search by meaning (an embedding model) is
  optional; double-checks (a decision model) need llama-server.
  The model server must be on this Mac or your own network: loopback, 10.x, 172.16–31.x, 192.168.x, IPv6 ULA
  (fc00::/7) and link-local (fe80::/10), Tailscale (100.64.0.0/10, fd7a:115c:a1e0::/48, `*.ts.net`), `.local` names,
  or `host.docker.internal`. Settings refuses any other address, and so does starting the server (for one set with
  `defaults write`); the server checks the same table on every connection.
  - *Cloud model* (off by default): Anthropic (Claude), OpenAI, or another OpenAI-compatible API at an `https://`
    address, for the summaries, their checks, Ask and the live agenda of meetings outside *Keep local* projects.
    Choose the provider; the model fields show the defaults (for Anthropic `claude-opus-5-5`, and
    `claude-haiku-5-5` for the checks and the live agenda, asked every 20 s). The API key is kept where your keys are
    (General): in the Keychain (account *cloud API key*), for this session only, or printed by a command you give
    (`CloudKeyCommand`). *Turn On…* shows what is sent, once, and keeps the day you agree (`CloudConsent`); the server
    then starts again with `--Ollo:Cloud:*` and the key on its stdin (`Cloud=`), never on its command line. *Turn
    Off* forgets the agreement and the key (a key command stays in the settings, unused). With no key at start, the server runs with the local model only, and
    the log says why. The server then also reaches that one host, over HTTPS only ([SECURITY.md](../SECURITY.md#the-opt-in-cloud-model)).
    With *A server*, a note says the server deployment doesn't support it yet.
  - *Speech tools*: whether they're downloaded, and *Download…* (it lists what it fetches first) if they aren't.
  - *Load the model only while summarizing* (LM Studio): the server loads the model with room for 32K tokens when a
    summary (or Ask) needs it, through LM Studio's own API, and unloads it after ten quiet minutes. Only a model
    Ollo loaded is unloaded; one you loaded shows *Let Ollo Manage It*. Ollama does this by itself.
- **Notes & Sync**: the notes folder, its git repo, and syncing.
  - **Connect a Repo…**: paste the repo's address. The app sets the vault's `origin` and checks the server answers.
    The dialog says it plainly: each note contains the meeting's full transcript, anyone with access to the repo can
    read every transcript, and a discarded meeting's note stays in the repo's git history until you rewrite it.
  - An `https://` address (Gitea, GitHub…) takes a user name and an access token. The token is kept in the macOS
    Keychain for that repo only, through git's own helper (the vault's `credential.helper` is just `osxkeychain`, with
    `useHttpPath`), so no SSH key is used.
  - An SSH address (`ssh://[user@]host[:port]/path` or `user@host:path`) uses your SSH setup, including a
    `core.sshCommand` you set for git. A server it reaches for the first time is trusted from then on.
  - *Check*, *Change…* and *Disconnect*; syncing on its own; *Sync Now*; and *Import from Notes…*. The sidebar's sync
    button keeps the live status.
- **Shortcuts**: the global shortcuts, and each command's ollo:// link.
- **Storage**: how much room the speech tools, meetings, notes and logs take; *Re-download* the speech tools,
  *Delete All* meetings, clear the logs (`server.log`, `sync.log` and `app.log`), and **Uninstall Ollo…**, which
  removes the app, its speech tools, logs and settings, the window's stored data and caches (`~/Library/WebKit`,
  `Caches` and `HTTPStorages`, under net.traxsharp.ollo), and the meetings if you tick the box, turns the server's sync job back on if Ollo turned it off, and
  moves the app to the Trash. Ollo's keys in the Keychain go too, and so does the notes repo's access token if
  Ollo saved it (a login you set up yourself stays). What stays: your notes folder and, if you connected a repo,
  its git history (every note the repo ever had); keys kept in your password manager; LM Studio's models and its
  logs (`~/.lmstudio/server-logs`, which can hold what Ollo sent it); and your backups, such as Time Machine.

This window is the only Settings in the app: the page's own Settings view (a browser's) isn't shown, and its Settings
link opens this window. The two things from it that are about meetings rather than settings open in the main window:
*Word Corrections…* and *Show the Setup Checklist* (in General, and in the Help menu).

The page's own buttons (the setup checklist, the summaries banner, Settings) open these tabs, System Settings'
microphone page, Audio MIDI Setup, or the notes folder in Finder or Obsidian: the page can ask the app for those and
nothing else (`PageAction`), besides the calendar event, sharing, printing and Reminders above.

Before the page or the sync job gets a key, after every start and restart, the app checks that the server on its port
is Ollo's own: it sends `POST /identity` a random nonce (never a key), and only a server holding the user key can
answer with its HMAC. Anything else on the port gets nothing, and the window says so. When the server stops, for
any reason, the window shows the app's own status page at once and the sync job waits, so nothing keeps sending a
key to the port while it's down. Before starting the server with a model on this Mac (127.0.0.1, `localhost`), the
app checks that whatever listens on the model's port runs as you (libproc); another user's process there is
refused, since it would get every transcript. Nothing listening yet is fine.

While it starts, the window lists the steps (speech tools, the keys, the AI app, the server) with the one it's on,
and says when a password manager or the Keychain may be waiting for you. A step that takes more than 12 seconds adds *Show the
Log* and *Settings…*.

When something stops Ollo from starting, its window says what, with the button for it: *Try Again*, *Settings…*
(a key command that failed, with the end of its stderr), or *Show the Log*.

The rest is in defaults, and none of it is a secret:

```bash
defaults write net.traxsharp.ollo KeySource command                                # nothing, keychain or command
defaults write net.traxsharp.ollo UserKeyCommand 'pass show ollo/user-key'        # what Settings → General sets
defaults write net.traxsharp.ollo SyncKeyCommand 'pass show ollo/sync-key'
defaults write net.traxsharp.ollo CalendarOn -bool true                            # what Settings → Calendar sets
defaults write net.traxsharp.ollo CalendarRemind -bool true
defaults write net.traxsharp.ollo CalendarsOff -array '<calendar id>'              # calendars that don't count
defaults write net.traxsharp.ollo LivePanelWhileRecording -bool false              # what Settings → Recording sets (on by default)
defaults delete net.traxsharp.ollo LivePanelFrame                                  # "x y width height": forget where the live panel was
```
