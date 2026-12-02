# Installing Ollo

This is the Docker-only setup, where everything runs on one Mac. To run the app on a Linux server and keep only the
page on your Mac, see [server.md](server.md).

## Requirements

| | |
|---|---|
| Machine | A Mac with Apple Silicon or Intel. Linux works too (the same Docker setup, with Docker Engine or Docker Desktop), though recording the call there needs your own loopback device. |
| Docker | Docker Desktop 4.29 or later with at least **8 GB of memory** for its VM (Settings → Resources); on Linux, Docker Engine 26 or later, or 25.0.4 or later in 25.x. Older versions let a container on an internal network send DNS queries out (CVE-2024-29018), and the app's network is meant to have no way out but the proxy. `docker version` shows the Engine's. |
| Disk | About **10 GB** free for the first build; about 3 GB once it's done. |
| Speed | About 7 minutes of transcription per hour of audio on an Apple Silicon Mac. |
| Languages | 25 European languages, including English, Spanish, French and German ([Parakeet TDT 0.6B v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3)). |
| Browser | Firefox or Chrome. |

## 1. Start the app

```bash
git clone https://github.com/TraxSharp/Ollo.git && cd Ollo
bash ops/docker/local.sh
```

The first run builds the images from source, which takes 10 to 15 minutes. Every download goes through an allowlist
proxy, and every speech model is checked against a pinned checksum. Then it starts the app and prints a key. Open
**http://127.0.0.1:5400/** and paste the key. It is shown once; `bash ops/docker/local.sh --user-key` prints it again.

## 2. A model server, for summaries

Summaries, decisions, action items and tags come from a model running on your Mac. Without one, meetings are still
transcribed and wait for their summary. Start either of these, then run `bash ops/docker/local.sh` (again):

- **[LM Studio](https://lmstudio.ai):** download a model, load it in the Developer tab and start the server on port
  1234. `qwen3.6-35b-a3b` needs about 24 GB of memory; on a 16 GB Mac use a smaller one such as `qwen3-8b`.
- **[Ollama](https://ollama.com):** `ollama pull qwen3:8b`.

The script looks for a server on port 1234, then 11434, picks a chat model it lists, and writes the choice to `.env`.
To use another model or server, edit `OLLO_MODEL_URL` and `OLLO_MODEL` there and run the script again. Any
OpenAI-compatible server works. The sidebar shows whether each model is connected.

On Linux with Docker Engine, `host.docker.internal` is the Docker bridge's address on your machine (`docker0`, usually
172.17.0.1), not its loopback, so the model server must listen there too: for Ollama, set `OLLAMA_HOST=0.0.0.0:11434`
in its service; for LM Studio, turn on *Serve on Local Network*. That also opens it to your network, so keep a
firewall in front of the port that lets only the Docker bridge in.

### Optional: a decision model and an embedding model

Ollo checks its notes against the transcript, follows up earlier action items and flags moments live by asking
typed questions ([Decisions](design.md#decisions)). The chat model answers them by default. A decision model answers
them faster and with calibrated probabilities, and an embedding model lets search and follow-ups go by meaning instead
of by words:

```
OLLO_DECISION_MODEL=nimble-9b-v3          # answers POST /v1/systemone, e.g. Nimble in llama-server 1.0+
OLLO_EMBEDDING_MODEL=qwen3-embedding-0.6b # answers POST /v1/embeddings
```

Both go to the same model server as the chat model. llama-server can serve all three from one process in router mode;
[server.md](server.md#3-fill-in-serverenv) shows how. A decision model is only reached over HTTPS or loopback, which
the server setup provides. Check the license of the model you pick: Bespoke-Nimble-9B-v3 is CC BY-NC 4.0
(non-commercial), while Bespoke-Nimble-9B and -v2 are Apache 2.0.

## 3. BlackHole, to record the other side of the call

Without it only your microphone is recorded. `local.sh` checks for it at the end, and when it's missing prints the
commands to install it yourself; it never installs anything. Setting it up takes a few minutes:
[recording-calls.md](recording-calls.md).

## Settings

In `.env` in the repository's folder, then run `bash ops/docker/local.sh` again. The page's **Settings** lists what
the app is running with.

| Setting | Default | |
|---|---|---|
| `OLLO_MODEL_URL` | found, else `http://host.docker.internal:1234/v1` | The model server. |
| `OLLO_MODEL` | found, else `qwen3.6-35b-a3b` | The chat model, as the server lists it. |
| `OLLO_DECISION_MODEL` | none | See above. |
| `OLLO_EMBEDDING_MODEL` | none | See above. |
| `OLLO_TIMEZONE` | `UTC` | Your time zone, for the notes' dates and file names. |
| `OLLO_HOME` | `~/Ollo` | The inbox and the notes folder. |
| `OLLO_KEEP_AUDIO` | `false` | Keep recordings after transcription, so the page can play them. |

## Day to day

| | |
|---|---|
| Stop | `bash ops/docker/local.sh --stop` |
| Start again | `bash ops/docker/local.sh --no-build` (Docker Desktop also restarts it when it starts) |
| Update | `git pull && bash ops/docker/local.sh` |
| Logs | Docker Desktop, or `docker logs ollo-app` and `docker logs ollo-sync` |
| New keys | `bash ops/docker/local.sh --rotate-keys` |

## Troubleshooting

- **No summary appears.** The sidebar says which model isn't connected. Check that the model server is running, that
  its port matches `OLLO_MODEL_URL`, and that `OLLO_MODEL` is the name it lists.
- **The call side is silent.** See [recording-calls.md](recording-calls.md#if-the-call-is-silent).
- **The page says "Invalid Hostname".** The app answers only to `127.0.0.1` and `localhost`. To reach it by another
  name, add that name to `Ollo__AllowedHosts` in `compose.yaml`, separated by `;`.
- **Port 5400 is in use.** Stop whatever listens there, or change the port in `compose.yaml` (`127.0.0.1:5400:5400`).
- **"Pool overlaps with other one on this address space".** Another Docker network or a VPN already uses
  172.30.10.0/24 or 172.30.11.0/24. Pick a free range, put it in `.env` as, say, `OLLO_SUBNET=172.29` (the first
  two numbers; the setup uses `.10.0/24` and `.11.0/24` under it), then run `docker compose --profile local down` and
  `bash ops/docker/local.sh` again.
- **The build fails on a download.** `docker logs ollo-egress | grep DENIED` shows what the proxy refused.
- **Transcription is killed partway.** Give Docker Desktop more memory (Settings → Resources).
