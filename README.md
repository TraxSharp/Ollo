<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset=".github/brand/lockup-on-dark.svg">
    <img src=".github/brand/lockup.svg" width="360" alt="Ollo">
  </picture>
</h1>

<p align="center">
  <b>Meeting notes that stay on your computer.</b><br>
  Ollo records your calls and writes up what was said, decided and promised, on your own machine.
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-blue.svg" alt="License: MIT"></a>
</p>

<p align="center">
  <img src="docs/images/timeline.png" width="900" alt="Ollo's Home: the sidebar with Record, the views and projects; the next meeting on the calendar with a Record button, what needs you (a summary to review), recent meetings with their gists, and your open action items on the right.">
</p>

## What it does

- **Records a call**, your microphone and the other side kept apart, with a live transcript while you talk.
- **A live agenda first while you record:** open questions that settle themselves, last meeting's action items
  ticking off, what's not discussed yet, earlier decisions brought back, with the transcript beside it.
- **Home shows what needs you:** the next meeting on your calendar, summaries to review, meetings to file, decisions
  that changed, and your open action items.
- **A note for every meeting:** who said what, a summary, decisions and action items, each linked to where it was said
  and checked against the transcript.
- **Follows up across meetings** in a project: what got done, what changed, what's still open, with every action
  item and every decision in one list each.
- **Plain Markdown in your [Obsidian](https://obsidian.md) vault**, and what you change there comes back.
- **Ask your meetings**, from the page or from Claude and other AI apps (MCP).

## Private by design

- **Speech is recognized on your machine**, with open models.
- **Summaries come from a model server you run**, such as LM Studio or Ollama, on this Mac or your own network. That
  server reads whole transcripts ([what it sees](docs/data.md#what-the-model-server-sees)).
- **A cloud model is your choice, never the default.** You can turn on Anthropic, OpenAI or another provider instead;
  transcripts then go to it, the sidebar says so while it's on, and a project set to *Keep local* never leaves your
  machines ([the cloud model](SECURITY.md#the-opt-in-cloud-model)).
- **No Ollo service, no account, no telemetry.** Your data is a database and Markdown files on your disk.
- **What you connect gets what you send it:** a notes repo gets every transcript, and an AI app with a cloud model
  sends what it fetches to that provider.
- **Recording people is your responsibility.** Tell everyone on the call; some places need everyone's consent.

[SECURITY.md](SECURITY.md) lists everything that goes over the network, and [docs/data.md](docs/data.md) what is
kept where and how to delete it.

**Status:** early (0.x), built by one person. Expect rough edges; each
[release](https://github.com/TraxSharp/Ollo/releases) says what changed.

## Get the Mac app

For Apple silicon and macOS 14 or later.

1. Download `Ollo-<version>.dmg` from the [latest release](https://github.com/TraxSharp/Ollo/releases/latest) and drag
   Ollo to Applications.
2. The app isn't signed with an Apple Developer ID yet, so macOS stops it the first time:
   - **macOS 14:** Control-click Ollo in Applications, choose **Open**, then **Open** again.
   - **macOS 15 and later:** open it, close the warning, then click **Open Anyway** in
     **System Settings → Privacy & Security**.
3. Choose **This Mac**, or **A server** you run yourself ([docs/server.md](docs/server.md)). Ollo asks before
   downloading its speech tools (about 600 MB).

It updates itself, asking first ([mac/README.md](mac/README.md)).

## Or run it in Docker

On a Mac with Docker Desktop, or Linux ([requirements](docs/install.md)):

```bash
git clone https://github.com/TraxSharp/Ollo.git && cd Ollo
bash ops/docker/local.sh
```

The first build takes 10 to 15 minutes, then prints a key. Open **http://127.0.0.1:5400/**, paste it, and press
**Record**. Start LM Studio or Ollama with a model first for summaries; [recording calls](docs/recording-calls.md)
covers the other side of a call.

## Docs

| | |
|---|---|
| [Using Ollo](docs/using.md) | Recording, the live agenda, notes, follow-ups, Ask, sharing, shortcuts, AI apps |
| [The Mac app](mac/README.md) | This Mac or a server, Settings, the keys, building it |
| [Installing with Docker](docs/install.md) | Requirements, model servers, settings, updating |
| [Recording calls](docs/recording-calls.md) | Telling people, BlackHole and your call app |
| [Running it on a server](docs/server.md) | The app on a Linux machine over Tailscale |
| [Your data](docs/data.md) | What is kept where, for how long, and how to delete it |
| [Security](SECURITY.md) | What runs where, what can reach what, and reporting a problem |
| [How it works](docs/design.md) | The state machines, speech, summaries and the decision model |
| [Development](docs/development.md) · [Contributing](CONTRIBUTING.md) · [Releasing](docs/releasing.md) | |

## Credits and license

Speech runs on [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) with NVIDIA's
[Parakeet](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3), pyannote, 3D-Speaker and Silero models; the app is
built on [Trax](https://github.com/TraxSharp/Trax). Ollo's own code is [MIT](LICENSE). Third-party components, the
models and their licenses (one, HotChocolate's GraphQL console, isn't open source) are in
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
