# How Ollo works

## Why build it

Local notetakers exist, but the ones looked at were unsandboxed, replaced their own code with whatever one
maintainer's GitHub served, and had product analytics turned on by default. Recording and summarizing a conversation
needs none of that. Ollo is built so that every component can be read, and so that nothing it runs can reach
anything it doesn't need.

The Mac app does update itself from this repository's releases. It asks first (and the automatic check can be turned
off), and installs only an update signed with the project's EdDSA key, listed in an appcast signed with it too. That
doesn't make the updates independent of one person's GitHub account: the private key is a secret of the repository's
`release` environment on GitHub, and is also in the maintainer's own Keychain. Someone who took over the maintainer's
GitHub account could run a release and sign an update. What stands in the way is that each release waits for the
maintainer's approval in that environment, and the account's own protection; if that isn't enough for you, turn the
check off and update by hand. The update check is one of the app's few calls out, with the first start's downloads,
your model server (on this Mac or your own network: Ollo refuses any other address, apart from a cloud model you
opt into, [below](#a-cloud-model-opt-in)), and your notes repo if you
connect one.

In the two setups below, no project code runs on your Mac itself; it all runs in containers. The Mac app's "This Mac"
mode is the exception: it runs the same server on your Mac, without a container
([SECURITY.md](../SECURITY.md#this-mac-the-mac-app)).

## The two setups

**Docker only** (`ops/docker/local.sh`, compose profile `local`):

```
 Your Mac                                   Docker Desktop's VM
 ──────────────────────                     ──────────────────────────────────────────────────────
 Browser: the page ──▶ 127.0.0.1:5400 ──▶   ingress (socat) ──▶ app            ◀── ollo_data
                                            sync container  ──▶ app            ◀── ollo_keys (read-only)
 ~/Ollo (inbox, notes) ◀── mounted ──── sync container      │
 LM Studio / Ollama ◀──────────────────────── egress proxy ◀────┘  (the app's network is internal)
```

**With a server** ([server.md](server.md)): the same app runs in a rootless Podman pod on a Linux machine, reached
over Tailscale with HTTPS. The Mac keeps the browser page and the sync job, and you keep the keys where you like: the
Keychain, or a password manager the sync job reads with a command.

In both setups:
- **The app's network is closed:** its only route is to the model server.
- **Requests carry a key:** the page sends the user key, and the sync job the sync key, as `X-Api-Key`. Before
  either sends its key, the app has to prove it holds the same key (`POST /identity`: an HMAC of a fresh nonce), so
  whatever else answers at the app's address never gets it.
- **The sync job only talks HTTP:** it uploads recordings, fetches notes and sends your edits back. It never touches
  the app's files directly.

## Every conversation is a move on a state machine

The app is built on [Trax](https://github.com/TraxSharp/Trax). Nothing crosses a process boundary as a bare
mutation, a folder scan or a fire-and-forget call. The sync job, the page and the calls to the model server each
**propose a move**. Trax checks it against three things:
- the stored state;
- the caller's role;
- the move's guards.

It then either applies the move or returns a typed reason, such as `NO_TRANSITION`, `GUARD_FAILED` or `DUPLICATE`.
The machine's state is the single record of where each conversation stands. The work inside a state is a **train**:
a chain of small, typed steps, recorded run by run.

| Machine | One per | States | Moved by |
|---|---|---|---|
| **Meeting** | recording (its SHA-256) | Announced, Transcribing, Transcribed, Summarizing, Summarized, plus TranscribeFailed, Cancelled, SummarizeFailed, Discarded, WaitingForTools (no speech tools yet), and Restoring, RestoringTranscript (brought back from its note) | the sync job and the page (announce, arrived), the health train (summarize), you (retry, discard), the sync job (a note to bring back) |
| **Entry** | recording | Filed, Archived | you, on the page or in Obsidian (title, date, project, tags, notes, ticked action items) and on the page (meeting type); the health train (auto-tags) |
| **Project** | project | Active, Archived | you (rename, archive, its meeting type); a project named in a note starts one |
| **Live** | recording session | Live, Ended | the page's Record and Stop (and a 6-hour timeout) |
| **ModelLink** | the model server | Unknown, Available, Busy, Unavailable | the health train every 30 s; summaries claim and release it |
| **Note** | a meeting's Obsidian note | Offered, Delivered, Withdrawn, Gone | the export train (offer), the sync job (fetched, removed), discarding the meeting (withdraw) |
| **Corrections** | the app (one) | Active | you, in Word Corrections (each rule is applied whenever a transcript or summary is read, so it fixes past meetings too) |
| **MeetingTypes** | the app (one) | Active | you, in Settings → Meeting types (your own types; the built-in ones are in the code) |
| **Vault** | the notes vault | NotSetUp, Idle, SyncRequested, Syncing, Failed | the sync job (report, progress, auto-sync), you (Sync now, the auto-sync switch) |
| **Recording** (browser) | a recording, in IndexedDB | Recording, Announcing, Uploading, Confirming, Sent, Failed | the page's capture (and the notes and meeting type you add while recording), and each answer from the app |
| **LiveLink** (browser) | a live session | Opening, Streaming, Closing, Closed, Lost | the page, from the app's answers |

### The Meeting machine

```mermaid
stateDiagram-v2
  [*] --> Announced: announce (sync job) / startRecording (page)
  Announced --> Transcribing: Arrived (hash matches)
  Transcribing --> Transcribed: done
  Transcribing --> TranscribeFailed: failed
  Transcribing --> Cancelled: cancelled
  TranscribeFailed --> Transcribing: Retry
  Cancelled --> Transcribing: Retry
  Announced --> WaitingForTools: WaitForTools (no speech tools yet)
  TranscribeFailed --> WaitingForTools: WaitForTools
  Cancelled --> WaitingForTools: WaitForTools
  WaitingForTools --> Transcribing: ToolsReady (the health train, once they're downloaded)
  WaitingForTools --> Discarded: Discard
  Transcribed --> Summarizing: Summarize (model available)
  Summarizing --> Summarized: done
  Summarizing --> SummarizeFailed: failed
  SummarizeFailed --> Summarizing: Summarize
  Summarized --> Summarizing: Summarize again
  Announced --> Restoring: Restore (its note has a summary)
  Announced --> RestoringTranscript: RestoreTranscript (no summary)
  Restoring --> Summarized: files check out
  RestoringTranscript --> Transcribed: files check out
  Restoring --> SummarizeFailed: failed
  RestoringTranscript --> SummarizeFailed: failed
  Announced --> Discarded: Discard
  Transcribed --> Discarded: Discard
  Summarized --> Discarded: Discard
  SummarizeFailed --> Discarded: Discard
  TranscribeFailed --> Discarded: Discard
  Cancelled --> Discarded: Discard
```

Discard works from any state but those that run a train: Transcribing, Summarizing, Restoring and RestoringTranscript.

A few rules make this hold together:
- **Only events enter Transcribing** (Arrived, Retry), never an outcome, so a failed run is retried by entering the
  state again.
- **Summarizing is entered only while the ModelLink says the model is available.** A summary waits for the model
  instead of failing.
- **The app reads only the one intake file an Announced meeting expects,** named by its hash. It never scans a folder.
- **The transcript is what everything later is made from.** So the recording is deleted as soon as the transcript is
  written. A meeting can be summarized again, but not transcribed again.

### Two roles

- **The user key** (role User; the page also gets Operator for the operations console): everything you do on the page,
  and what an AI app you connect reads through `/mcp` (read-only, [using.md](using.md#use-your-meetings-from-claude-and-other-ai-apps)).
- **The sync key** (role Sync): announce and deliver recordings, fetch notes, send your edits (which change a
  meeting's title, date, project, tags, notes and ticked items) or a note to bring a meeting back, and report on the
  vault. It can't list, search, archive or discard meetings. It can read the notes waiting to go to the vault, and those
  hold the summary and the whole transcript; the app deletes each once it has been fetched, so a stolen sync key
  reads only the notes still in flight.

## Speech

Speech runs on the CPU, with [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) 2.0.3. Every model file is checked
against `ops/docker/models.sha256` at build time.

- **Words:** Parakeet TDT 0.6B v3 (int8). It covers 25 European languages.
- **Who spoke:** pyannote segmentation 3.0, then CAM++ speaker embeddings, clustered at a threshold of 1.0.
- **Live text:** Silero VAD cuts each side into sentences, and Parakeet decodes them in-process.
- **"You":** in a page recording your microphone is the left channel, so a line whose energy is on the left is yours.

### Benchmark

These numbers come from the AMI meeting ES2004c (38.9 minutes, 4 speakers, real mixed-headset audio), run on 6 CPU
cores with no network. "Speed" is processing time as a share of the audio's length, so lower is faster.

| Stage | Engine | Time | Speed | Peak memory | Quality |
|---|---|---|---|---|---|
| Speakers | pyannote 3.0 + CAM++ | 1.9 min | 0.049 | 0.4 GB | 86.5% of speech on the right speaker |
| Words | **Parakeet TDT 0.6B v3 int8**, ≤30 s chunks, batches of 4 | 2.7 min | 0.069 | 2.3 GB | **24.5% WER** |
| Words | Whisper large-v3-turbo q5_0 (whisper.cpp), whole file | 23.7 min | 0.609 | 2.3 GB | 31.8% WER |

The whole pipeline runs at 0.118, so an hour of audio takes about 7 minutes. The WER is measured against AMI's manual
transcript with simple normalisation (fillers such as "um" count against both engines), so it's pessimistic. Whisper
was 9 times slower and worse over a long meeting, so it was rejected. Decoding every segment in one batch ran out of
memory, which is why the train decodes chunks of 30 seconds or less in small batches. That's also where its
per-chunk progress comes from.

**The speaker threshold** was swept over three AMI meetings from different sites, each with 4 speakers. Each cell
shows the number of speakers found and the share of speech put on the right speaker:

| Threshold | ES2004c | IS1009c | TS3003c |
|---|---|---|---|
| 0.9 | 7, 85.7% | 7, 91.0% | 4, 89.1% |
| **1.0** | **4, 86.5%** | **5, 91.2%** | **4, 89.1%** |
| 1.1 | 4, 86.5% | 4, 91.4% | 4, 89.1% |
| 1.2 | 2, 56.8% | 2, 60.1% | 1, 36.2% |

Every meeting collapsed at 1.2, so 1.1 sits right at the edge. The default is 1.0, which finds the right number or
one extra. An extra speaker can be merged later; two people folded into one can't be split.

## Summaries

The app sends the transcript to an OpenAI-compatible model server, asking for JSON in a fixed schema: a gist, a
summary, decisions, action items with owners, open questions, and topic tags. It also passes the tags you already use,
so they stay consistent. A long meeting is summarized in parts of up to 140,000 characters, and the parts are then
merged. The model server sees the whole transcript; [data.md](data.md#what-the-model-server-sees) lists everything
it's sent. Some servers, such as LM Studio with Qwen, return the structured answer in `reasoning_content`; the client
reads it from either field.

<img src="images/decisions.png" width="800" alt="The Decisions view: every decision from every meeting, newest first, each linking back to its meeting.">

The transcript the model reads is numbered by turn (`#12 [3:04] Dana: …`), and each decision and action item comes back
with the turns it was made in. The page links each one to its place in the transcript.

**Meeting types** add sections to the summary. A meeting's type is its own, else its project's, else General. General
asks the model exactly what it asked before types existed. Any other type adds a few lines to the prompt, one per
section, and asks for `sections`: an object with a list of short points per heading. Local models are small, so this
is kept simple, and the answer is read loosely: a heading in another case, a single string of lines, or a section
left out is fine; an empty section is dropped. The sections aren't checked against the transcript like decisions and
action items: each check is a call to the decision model, and a list of points is a summary, not a claim. They are
kept apart, as the model's summary. Changing a type doesn't touch a summary already made; summarizing again does.

### A cloud model (opt-in)

Off by default (`Ollo:Cloud:*`, `src/Ollo/Cloud`). When it is on, every request above for a meeting outside a
Keep-local project goes to the provider instead of the model server: the summary, its checks, follow-ups, Ask, the
live agenda and the "so far". Where a request goes is decided once per train run (`ModelPlace`, from the meeting's
project) and carried into the trains it starts (`RouteScope`, an async-local); a scope that is local can't be widened
to the cloud, so a Keep-local meeting's child trains stay local too. `ModelClient`, the deciders and the indexer ask
`ModelPlace` before each call, so no caller can reach the cloud by forgetting to check.

**Where the setting lives.** One source of truth: the server's configuration, `Ollo:Cloud:Provider`, `Url`, `Model`,
`DecisionModel`, `EmbeddingModel`, `Consent` and the secret `ApiKey`. The Mac app keeps your choices in its defaults and
hands them to the server it runs as `--Ollo:Cloud:*` arguments, with the key on stdin; Docker maps `.env`'s
`OLLO_CLOUD_*` to the same names and mounts the key as a file. The server checks the whole set at startup
(`CloudSetup`): an unknown provider, no consent, no key, a URL that isn't plain `https://` with a host, or a custom
provider without a model each stop it with a message, rather than running half on.

**The presets.**

| | Anthropic | OpenAI |
|---|---|---|
| Address | `https://api.anthropic.com/v1` | `https://api.openai.com/v1` |
| API | Messages (`/v1/messages`) | Chat Completions (`/v1/chat/completions`), Embeddings |
| Summaries, Ask, "so far" | `claude-opus-5-5` (effort medium) | `gpt-6.2-sol` (reasoning effort medium) |
| Checks, live agenda | `claude-haiku-5-5` (effort low) | `gpt-6-luna` (reasoning effort low) |
| Search by meaning | none | `text-embedding-3-small` |

A custom provider uses Chat Completions at its address, with your models, `max_tokens` and temperature 0.2.

**Why Anthropic's own API, not its OpenAI-compatible endpoint.** Anthropic also answers Chat Completions requests, which
would have meant one client for every provider. But Ollo's answers are JSON in a fixed schema, and that endpoint
doesn't enforce `response_format`'s schema; the Messages API does (`output_config.format` with a JSON schema, decoded
to fit it), so a summary can't come back malformed. The Messages API also takes `effort` (a cheap, quick answer for
the checks, a careful one for summaries) and, for Opus 5.5, server-side `fallbacks` (`"default"`, with the
`anthropic-beta: server-side-fallback-2026-07-01` header: if a safety classifier declines the request, Anthropic runs it
again on a fallback model in the same call rather than refusing; Haiku 5.5 has none), and reports `stop_reason`
`refusal` and `max_tokens` plainly. Requests carry `anthropic-version: 2026-10-21`, which takes no `temperature`.
Thinking is left adaptive (it can't be turned off on Opus 5.5), so `max_tokens` leaves room for it. The schemas are made
strict for both providers (`CloudSchema.Strict`: every object closed, every property required, and the length, range
and count bounds Anthropic's structured outputs don't take removed, for OpenAI too); Ollo's own reading still checks
what comes back. OpenAI's reasoning models are asked with `max_completion_tokens` and `reasoning_effort`, and no
`temperature`.

**Requests in parallel.** The local model server is one GPU, so Ollo sends it one thing at a time. A cloud model isn't:
up to `Ollo:Cloud:MaxConcurrent` requests (4) go at once, so the live agenda doesn't wait for a summary and a cloud
summary doesn't claim the local model. Summaries still run one at a time. A 408, 409, 429 or 5xx (529 is Anthropic's
"overloaded") is tried again, four tries in all, after the `Retry-After` the provider gives (seconds or a date), else after
2, 4 and 8 seconds; a wait over two minutes isn't, and the request fails with the provider's reason. Each request has
a time limit (`Ollo:Cloud:TimeoutMinutes`, 10). The health check asks the provider's `/models` every 5 minutes while it
answers (every 30 seconds while it doesn't), and the sidebar shows the result.

#### What a cloud model costs

Rough figures, per hour of meeting, at the list prices of December 2026 ($ per million tokens, input / output: Claude
Opus 5.5 4 / 20, Haiku 5.5 0.10 / 0.50, GPT-6.2 Sol 2 / 10, GPT-6 Luna 0.10 / 0.50, text-embedding-3-small 0.02).
An hour of talk is about 9,000 words, some 12,000 tokens. Reasoning counts as output, so the output figures allow for
it.

| Per meeting-hour | Tokens in / out | Anthropic (defaults) | OpenAI (defaults) |
|---|---|---|---|
| The summary: transcript, notes, memory and instructions | ~15K / ~3K | $0.12 (Opus) | $0.06 (Sol) |
| Its checks: ~25 points, each with the lines it cites | ~30K / ~10K | $0.01 (Haiku) | $0.01 (Luna) |
| Recording, the live agenda: 180 checks, every 20 s | ~360K / ~90K | $0.08 (Haiku) | $0.08 (Luna) |
| Recording, "so far" every 5 minutes, over the session so far | ~85K / ~6K | $0.46 (Opus) | $0.23 (Sol) |
| Search by meaning | ~15K | none | under $0.001 |
| **A recorded meeting, all of the above** | | **about $0.67** | **about $0.38** |
| **A meeting dropped in (no live agenda)** | | **about $0.13** | **about $0.07** |
| An Ask question: up to 8 meetings' passages | ~8K / ~1K | $0.05 | $0.03 |

The live agenda is why the checks have their own, cheaper model: on the summary model, its 180 checks an hour would
cost about $3.20 with Opus. The "so far" is the largest part with the defaults; turn it off (`Ollo:LiveGistEvery=0`)
or set the summary model to a cheaper one to save most of it. Prompt caching would cut the repeated live context
further; Ollo doesn't ask for it yet.

## Decisions

The notes are checked after they are written, by small trains that each ask one typed question and route on the answer
with Trax's `Decide`, `Gate` and `Switch`. The questions go to a decision model if one is configured
(`Ollo:DecisionModel`, such as Nimble), through Trax's System One decider, or else to a chat model: a small one of
their own when `Ollo:DecisionChatModel` names one (such as Qwen3.5-4B in LM Studio), else the chat model. Every answer is
recorded against its run (`trax.decision`), so a retry replays it, and your edits afterwards are labelled data for
tuning the bars.

| Train | Asks | Then |
|---|---|---|
| `CheckClaim` | Do the cited turns back up this decision or action item? | Below 0.6 it is kept, but listed apart as "maybe". |
| `CheckMisheard` | Did the speaker mean the suggested name where the transcript has these words? | At 0.6 the correction is offered in Settings, to add or dismiss. |
| `FollowUpItem` | What does this meeting say about an open action item from the project's last six meetings: done, progressed, blocked, not mentioned? | Done (at 0.75) ticks it in its own meeting; the rest are listed under "Since last time". |
| `CompareDecisions` | Does this decision reverse one from the project's last ten meetings? | At 0.7 it is listed under "Changes earlier decisions". |
| `FitProject` | Does this meeting, filed under no project, belong in this one, judging by its recent meetings? (once per active project) | The most likely at 0.6 is offered on the page, with the summarizer's title. You file it. |
| `TagLive` | In the last lines of a live transcript, was something decided, a task taken on, a question left open? | At 0.85 the page notes the moment on the recording; from 0.5 it offers to, and it goes on the live agenda. |
| `FollowQuestion` (live) | What do the newest lines do with a question raised earlier: answered, still open, dropped? | Answered at 0.7, dropped at 0.8, moves it down the agenda and off "Not discussed yet"; less leaves it open. |
| `FollowUpItem` (live) | The same question as after the meeting, for each of the Brief's open items against the newest lines. | Done at 0.75 ticks it off on the agenda (not in its meeting: that waits for the summary); progressed or blocked at 0.5 says so. |
| `FindOwner` (live) | Who took on the task TagLive found: you (the microphone side), someone on the call, unclear? | You at 0.7 ("You took on"), someone else at 0.6; less is unclear. |
| `MatchSection` (live) | Do the newest lines say something for this section of the meeting's type? (one question per section) | At 0.7 the lines collect under the section. |
| `SpotRecall` (live) | Do the newest lines refer to an earlier meeting, decision or commitment? | At 0.7 the project's best matching earlier decision or action item (by meaning, at 0.5, with an embedding model; else half its words said) shows as a card. |
| `CompareDecisions` (live) | The same question as after the meeting, for a decision TagLive found against the project's recent decisions most like it. | At 0.7 a "Changes the decision of" card. |

### The live agenda

While the page records, every 20 seconds (`Ollo:LiveTagEvery`) the newest lines go through the live checks above,
and what they find is the live agenda: state the app keeps with the live session, in memory, and sends with every live
answer (`agenda`, beside `lines`, `flags` and `gist`; `Live/Agenda/LiveAgendaView.cs` and its TypeScript twin
`web/src/recorder/agenda.ts`). The page tells it the project, the meeting type, the calendar event's end and whether
it is on; it never computes the agenda itself, so the Mac app's floating panel (`/?view=live-panel`, which follows
`GET /live/current`) shows the same one.

One model server has one card, so each tick's checks are planned and capped (`LivePlan`): at most 16 questions about
the newest lines, in this order: TagLive (3), recall (1, with a project), the open questions (newest first, up to 6),
the Brief's open items (the likeliest first, up to 6), the type's sections (up to 6). Two of the 16 places are kept
for the sections when the type has any, so a busy tick doesn't leave them out every time; a place they don't use goes
back to the others. Then at most 8 about what they
found: who took on each new task, and whether each new decision reverses its two likeliest earlier ones. Every check
is its own small train and records its own decision, but a tick's trains run together and their questions go out
together (`DecisionBatch`): to the chat model as one request (the states side by side), to a decision model one
request per state (TagLive and recall share the window, so theirs is one). Talk time needs no model. "Catch me up"
asks the chat model, only when pressed. Like the rest, all of it waits while a summary holds the local model, but for
the checks with a decision chat model of their own (below); with a cloud model on, a recording outside Keep-local
projects goes to it and doesn't wait.

A decision model is the one to have for this. Without one the chat model answers, one generation of a few seconds per
tick that the next tick may have to wait for, with probabilities that are its own guesses. A small local System One
model such as Nimble (`Ollo:DecisionModel`) answers a tick's questions in well under a second, calibrated, and the
bars above are tuned for it. It runs on the same model server; Ollo doesn't download it.

Without one, a small chat model (`Ollo:DecisionChatModel`) can answer instead: the same prompt and the same merged
request as the chat model, answered by a 4B model loaded beside it. It answers worse than the chat model (about two
live questions in three right against more than four in five, in the evaluation below) and as surely when it's wrong,
so no bar makes up for it; what it buys is checks while a summary runs. It is the one decider that doesn't wait while a
summary holds the model link (the gist and "Catch me up" still do): a llama-server router or a System One model shares
the one card with the chat model and would swap it out, but a small chat model in LM Studio stays loaded beside the
big one on a Mac's unified memory, so asking it moves nothing. Ollo neither loads nor unloads it, with
`Ollo:ModelOnDemand` too: you load it once, and the sidebar shows it as the decisions model. How the candidates did,
and how to run the evaluation again, are in [development.md](development.md#the-decision-model-evaluation).

The chat model, and a decision chat model, are asked not to think first (`reasoning_effort: none`) and to write the
answers and nothing else (`additionalProperties: false`). LM Studio's grammar holds from the first token, so a thinking
model wrote its answer as its first thought without having thought, and, free to add fields, a small model wrote a
paragraph of reasoning after every answer, which only slowed the tick and once cut it off at its length limit.

What you keep or dismiss on the agenda is recorded as a run of its own (`LabelLiveItem`, whose input, kept in the run
history, names the run whose decision made the item, its kind and status, and your verdict): labelled data for the
bars, as Review's choices are for the checks after a summary.

The sidebar shows each model as connected or not, from the health check every 30 seconds: connected means the model
server answered and lists it, and a llama-server router also says whether it is loaded.

Only meetings filed under the same project are compared. With an embedding model (`Ollo:EmbeddingModel`), each
meeting also gets an index of its transcript, decisions and action items as vectors (`index/<sha256>.json`): it finds
where a meeting talks about an earlier item or decision, and Ask uses it to pick meetings and passages by meaning.
Without one, both go by shared words.

A check the decision model doesn't answer is skipped and named in the summary. It never stops the notes from being
written. While a summary holds the model, live tagging waits, because the model server has one card and asking would
swap the summary's model out; only a decision chat model, loaded beside the chat model, goes on.

Hotwords (biasing the recognizer toward your terms) were tried and dropped: sherpa-onnx 2.0.3 accepts a hotwords file
for Parakeet TDT with modified beam search, but on test speech it changed nothing even at a score of 5.

## Obsidian notes

Each meeting is one Markdown note: front matter (for Obsidian Bases), the gist, the summary, the meeting type's
sections, the decisions, the action items as checkboxes, a **My notes** section, and the full transcript. A type's
sections sit under a heading of its name (`## Standup`, then `### Blockers`), and the `type` property names it; a
General meeting's note has neither, so it reads as it did before types. Reading a note back finds the sections by that
property, so a type this copy of Ollo doesn't know still comes back with its sections. The sync job writes each note readable by your
user only, and its log names meetings by their hash, never by title.

- **What comes back:** when you edit the note, the sync job sends it back. The app keeps your title, date, project,
  tags, My notes and ticked items. Everything else in the note is rewritten on the next export.
- **Discarding a meeting** deletes its transcript, summary and note in the app, and withdraws the note: the sync job
  deletes it from the vault, and the next push deletes it from the repository's files. Its earlier versions stay in
  the repository's git history, transcript included, in every clone, until you purge them by hand
  ([data.md](data.md#purging-a-note-from-the-repos-history)). Ollo never rewrites a repository's history itself.
- **Sharing:** the vault can be a git repository. Every note in it carries the whole transcript, so anyone with access
  to the repository reads every meeting. The sync job commits, merges and pushes when you press Sync on the page, and,
  since auto-sync is on once a repository is connected, on its own once the vault has been quiet for 5 minutes (the
  page's switch turns that off). When two people change the same lines, yours stays in the note and theirs is kept
  beside it as a conflict copy.
- **Where git runs:** on your Mac, in the server setup and in the Mac app, with your own SSH key, or for an `https://`
  remote with an access token kept in the Keychain (the Mac app's **Connect a Repo…**). Any git server works. The
  Docker-only setup leaves git off, because the sync container never gets your credentials.
