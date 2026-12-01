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
```

The server is built in Docker through the egress proxy, like everything else here; only the Swift app is compiled on
the Mac (Xcode command line tools). Without mac/build/server, the app can only connect to a server. Signed ad hoc,
which is enough on your own Mac.

## What "This Mac" needs, and where it goes

The app is about 190 MB (the server, self-contained). The speech tools and models are not inside it: the first start
downloads them, about 700 MB, into `~/Library/Application Support/Ollo/stt`, from the same places the server image
gets them (sherpa-onnx's GitHub releases; ffmpeg 9.1 from ffmpeg.martin-riedl.de). Every file is checked against a hash
that ships with the app (`ops/docker/models.sha256`, `mac/Resources/stt-macos.sha256`); the folder is put in place only
once all of them match, and anything that doesn't is thrown away, never run.

| What | Where |
|---|---|
| Meetings (`meetings.db`, transcripts) | `~/Library/Application Support/Ollo/data` |
| Speech tools and models | `~/Library/Application Support/Ollo/stt` |
| Logs | `~/Library/Logs/Ollo/server.log`, `sync.log` |
| Inbox and Obsidian notes | `~/Ollo`, as before |

The notes and inbox sync is the same script as the sync job's (`ops/mac/ollo-sync.sh`), run by the app every 30
seconds against 127.0.0.1. If the sync job for a server (`net.ollo.sync`) is on, the app offers to turn it off, so
recordings and notes don't go to both; switching back to a server turns it on again.

## Keys: 1Password only

The app reads "Ollo user key" and "Ollo sync key" with `op read`, and nothing else: no Keychain, no file, no
cache. The page gets the user key in memory. The server gets both on its stdin when the app starts it, never on its
command line or in its environment, where another process could read them. View → Reload (⌘R) reads them again.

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

- **Global shortcuts** are set in Settings, and none is set by default, so nothing clashes with Raycast, Alfred or
  macOS. A shortcut another app already holds is reported in Settings rather than taken. They need no Accessibility
  permission.
- **Links** do the same from anything that opens a URL: a Raycast Quicklink (then give it a hotkey in Raycast), a
  Shortcut, or `open ollo://record` in a script.
- The menu bar icon turns red while recording, and orange while you're muted, even with the window closed.

## Settings

Settings (⌘,) has six tabs:

- **General**: where Ollo runs (this Mac or a server), its port, opening at login, and which 1Password items hold
  its keys.
- **Recording**: the microphone and where the other people come from (*Everything this Mac plays*, BlackHole, or
  nobody), with a *Test* showing both levels, and the buttons for the permissions they need. Record uses these every
  time and just starts; its ▾ picks other inputs for one meeting. The page gets them by the inputs' names.
- **AI Models**: finds LM Studio or Ollama, lists their models, and says in plain words what's missing, with the button
  that fixes it: *Get LM Studio*, *Start LM Studio's Server*, *Load It Now*, or *Reload With More Room* when a model is
  loaded with too little context for long meetings (it uses LM Studio's `lms`). The server sends the model as much
  transcript at once as the model has room for (`Ollo:SummaryPartChars`). Search by meaning (an embedding model) is
  optional; double-checks (a decision model) need llama-server.
- **Notes & Sync**: the notes folder; **Connect to GitHub…** (paste the repo's address: the app sets the vault's
  `origin` and checks GitHub answers, with your SSH key), *Check*, *Change…* and *Disconnect*; syncing on its own; *Sync
  Now*; and *Import from Notes…*. The sidebar's sync button keeps the live status.
- **Shortcuts**: the global shortcuts, and each command's ollo:// link.
- **Storage**: how much room the speech tools, meetings, notes and logs take; *Re-download* the speech tools,
  *Delete All* meetings, clear the logs, and **Uninstall Ollo…**, which removes the app, its speech tools, logs and
  settings (and the meetings, if you tick the box), turns the server's sync job back on if Ollo turned it off, and
  moves the app to the Trash. Your notes folder, your 1Password keys and LM Studio's models stay.

This window is the only Settings in the app: the page's own Settings view (a browser's) isn't shown, and its Settings
link opens this window. The two things from it that are about meetings rather than settings open in the main window:
*Word Corrections…* and *Show the Setup Checklist* (in General, and in the Help menu).

The page's own buttons (the setup checklist, the summaries banner, Settings) open these tabs, System Settings'
microphone page, Audio MIDI Setup, or the notes folder in Finder or Obsidian: the page can ask the app for those and
nothing else (`PageAction`).

While it starts, the window lists the steps (speech tools, the keys from 1Password, the AI app, the server) with
the one it's on, and says when 1Password is waiting for approval. A step that takes more than 12 seconds adds *Show
the Log* and *Settings…*.

When something stops Ollo from starting, its window says what, with the button for it: *Try Again*, *Create the
Keys in 1Password* (on this Mac, where any random keys do: `op item create` makes them, and the app reads them with
`op read` like always), *How to Install It* for the 1Password CLI, or *Show the Log*.

The rest is in defaults, and none of it is a secret:

```bash
defaults write net.ollo.app UserKeyRef "op://Private/Ollo user key/password"    # default: the sync job's vault
defaults write net.ollo.app SyncKeyRef "op://Private/Ollo sync key/password"
defaults write net.ollo.app OpPath /opt/homebrew/bin/op                            # if op is somewhere else
```
