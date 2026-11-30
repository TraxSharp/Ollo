<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset=".github/brand/lockup-on-dark.svg">
    <img src=".github/brand/lockup.svg" width="360" alt="Ollo">
  </picture>
</h1>

<p align="center">
  <b>Record your calls, get transcripts and notes, and keep all of it on your own machine.</b><br>
  Speaker-labelled transcripts, summaries, decisions and action items, written into an Obsidian vault.
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-blue.svg" alt="License: MIT"></a>
</p>

<p align="center">
  <img src="docs/images/timeline.png" width="900" alt="The Ollo page: a week of meetings on a timeline, coloured by project, with one meeting open beside it showing its date, project, notes and summary.">
</p>

Ollo records a call from your browser, your microphone and the other side kept apart, and shows a live transcript
while you talk. Afterwards it writes a note for each meeting: who said what, a summary, decisions, action items and
tags, each linked to where it was said and checked against the transcript. It follows up the action items of earlier
meetings in the same project. The notes land in a folder you can open in [Obsidian](https://obsidian.md), and what you
change there comes back.

Everything runs on your machine, in Docker. Speech recognition runs on the CPU with open models, and the summaries
come from a model server you run yourself, such as LM Studio or Ollama. No account, no cloud, no analytics.

## Quick start

On a Mac with [Docker Desktop](https://www.docker.com/products/docker-desktop/) (8 GB of memory for its VM):

```bash
git clone https://github.com/TraxSharp/Ollo.git && cd Ollo
bash ops/docker/local.sh
```

The first run builds everything from source, which takes 10 to 15 minutes, then prints a key. Open
**http://127.0.0.1:5400/**, paste the key, and press **Record**.

For summaries, start [LM Studio](https://lmstudio.ai) or [Ollama](https://ollama.com) with a model before running
the script; it finds them on their usual ports. To record the other side of a call, install BlackHole: the script
offers to at the end, and [docs/recording-calls.md](docs/recording-calls.md) has the few minutes of setup.

## Docs

| | |
|---|---|
| [Installing](docs/install.md) | Requirements, model servers, settings, updating, troubleshooting |
| [Recording calls](docs/recording-calls.md) | BlackHole and your call app |
| [Using Ollo](docs/using.md) | Recording, the checked notes, follow-ups, corrections, Ask, shortcuts |
| [Your data](docs/data.md) | What is kept where, for how long, and how to delete it |
| [Running it on a server](docs/server.md) | The app on a Linux machine over Tailscale; your Mac keeps the page |
| [How it works](docs/design.md) | The state machines, speech, summaries and the decision model |
| [Development](docs/development.md) | The repository, and running the tests (in a container) |
| [Security](SECURITY.md) | What runs where, what can reach what, and reporting a problem |

## License

MIT. See [LICENSE](LICENSE).
