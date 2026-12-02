<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset=".github/brand/lockup-on-dark.svg">
    <img src=".github/brand/lockup.svg" width="360" alt="Ollo">
  </picture>
</h1>

<p align="center">
  <b>Private meeting notes. Your calls are transcribed and summarized on machines you own, and go nowhere else unless you send them.</b><br>
  Speaker-labelled transcripts, summaries, decisions and action items in your Obsidian vault.<br>
  No cloud, no account, no telemetry.
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-blue.svg" alt="License: MIT"></a>
</p>

<p align="center">
  <img src="docs/images/timeline.png" width="900" alt="The Ollo page: a week of meetings on a timeline, coloured by project, with one meeting open beside it showing its date, project, notes and summary.">
</p>

Meeting tools usually send your conversations to someone else's servers to be transcribed and summarized. Ollo
doesn't. It records a call, your microphone and the other side kept apart, and shows a live transcript while you
talk, with a live agenda beside it: open questions that resolve themselves, the last meeting's action items ticking
off, what's not discussed yet, earlier decisions brought up. Afterwards it writes a note for each meeting: who said
what, a summary, decisions, action items and tags, each linked to where it was said and checked against the
transcript. It follows up the action items of earlier meetings in the
same project. The notes are plain Markdown in a folder you open in [Obsidian](https://obsidian.md), and what you change
there comes back.

## Private by design

- **Speech is recognized on your machine.** It runs on the CPU with open models: on your Mac, or on your own server.
- **Summaries come from a model server on this Mac or your own network** (your LAN, or Tailscale), such as LM Studio
  or Ollama. Ollo refuses any other address, and checks every connection's address. That server reads whole transcripts
  ([what it sees](docs/data.md#what-the-model-server-sees)), and LM Studio keeps a log of every request in
  `~/.lmstudio/server-logs` until you delete it ([docs/data.md](docs/data.md#the-model-servers-own-logs)).
- **No Ollo service, no account, no telemetry.** Ollo doesn't count, track or report anything about you or your
  meetings.
- **Your calendar stays on your Mac.** The Mac app can read the calendars macOS already has, to name the meeting you
  record and its people, and remind you to record. It's off until you turn it on, and asks macOS first: no Google or
  Microsoft sign-in ([mac/README.md](mac/README.md#calendar-sharing-printing-and-reminders)).
- **Your data is files you own:** a database and Markdown notes on your disk, readable by your user only. Discarding a
  meeting deletes it from Ollo; copies outside Ollo, such as Time Machine backups and a notes repo's history, are
  yours to clear ([docs/data.md](docs/data.md)).
- **Your notes repo, if you connect one, gets everything.** Each note contains the meeting's full transcript, and anyone
  with access to the repo reads every one. Once a repo is connected, auto-sync is on: notes are pushed on their own
  (the switch on the page turns it off). A discarded meeting's note leaves the repo's files, but stays in its git
  history until you purge it by hand ([how](docs/data.md#purging-a-note-from-the-repos-history)).
- **An AI app you connect reads what it fetches, and so does its model.** Ollo can serve your meetings, read-only, to
  Claude Code, Claude Desktop, Cursor and other MCP apps, with your user key. Nothing is connected until you set one
  up. With a cloud model (Claude, ChatGPT…), a meeting the app fetches leaves your machine for that provider, under
  its terms ([docs/using.md](docs/using.md#use-your-meetings-from-claude-and-other-ai-apps)).
- **Recording people is your responsibility.** Tell everyone on the call. Where you or they are, recording may need
  everyone's consent. In the Mac app, *Everything this Mac plays* records all of the Mac's sound, not just the call.
- **What goes over the network, all of it:**
  - **The Mac app, running everything on this Mac:**
    - the speech tools and models, once, only after you say yes: about 600 MB from GitHub (sherpa-onnx's releases)
      and ffmpeg.martin-riedl.de (a third-party build host for ffmpeg), each file checked against a SHA-256 pinned in
      the app;
    - a check for updates, once a day, against this repository's releases on GitHub, with no cookies (Settings →
      General turns it off), and an update's disk image when you agree to install it;
    - your model server, on this Mac or your own network;
    - your notes repo, if you connect one.
  - **The Mac app with a server:** the update check and your notes repo as above, and your server over Tailscale
    (HTTPS). The app checks that the server holds your key before it sends it.
  - **Docker only:** the app reaches nothing but the model server on your Mac. Building the images downloads packages,
    base images and the speech models through an allowlist proxy. The notes repo isn't synced from Docker.
  - **A server:** the app's container reaches only the model server on the server's loopback. The server's Tailscale
    node talks to Tailscale's coordination and relay servers (its log upload is off), its DNS goes to 1.1.1.1 and
    9.9.9.9, and its firewall asks 1.1.1.1 for the router's public address every 5 minutes
    ([docs/server.md](docs/server.md#what-the-server-sends-out)).
- **In Docker it goes further:** the app's container can't reach the internet at all, only your model server.

[SECURITY.md](SECURITY.md) has the details: what's protected, from whom, and how.

**Status:** early (0.x), built by one person. Expect rough edges, and changes between versions (each
[release](https://github.com/TraxSharp/Ollo/releases) says what changed).

## Get the Mac app

For a Mac with Apple silicon and macOS 14 or later (recording the other side of a call without BlackHole needs 14.4).

1. Download `Ollo-<version>.dmg` from the [latest release](https://github.com/TraxSharp/Ollo/releases/latest),
   open it, and drag Ollo to Applications.
2. Open it the first time. The app isn't signed with an Apple Developer ID yet, so macOS stops it once:
   - **macOS 14:** Control-click (or right-click) Ollo in Applications, choose **Open**, then **Open** again.
   - **macOS 15 and later:** open it, close the warning, then go to **System Settings → Privacy & Security**, find
     the line about Ollo near the bottom, and click **Open Anyway**.
3. Choose **This Mac** to run everything here, or **A server** for one you run yourself ([docs/server.md](docs/server.md)).
   To transcribe, Ollo needs about 600 MB of speech tools and models. It asks before downloading them, and checks
   each file against a hash in the app.

Updates come through [Sparkle](https://sparkle-project.org): Ollo checks this repository's releases, asks before
installing, and installs only an update signed with the project's key, from a list of updates signed with it too.
**Ollo → Check for Updates…** checks now, and Settings → General turns the automatic check off. Be clear about who
holds that key: it is a secret of this repository's `release` environment on GitHub, and in the maintainer's own
Keychain. Someone who took over the maintainer's GitHub account could sign an update, so each release needs the
maintainer's approval on GitHub, and you can turn the check off and update by hand. [mac/README.md](mac/README.md) covers the app in detail, and
building it yourself.

## Run it in Docker

For any Mac with [Docker Desktop](https://www.docker.com/products/docker-desktop/) (8 GB of memory for its VM), or
Linux with Docker (Docker Engine 26 or later, or 25.0.4 or later in 25.x: [docs/install.md](docs/install.md)). This is also how you develop Ollo:

```bash
git clone https://github.com/TraxSharp/Ollo.git && cd Ollo
bash ops/docker/local.sh
```

The first run builds everything from source, which takes 10 to 15 minutes, then prints a key. Open
**http://127.0.0.1:5400/**, paste the key, and press **Record**.

For summaries, start [LM Studio](https://lmstudio.ai) or [Ollama](https://ollama.com) with a model before running
the script; it finds them on their usual ports. To record the other side of a call, install BlackHole: the script
checks for it at the end and prints the commands to run, and [docs/recording-calls.md](docs/recording-calls.md) has
the few minutes of setup.

## Docs

| | |
|---|---|
| [The Mac app](mac/README.md) | This Mac or a server, Settings, the keys, building it |
| [Installing with Docker](docs/install.md) | Requirements, model servers, settings, updating, troubleshooting |
| [Recording calls](docs/recording-calls.md) | Telling people, BlackHole and your call app |
| [Using Ollo](docs/using.md) | Recording, the checked notes, follow-ups, corrections, Ask, sharing a meeting, shortcuts, AI apps (MCP) |
| [Your data](docs/data.md) | What is kept where, for how long, and how to delete it |
| [Running it on a server](docs/server.md) | The app on a Linux machine over Tailscale; your Mac keeps the page |
| [How it works](docs/design.md) | The state machines, speech, summaries and the decision model |
| [Development](docs/development.md) | The repository, and running the tests (in a container) |
| [Security](SECURITY.md) | What runs where, what can reach what, and reporting a problem |
| [Contributing](CONTRIBUTING.md) | Issues, pull requests, and how changes are made |
| [Releasing](docs/releasing.md) | How a release is built and signed, and the repository's settings |

## Models and credits

Ollo stands on these models, downloaded from [sherpa-onnx's releases](https://github.com/k2-fsa/sherpa-onnx/releases)
at first start (the Mac app) or while the image is built (Docker), never bundled:

| Model | Does | By | License |
|---|---|---|---|
| [Parakeet TDT 0.6B v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) | the words, in 25 European languages | NVIDIA; converted to int8 ONNX by the sherpa-onnx project | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) |
| [pyannote segmentation 3.0](https://huggingface.co/pyannote/segmentation-3.0) | who speaks when | pyannote | MIT |
| [3D-Speaker CAM++](https://github.com/modelscope/3D-Speaker) (VoxCeleb) | telling voices apart | Alibaba's 3D-Speaker project | Apache 2.0 |
| [Silero VAD](https://github.com/snakers4/silero-vad) | finding speech, for live text | Silero | MIT |

Speech runs on [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache 2.0) and
[onnxruntime](https://onnxruntime.ai) (MIT). The app is built on [Trax](https://github.com/TraxSharp/Trax),
[HotChocolate](https://chillicream.com) and ASP.NET Core; the page on React. Audio is converted with
[ffmpeg](https://ffmpeg.org), which the Mac app downloads separately, from ffmpeg.martin-riedl.de, a third-party
build host (see below).

## License

Ollo's own code is MIT: see [LICENSE](LICENSE). The Mac app, the server image and the page also contain
third-party components under their own licenses, listed with their full texts in
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). One of them isn't open source: the GraphQL console that comes with
HotChocolate (ChilliCream.Nitro.App) is under the ChilliCream License 1.0, which Ollo's MIT License doesn't cover.

ffmpeg is not part of Ollo. The Mac app downloads a GPL build of ffmpeg and ffprobe at first start and runs them as
separate programs; the server image installs Ubuntu's. BlackHole (GPL-3.0) is something you install yourself.
