# Developing Ollo

Nothing here builds or runs on your machine itself. The tests and the image builds run in containers, and every
download goes through the allowlist proxy in `ops/docker/egress/squid.conf`.

## The repository

| Path | What it is |
|---|---|
| `src/Ollo/` | The app: ASP.NET Core 10 on Trax. `Machines/` holds the state machines; `Trains/` the work, one folder per train and its junctions. `Audio/`, `Live/`, `Summaries/` and `Obsidian/` hold the pieces those trains use. `Intake/` has the few non-GraphQL routes (uploads, notes, `/sync/state`); `Mcp/` the read-only MCP server for AI apps (`/mcp`). |
| `src/Ollo/tests/` | NUnit tests (`Ollo.Tests`): unit tests, and integration tests against the real host with fake speech tools and a fake model. The page scenarios (`Ollo.PageTests`): Gherkin specs that drive the page in a headless Chromium against the same host. |
| `web/` | The page: React and Vite, with the typed GraphQL client Trax generates in `web/src/trax/` from the documents in `web/src/graphql/`. |
| `ops/docker/` | The Dockerfile (the app, the sync container, the test workbench), the egress proxy, the model checksums, and `local.sh`, the Docker-only setup. |
| `ops/mac/` | The sync job (run by the Mac app, by the Docker-only setup's sync container, or by hand or your own LaunchAgent with a server: [server.md](server.md#without-the-mac-app)), and the BlackHole check. |
| `mac/` | The Mac app ([mac/README.md](../mac/README.md)). |
| `ops/server/` | The server setup: the pod, its firewall, the build, and the Mac-side `deploy.sh` and `keys.sh`. See [server.md](server.md). |
| `ops/test/` | The test runner and the end-to-end checks. |
| `.github/workflows/` | CI (`ci.yml`): the NUnit suite, the page scenarios and the sync job's quick checks in the workbench, the image checks, the page's type-check and `node --test`, the Mac app's `swift build` and `swift test`, and the release tooling's `npm test`. Releases (`release.yml`), dispatched by hand: see [releasing.md](releasing.md). |
| `package.json`, `.releaserc.json`, `.github/release/` | The release tooling: semantic-release and the plugin that adds pull requests' release notes, with their tests (`npm test` at the root, in a container: `docker run --rm -v "$PWD":/src:ro node:22-bookworm sh -c 'cp -r /src /w && cd /w && npm ci --ignore-scripts && npm test'`). See [releasing.md](releasing.md). |
| `.github/brand/` | The logo, drawn by `draw.py`. |

## Running the tests

```bash
bash ops/test/run.sh
```

This builds the `workbench` image the first time: the .NET SDK, Node, ffmpeg, the same checked speech models as
the app, and Playwright's Chromium. It copies the repository in (it's never mounted), and runs:
- `host-tests.sh`: the NUnit suite;
- `page-tests.sh`: the page scenarios ([below](#page-scenarios));
- `ops-test.sh`: quick checks of the sync job against a stand-in for the app (`fake-app.py`), and of
  `ops/docker/local.sh` with `docker` stubbed;
- `sync-test.sh`: the sync job against a real Release build of the app, with a stub key command (`OLLO_SYNC_KEY_COMMAND`);
- `keys-test.sh`: `ops/server/keys.sh`, with `ssh` and the key commands stubbed.

Then, beside the workbench, `images-test.sh` checks what needs Docker itself: the egress proxy's `squid.conf`, and the
server pod's Tailscale container. It builds and starts only containers of its own, and removes them.

To run one script, pass it in quotes: `bash ops/test/run.sh 'bash ops/test/host-tests.sh'`. `--clean` removes the
image afterwards; it's about 4 GB.

The image's tag is a hash of `ops/docker/Dockerfile` and the `.sha256` files (`ops/test/workbench-tag.sh`), so a new
base image digest, tool version or model builds it again on the next run, and the older image is removed.
`OLLO_WORKBENCH=<image>` uses an image you already have instead, and `OLLO_TEST_CONTAINER=<name>` names the test
container, so several runs can share the machine.

How well a model answers the live questions is measured apart, against a model server:
[the decision-model evaluation](#the-decision-model-evaluation).

`sync-test.sh`, `live-check.sh` and `record-check.sh` need a real meeting recording: a 16 kHz mono WAV of at least six
minutes, at `IS1009c.wav` in the `ollo_ami` volume. Without it they print "skipped" and pass, so
`bash ops/test/run.sh` on a fresh clone runs the NUnit suite and skips the sync test. These checks used meeting IS1009c from the
[AMI Meeting Corpus](https://groups.inf.ed.ac.uk/ami/corpus/) (CC BY 4.0). Any recording of people talking works:

```bash
docker volume create ollo_ami
docker run --rm -v ollo_ami:/a -v "$PWD":/in:ro alpine cp /in/your-recording.wav /a/IS1009c.wav
```

## Page scenarios

`src/Ollo/tests/Ollo.PageTests` drives the real page in a headless Chromium (Playwright) against the real host, with
the NUnit suite's fake speech tools and fake model, so what the page does is checked like the server is. Each feature in
`specs/` is one area: exporting, copying, the follow-up email, task apps, meeting types, the calendar, the live
agenda, the cloud model, and a baseline of what the page did before them. Each scenario gets a host of its own on a loopback port, with a fresh data root,
and a fresh browser context; the page signs in the way "Open in Browser" does (a one-time code from `/key-handoff`).

```bash
bash ops/test/run.sh 'bash ops/test/page-tests.sh'                     # every feature
bash ops/test/run.sh 'bash ops/test/page-tests.sh ExportingAMeeting'   # one: its Feature: title, without spaces
bash ops/test/run.sh --out TestResults/page 'bash ops/test/page-tests.sh'
```

`page-tests.sh` builds the page into the host's `wwwroot` first (`npm ci`, `npm run build`), then the scenarios. A
failed scenario leaves its Playwright trace (`<scenario>.trace.zip`: open it at [trace.playwright.dev](https://trace.playwright.dev),
which reads it in the browser), a full-page screenshot, the page's console errors, and the whole `test.log` in
`TestResults/page`; `--out TestResults/page` copies them back. CI keeps them as the `page-scenarios` artifact.

In the Mac app the page talks to `window.webkit.messageHandlers.ollo`. A scenario that says "Given Ada uses Ollo in the
Mac app" stands in for the app's side (`Support/StandIns.cs`), set up as `mac/Sources/Ollo/MainWindow.swift` does it:
`window.olloApp` with the key (which is what makes the page's `inApp()` true), the recording choice, and a message
handler that records what the page posts. The steps answer as the app does, by calling `window.olloCalendarNow(...)`
or `window.olloRemindersDone(...)`. In every scenario `window.print()` and links to other apps (`mailto:`, `things:`…)
are recorded instead of opening anything. Recording uses Chromium's fake microphone.

**Adding steps.** Steps are plain Reqnroll bindings in `Steps/`, one class per area, with `Support/Moves.cs` for what
several share. They speak of people by name in the third person ("When Ada opens the meeting "Pricing review""), never
"I", and match with an anchored regular expression. A Given makes its data on the host the way the sync job and the
page would (`Support/Library.cs`, over GraphQL); a When does what the user does on the page; a Then reads the page,
the downloaded file, the clipboard, or what the page asked the Mac app for. Reqnroll sends usage data unless
`REQNROLL_TELEMETRY_ENABLED=0`: the workbench, the script and the lock-file workflow set it, and Ollo sends none.

**Later, on Trax's bindings.** The specs are in `specs/` because Trax's feature bindings
(`Trax.StateMachine.Gherkin.Reqnroll`) read every feature outside a `features/` folder as a spec: one about what the
machines don't cover, whose steps a test project registers itself. Moving to them needs a lexicon and glossary for
Ollo's machines, which are hand-written today. Then these steps move into `TraxFeatures.Configure` registrations
(`o.Given/When/Then(pattern, step)`, the same patterns), the glossary reads the Givens that are machine moves (a meeting
announced, transcribed, filed), and the people become the bindings' actors.

## The decision-model evaluation

How well a model answers Ollo's live questions: whether a tick settled a decision, agreed an action or left a question
open, whether an open question was answered, an earlier item moved, who took a task, whether a line belongs to a brief
section, whether something refers to an earlier meeting, whether two decisions are the same. It isn't a test and CI
never runs it (it's `[Explicit]`, category `DecisionEval`): it needs a model server and takes about ten minutes a model.

```bash
bash ops/test/decision-eval.sh                                        # today's path: the chat model answers
bash ops/test/decision-eval.sh qwen/qwen3.5-4b google/gemma-4-e4b     # each as Ollo:DecisionChatModel
OLLO_EVAL_MODES=tick,single OLLO_EVAL_TAG=try bash ops/test/decision-eval.sh qwen/qwen3.5-4b
```

Load the models in LM Studio first (`lms load <model> --context-length 8192` or more); the script loads, unloads and
downloads nothing. It runs in the test workbench, which reaches the model server through a proxy of its own
(`ollo-eval-egress`, on a network of its own), removed at the end with the test container. Results:
`TestResults/decision-eval/<model>.json` per model (a tag keeps a variant apart), and `report.md`, written from all of
them. The script's header lists the other settings.

**The data.** `src/Ollo/tests/Ollo.Tests/Eval/live-decisions.json`: 28 synthetic scenes (stand-ups, customer calls,
one-to-ones, planning), each a stretch of `You`/`Call` lines with what the meeting already holds (open questions,
earlier items, the meeting type's sections, the last meeting's decisions), and the gold answer to each question Ollo
asks of it. They lean on the hard cases: rhetorical questions, sarcasm, partial answers, a task someone else takes,
"last time we said…", a section mentioned but not spoken to. 247 answers are scored (a `null` gold is asked but not
scored, where either answer is fair). To add a scene, copy one and keep its questions within one tick (`EvalSet`
throws if `LivePlan` wouldn't ask them all).

**How it asks.** Each scene's questions are built by the real trains (`TagLive`, `FollowQuestion`, `FollowUpItem`,
`FindOwner`, `MatchSection`, `SpotRecall`, `CompareDecisions`) and asked through the same `IDecider` as in Ollo
(`BatchingDecider` over the chat-model decider, with `Ollo:Model` and `Ollo:DecisionChatModel` set), in four ways:
`tick`, the plan's two rounds merged as `LiveChecks` sends them (round one about 9 questions); `full`, all of a
scene's questions in one request (up to 16); `small`, four at a time; `single`, one at a time.

**What it reports.** Per model and mode, and per kind: accuracy (the answer against the gold); at the bar, what Ollo
does past the train's bar (shown right, missed, shown wrongly); ECE and a reliability table (is a 0.9 right 9 times in
10?); malformed answers; latency per request and per question.

**Results (2026-12-02, LM Studio on a 32 GB M-series Mac).** Tick mode, after the two fixes below:

| Model | Accuracy | Shown right / missed / shown wrongly | ECE | Round one (≈9 questions) | One question |
|---|---|---|---|---|---|
| Qwen3.6-35B-A3B, the chat model | 86% | 72 / 13 / 22 | 0.12 | 4.4 s | 0.76 s |
| Gemma 4 E4B | 68% | 64 / 19 / 56 | 0.20 | 6.7 s | 0.67 s |
| Qwen3.5-4B | 64% | 76 / 9 / 77 | 0.32 | 4.9 s | 0.58 s |

- The small models are no substitute for the chat model. They answer 0.9 or 1 whether they're right or not, so no bar
  helps: Qwen3.5-4B says yes to 28 of the 44 lines that don't belong to a section even at 0.85. Gemma 4 E4B is the
  better of the two but didn't load beside the 35B (LM Studio's memory guardrail); Qwen3.5-4B did.
- Merging helps up to a tick's size: the 35B gets 85-86% four at a time or as a tick, 82% at 16, and 70% one at a
  time (alone, it says yes to nearly every section). Qwen3.5-4B drops to 50% at 16. The tick's cap (16, two rounds)
  costs a little against smaller requests, not much.
- The bars (0.5 to flag, 0.85 to be sure) matter little with a chat model: its probabilities are nearly all 0, 0.9 or 1.
  The one kind it gets wrong at every bar is TagLive's "a decision was settled" (8 of 21 non-decisions shown at 0.5 and
  at 0.85, 3 at 0.95, no decision missed): a raised bar for decisions alone is worth trying, on more scenes than 27.

**The two fixes.** First runs, as Ollo asked before: the schema let a model add fields, so Qwen3.5-4B wrote a
paragraph of `reasoning` after every answer (383 tokens for 9 questions instead of 117, 9 s instead of 3 s) and 14 tick
answers were cut off at their length limit; the decision schema now sets `additionalProperties: false`. And Qwen's
template opens a thinking block, where LM Studio's grammar puts the JSON straight away; decision requests now send
`reasoning_effort: none` (LM Studio honours it for Qwen; `chat_template_kwargs.enable_thinking` it ignores), so the
answer is in the content. Tick accuracy before / strict schema / and thinking off: the 35B 84% / 83% / 86%, Qwen3.5-4B
58% / 59% / 64%, Gemma 63% / not run / 68%.

## Changing things

- **A GraphQL document in `web/src/graphql/`, or a train's input or output:** the image build regenerates the typed
  client. To refresh the checked-in copy, run:
  ```bash
  bash ops/test/run.sh --out web/src/trax 'cd src/Ollo && dotnet build -c Release -v q && \
    Ollo__DataRoot=/tmp/x dotnet bin/Release/net10.0/Ollo.dll --trax-export-client ../../web/src/trax/manifest.json && \
    cd ../.. && trax client --manifest web/src/trax/manifest.json --out web/src/trax --documents "web/src/graphql/*.graphql"'
  ```
- **The context server schema (`docs/ollo-context.graphql`) or a document in `src/Ollo/Context/Servers/GraphQL/ops/`:**
  regenerate Ollo's client from them, and the tests' contract fake from the schema (its junctions, in
  `tests/Ollo.Tests/ContextServers/Contract/Trains/*/*/Junctions/`, are written by hand: keep them):
  ```bash
  bash ops/test/run.sh --out src/Ollo/Context/Servers/GraphQL/Client --out scaffold \
    'trax client --schema docs/ollo-context.graphql --documents "src/Ollo/Context/Servers/GraphQL/ops/*.graphql" \
       --name OlloContext --namespace Ollo.Context.Servers.GraphQL --out src/Ollo/Context/Servers/GraphQL/Client && \
     source /etc/profile.d/proxy.sh && dotnet new install Trax.Samples.Templates::1.73.0 && \
     trax generate --contract --schema docs/ollo-context.graphql --path /ollo/graphql \
       --name Ollo.Tests.ContextServers.Contract --output scaffold'
  ```
  Then copy `scaffold/*.Trains/{Models,Trains,ManifestNames.cs}` and `scaffold/*.Hub/OlloContextContract.cs` into
  `tests/Ollo.Tests/ContextServers/Contract/` (dropping `.Trains` and `.Hub` from their namespaces), delete `scaffold/`,
  and fill in the junctions of any new field. `ContextSchemaTests` fails until the fake matches the file.
- **A NuGet package:** change its version in `src/Ollo/Directory.Packages.props`, then refresh the four lock files:
  the server's, the Mac app's server's (`packages.mac.lock.json`, restored with `-p:OlloMac=true`), the tests' and the
  page scenarios'.
  The image build restores in locked mode, so it fails until you do. To refresh them, run:
  ```bash
  bash ops/test/run.sh --out src/Ollo/packages.lock.json --out src/Ollo/packages.mac.lock.json \
    --out src/Ollo/tests/Ollo.Tests/packages.lock.json --out src/Ollo/tests/Ollo.PageTests/packages.lock.json \
    'dotnet restore src/Ollo -p:OlloMac=true --force-evaluate && dotnet restore src/Ollo --force-evaluate && \
     dotnet restore src/Ollo/tests/Ollo.Tests/Ollo.Tests.csproj --force-evaluate && \
     dotnet restore src/Ollo/tests/Ollo.PageTests/Ollo.PageTests.csproj --force-evaluate'
  ```
  Microsoft.Playwright is the exception: it moves with the Chromium in the workbench, so change `PLAYWRIGHT`,
  `PLAYWRIGHT_IMAGE` (its digest: `docker buildx imagetools inspect mcr.microsoft.com/playwright:v<version>-noble`) and
  `ops/docker/playwright.sha256` (the `.nupkg`'s, from nuget.org) in the same change. `page-tests.sh` stops when they
  differ, and Dependabot leaves it alone.
- **A base image:** the digests are the `ARG`s at the top of `ops/docker/Dockerfile`. Look up a new one with
  `docker buildx imagetools inspect <image:tag>`.
- **A speech model or sherpa-onnx:** update the URL in the Dockerfile and its line in `ops/docker/models.sha256` or
  `sherpa-<arch>.sha256`.
- **A build that needs a new download host:** add it to `build_sites` in `ops/docker/egress/squid.conf`, with a
  comment saying why. `docker logs ollo-egress | grep DENIED` shows what was refused.

The code follows Trax's analyzers. A few of their rules:
- one type per file;
- no `DateTimeOffset.UtcNow`: use the injected `TimeProvider`;
- methods of 60 lines or fewer;
- async I/O.

## Dependency updates

Dependabot (`.github/dependabot.yml`) proposes updates once a week, on Monday, in **one pull request** for every
ecosystem, which CI tests like any other and which is merged by hand:

- **NuGet** (`src/Ollo`), Trax's packages included. sherpa-onnx and Playwright are left out: each moves by hand with
  the tools pinned beside it (the image's and the Mac app's sherpa-onnx tools; the workbench's Chromium).
- **npm**: the page (`web`) and the release tooling (the root).
- **GitHub Actions**, by commit SHA, the **base images** in `ops/docker`, by digest, and **dmgbuild** (`mac`).

Only minor and patch updates come: a major (a new Trax, TypeScript or Ubuntu release, say) is taken by hand, so that
one breaking upgrade doesn't hold the week's other updates back. **Sparkle** (`mac`) gets security updates only, since
a new version also moves the release workflow's Sparkle tools, the notices and docs/releasing.md, by hand.

Each update waits seven days after a release is published before it's proposed, so a hijacked version is usually
caught and pulled first. Security updates come at once, in pull requests of their own.

A pull request with NuGet updates changes `Directory.Packages.props` but not the lock files, so CI fails on it at first.
`.github/workflows/dependabot_lockfiles.yml` heals it: it reverts any `VersionOverride` Dependabot wrote into a
project file, regenerates the four lock files with the commands above (in the SDK image the Dockerfile pins), and
commits them to the pull request's branch, signed by GitHub. That commit's CI run then waits for an approval: on the
pull request, press **Approve and run**, once, and CI tests the healed branch. If the restore itself fails, the
update needs a pin raised by hand.
