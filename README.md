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
  <a href="#quick-start">Quick start</a> ·
  <a href="#where-your-data-lives">Privacy</a> ·
  <a href="docs/server.md">Run it on a server</a> ·
  <a href="docs/design.md">How it works</a> ·
  <a href="SECURITY.md">Security</a>
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-blue.svg" alt="License: MIT"></a>
</p>

<p align="center">
  <img src="docs/images/timeline.png" width="900" alt="The Ollo page: a week of meetings on a timeline, coloured by project, with one meeting open beside it showing its date, project, notes and summary.">
</p>

Ollo records a call from your browser (your microphone and the other side of the call, kept apart), shows a live
transcript while you talk, and afterwards writes a note for each meeting: who said what, a summary, the decisions,
the action items and topic tags. The notes land in a folder you can open as an [Obsidian](https://obsidian.md) vault,
and anything you change there comes back to the app.

Everything runs on your machine, in Docker. Speech recognition runs on the CPU with open models, and summaries come
from a model server you run yourself, such as LM Studio or Ollama. No account, no cloud, no analytics.

## Quick start

On a Mac with [Docker Desktop](https://www.docker.com/products/docker-desktop/) running:

```bash
git clone https://github.com/TraxSharp/Ollo.git && cd Ollo
bash ops/docker/local.sh
```

The first run builds the images, which takes 10 to 15 minutes. It then starts the app and prints its address and a
key. Open **http://127.0.0.1:5400/**, paste the key, and press **Record**. The key is shown only this once; to see it
again, run `bash ops/docker/local.sh --user-key`.

You need nothing else installed, unless you want summaries and to record the other side of a call:

- **Summaries** need a model server on your Mac ([below](#summaries-a-local-model)). Without one, meetings are still
  transcribed and wait for their summary.
- **The other side of the call** needs BlackHole, a free virtual audio device ([below](#recording-the-call)).
  Without it, only your microphone is recorded.

The script ends by checking for BlackHole, and offers to install it if you have Homebrew.

### Requirements

| | |
|---|---|
| Machine | A Mac with Apple Silicon or Intel. Linux works too (the same Docker setup), though recording the call there needs your own loopback device. |
| Docker | Docker Desktop with at least **8 GB of memory** for its VM (Settings → Resources). |
| Disk | About **10 GB** free for the first build; about 3 GB once it's done. |
| Speed | About 7 minutes of transcription per hour of audio on an Apple Silicon Mac. |
| Languages | 25 European languages, including English, Spanish, French and German (the speech model is [Parakeet TDT 0.6B v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3)). |
| Browser | Firefox or Chrome. |

## Summaries: a local model

Summaries, decisions, action items and tags come from a model running on your own Mac. Any OpenAI-compatible server
works. Two easy ones:

**LM Studio** (the default):
1. Install [LM Studio](https://lmstudio.ai) and download a model. The default is `qwen3.6-35b-a3b`, which needs about
   24 GB of memory. On a 16 GB Mac, use a smaller model such as `qwen3-8b`.
2. In LM Studio's Developer tab, load the model and start the server, on port 1234.

**Ollama**:
1. Install [Ollama](https://ollama.com) and run `ollama pull qwen3:8b`.
2. Put these lines in `.env` in the repository's folder, then run `bash ops/docker/local.sh` again:
   ```
   OLLO_MODEL_URL=http://host.docker.internal:11434/v1
   OLLO_MODEL=qwen3:8b
   ```

The page shows whether it can reach the model. A meeting recorded while the model is off is summarized once the
model is back.

## Recording the call

The page records two inputs at once: your microphone, and what your call app plays. macOS has no built-in way to
capture another app's sound, so you install **BlackHole 2ch**, a free, open-source virtual audio device, and send the
call's sound to your speakers and to BlackHole at the same time. It is a macOS audio driver, so it runs on your Mac,
not in Docker.

1. **Install it.** Run `brew install blackhole-2ch`, or use the installer from
   [existential.audio](https://existential.audio/blackhole/). If it doesn't show up afterwards, run
   `sudo killall coreaudiod` or restart the Mac.
2. **Make a Multi-Output Device.**
   - Open **Audio MIDI Setup** (in Applications → Utilities).
   - Click **+**, choose **Create Multi-Output Device**, and tick your headphones or speakers and **BlackHole 2ch**.
   - Put your headphones or speakers first, and tick **Drift Correction** on BlackHole.
3. **In your call app** (Zoom, Teams, Meet, Discord…), set the **output** to that Multi-Output Device. Your
   microphone stays the input.
4. **On the Ollo page, under Record:**
   - **Your mic** is your microphone. It's recorded on the left channel and labelled "You".
   - **The call** is **BlackHole 2ch**, not the Multi-Output Device. Choosing the Multi-Output Device records
     silence, and the page warns you if you choose it.

The volume keys don't control a Multi-Output Device, so set the volume in the call app.

## Your first meeting

1. On the page, press **Record**, say a few sentences, and watch the live transcript appear.
2. Press **Stop**. The recording uploads, is transcribed within a minute or two, and is summarized once your model
   answers.
3. Open the folder `~/Ollo/notes` in Obsidian. Each meeting is a note: front matter for Obsidian's Bases, the
   summary, decisions, action items as checkboxes, your own notes, and the transcript.

You can also drop audio or video files into `~/Ollo/inbox`: anything ffmpeg reads, such as `.m4a`, `.mp3`,
`.wav`, `.mp4` or `.mov`. They're picked up within a minute. On the page, **Import a file** (or dropping a file
anywhere on it) does the same.

### On the page

- **Name the speakers:** in a meeting's transcript, **Name speakers** turns "Speaker 1" into a name everywhere: the
  transcript, the action items, the Obsidian note, and the next summary.
- **Notes at a moment:** while recording, **Note** (or `n`) writes a note at that second, such as a link to the PR
  someone says they're working on. Afterwards, **+ note** beside any paragraph does the same. Notes show in the
  transcript with their links clickable (GitHub links shortened to `owner/repo#12`), sit in the Obsidian note as
  callouts, and are searched, asked about, and given to the summary.
- **Mute yourself:** while recording, **Mute me** (or `m`) leaves your voice out; the call is still recorded. Your call
  app's own mute (Discord, Zoom…) can't be seen from the browser, so mute here too.
- **Fix words:** select wrong words in a transcript and **Fix a word**, or add rules in **Settings → Corrections**
  ("K 8 S" → "Kubernetes"). They're fixed everywhere you read them, past meetings included, and summaries are told the
  right spelling. The original transcript is kept, so removing a rule undoes it.
- **Copy:** **Copy summary** and **Copy action items** put Markdown on the clipboard, ready for chat or email.
- **Jump to a moment:** click a time in the transcript, or in a search result, to go straight there. With
  `OLLO_KEEP_AUDIO=true`, **Load the recording** lets you hear it from that point.
- **Ask:** the Ask tab answers questions across your meetings ("What did we decide about pricing?") with your own
  model, and links the meetings it used.
- **Action items:** **Only mine** shows just yours; done items are hidden until you ask for them.
- **Notifications:** in **Settings**, turn on a browser notification for when a transcript or summary is ready.
- **Settings** also lists every setting the app is running with, and shows the setup checklist again.
- **Keyboard:** press `?` (or **Shortcuts** beside the search box) for the cheatsheet: `/` search, `a` ask, `r`
  record or stop, `m` mute, `n` note, `j`/`k` next and previous meeting, `1`–`5` the views, `Esc` close. Every
  shortcut also has a button, and hovering a button shows its key.

<table>
  <tr>
    <td width="50%"><img src="docs/images/notes.png" alt="The Notes view: a card per meeting with its project, summary, decisions and action items, each item labelled with who owns it."></td>
    <td width="50%"><img src="docs/images/actions.png" alt="The Action items view: every open item across meetings, grouped by who owns it, each linking back to its meeting."></td>
  </tr>
  <tr>
    <td><b>Notes</b>: every meeting's summary, decisions and action items at a glance.</td>
    <td><b>Action items</b>: everything still open, across meetings, grouped by owner.</td>
  </tr>
</table>

The screenshots show made-up meetings: the voices are macOS's text-to-speech, and the summaries come from a local model.

## Where your data lives

| What | Where | For how long |
|---|---|---|
| A recording in progress | Your browser's storage (IndexedDB), in pieces | Until it's uploaded, then deleted |
| A file you dropped in `~/Ollo/inbox` | That folder | Until the app has it, then deleted (`OLLO_KEEP_RECORDINGS=1` keeps it in `~/Ollo/sent`) |
| The recording in the app | The `ollo_data` Docker volume | Until its transcript is written, then deleted (`OLLO_KEEP_AUDIO=true` in `.env` keeps it, so the page can play it back) |
| Transcripts, summaries, the database | `ollo_data` | Until you delete them |
| Notes | `~/Ollo/notes`, and `ollo_data` | Yours |
| The two keys | The `ollo_keys` and `ollo_synckey` volumes; the user key also in your browser | Until you rotate them |

Nothing leaves your machine. The app's only network route is to the model server on your Mac. The one exception is
one you set up yourself: if you make `~/Ollo/notes` a git repository with a remote, it's pushed there.
[SECURITY.md](SECURITY.md) has the full picture.

**To delete everything:**
```bash
docker compose --profile local down
docker volume rm ollo_data ollo_keys ollo_synckey
rm -rf ~/Ollo
```
Then clear the site's data for 127.0.0.1:5400 in your browser. **To rotate the keys,** run
`bash ops/docker/local.sh --rotate-keys`.

## Day to day

| | |
|---|---|
| Stop it | `bash ops/docker/local.sh --stop` |
| Start it again | `bash ops/docker/local.sh --no-build` (Docker Desktop also restarts it when it starts) |
| Update | `git pull && bash ops/docker/local.sh` |
| Logs | Docker Desktop, or `docker logs ollo-app` and `docker logs ollo-sync` |
| Settings | `.env` in the repository's folder: `OLLO_TIMEZONE`, `OLLO_MODEL_URL`, `OLLO_MODEL`, `OLLO_HOME` (default `~/Ollo`), `OLLO_KEEP_AUDIO` (default `false`). The page's **Settings** shows what the app is running with. |

## Troubleshooting

- **No summary appears.** The page's model indicator says why. Check that the model server is running, that its port
  matches `OLLO_MODEL_URL`, and that `OLLO_MODEL` is the name it lists.
- **The call side is silent.** "The call" must be **BlackHole 2ch**, and your call app's output must be the
  Multi-Output Device.
- **Port 5400 is in use.** Something else is listening there. Stop it, or change the port in `compose.yaml`
  (`127.0.0.1:5400:5400`).
- **The build fails on a download.** Every build download goes through an allowlist proxy. Run
  `docker logs ollo-egress | grep DENIED` to see what was refused.
- **Transcription is killed partway.** Give Docker Desktop more memory (Settings → Resources).

## Run it on a server instead

Transcription is CPU-heavy, and a good model needs memory. If you have a Linux machine on a
[Tailscale](https://tailscale.com) network, the app can run there in rootless Podman. Your Mac then keeps only the
browser page and a small sync job for the inbox and notes. [docs/server.md](docs/server.md) walks through it.

## How it's built

The app is ASP.NET Core on [Trax](https://github.com/TraxSharp/Trax). Every step is a move on a state machine the
server checks: a recording announced, arrived, transcribing, summarized, a note offered and delivered. A client can
only ask for a move, never write a result. Speech runs through [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)
with Parakeet (words), pyannote with CAM++ (who spoke) and Silero (voice activity). The page is React with a
generated, typed GraphQL client.

[docs/design.md](docs/design.md) covers the architecture, the machines, and the decisions behind them.
[docs/development.md](docs/development.md) covers the repository's layout and how to run the tests. They run in a
container, like everything else.

## License

MIT. See [LICENSE](LICENSE).
