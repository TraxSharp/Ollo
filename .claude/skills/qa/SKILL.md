---
name: qa
description: QA Ollo by hand, interactively, on a throwaway copy - in a browser against a disposable Docker instance with seeded meetings, and in an isolated "Ollo QA" Mac app with a fake calendar and Reminders. Use when asked to "QA" something, "test it in the app", "check it works", try a feature end to end, or reproduce a bug in the page or the Mac app.
---

# QA Ollo

Everything here runs on throwaway copies. The user's real Ollo (the Mac app in /Applications with its data, keys and
permissions, and any Docker setup named `ollo-*` without `qa`) is never used.

## Never

- Open, quit, rebuild or touch `/Applications/Ollo.app`, the `net.traxsharp.ollo` defaults, Keychain items of service
  "Ollo", `~/Library/Application Support/Ollo`, `~/Library/Logs/Ollo`, or `~/Ollo`. Never `bash mac/build.sh --install`.
- Read the user's keys or secrets (`.env`, `server.env`, `ops/docker/local.sh --user-key`, their password manager,
  their Keychain). The QA key in `ops/qa/.qa/user-key` is yours to read: up.sh made it and it opens only the QA copy.
- Send anything into the user's own accounts: don't let a task-app link (Things, OmniFocus, Todoist), a `mailto:` draft
  or a share-menu target (Mail, Messages, Notes, AirDrop) actually open or send. Open the menu or prompt, check it,
  cancel. Don't connect a notes repo in the QA app (git would use the user's credentials).
- Remove Docker resources you didn't create, or prune (`docker system prune`, other volumes).

## Pick the layer

1. **Automated first.** Host tests and page scenarios (Playwright against the real host, fake speech and model):
   `bash ops/test/run.sh` (all host tests) and `bash ops/test/run.sh 'bash ops/test/page-tests.sh [FeatureTitle]'`
   (`--out TestResults/page` brings a failure's trace back). Mac: `swift build --package-path mac` and
   `swift test --package-path mac` (if it says "TestingMacros plugin not found", add
   `-Xswiftc -plugin-path -Xswiftc /Library/Developer/CommandLineTools/usr/lib/swift/host/plugins/testing`).
2. **The QA stack in a browser**, for anything on the page: real speech and the user's LM Studio for summaries.
3. **The Mac QA build** with computer use, only for what is the Mac app's: the calendar, the reminder notification,
   Reminders, the share menu, printing, the page bridge, Settings.

## The QA stack (browser)

```bash
bash ops/qa/up.sh        # builds from this checkout (10-15 min the first time; --no-build reuses), starts, prints:
                         #   page http://127.0.0.1:5499/, a one-time sign-in link, the MCP URL, the key file
bash ops/qa/seed.sh      # 4 meetings in 2 projects, spoken by macOS voices; waits until each is summarized (~3 min each)
bash ops/qa/signin.sh    # a fresh sign-in link: good once, for 60 s. Navigate the browser to it; never type the key
bash ops/qa/mcp.sh       # checks /mcp, prints the `claude mcp add-json` command (headersHelper reads the QA key file)
bash ops/qa/down.sh      # removes containers, volumes, networks, images, builders and ops/qa/.qa; prints what it removed
```

Seeded meetings (projects "Platform team", "Acme account"): **Platform standup** (Standup: Yesterday/Today/Blockers;
keeps Elasticsearch; Marcus owes the deploy pipeline fix), **Dana / Marcus 1:1** (1:1), **Acme pilot call** (Customer
call: SSO, CSV export, price objection; decides a 20-seat pilot from January 15; SOC 2 report and pilot pricing owed;
open question on a DPA), **Search planning** (Planning: says the pipeline item is done and reverses the
Elasticsearch decision, so Since last time / Changes earlier decisions may show them; the model doesn't always flag
them). Speakers come out as "Speaker N" until named, and speech recognition hears "Elasticsearch" as "Elastic's Arc"
(a ready case for Fix a word / Settings → Corrections). The QA inbox is `ops/qa/.qa/home/inbox` (drop audio there to
test the sync path) and the Obsidian notes land in `ops/qa/.qa/home/notes`.

Check state without the page (the key goes through a config on stdin, never argv):

```bash
bash -c '. ops/qa/lib.sh; gql "{ discover { meetings { timeline { meetings { title state meetingType projectKey } } } } }"' | jq
docker logs ollo-qa-app    # the server; docker logs ollo-qa-egress | grep 1234 shows model calls
```

## The Mac QA build ("Ollo QA")

```bash
bash ops/qa/mac-up.sh                  # builds mac/build/Ollo QA.app (+ its server from this checkout, the first time), opens it
bash ops/qa/mac-up.sh --calendar       # fresh times in the fake calendar (another reminder 90 s from now)
bash ops/qa/mac-up.sh --speech-tools-from-app  # clone the installed app's speech tools instead of a 600 MB download (ask the user first)
bash ops/qa/mac-down.sh                # quits it, removes the app, its defaults, Keychain items, TCC grants, data, logs, caches
```

It is `net.traxsharp.ollo.qa` ("Ollo QA" in the menu bar and window title), compiled with `-DOLLO_QA`: data, speech
tools and notes in `~/Library/Application Support/Ollo QA` (notes in `home/Ollo/notes`), logs in
`~/Library/Logs/Ollo QA`, server on 127.0.0.1:5420, keys made fresh each launch, no updates, no global shortcuts,
links `ollo-qa://`. It starts with no meetings: use **Import a file** with a seeded file from `ops/qa/.qa/seed/*.m4a`
(needs the speech tools) or record. Confirm you're driving the QA app: the window title says "Ollo QA".

Fake calendar (`ops/qa/calendar.json`, written with real times to `…/Ollo QA/calendar.json`; turn it on in Settings →
Calendar, access is granted without a prompt): **Design review** started 5 min ago with 3 people (the one "now"),
**Budget review** declined (must never be picked), **Company offsite** all day (never picked), **Acme check-in** in
90 s with Erin (the reminder), **Dana / Marcus 1:1** weekly series (occurrences 14 and 7 days ago, in 3 h, next week),
**Dentist** on the Personal calendar (untick Personal and it disappears). Reminders writes to
`~/Library/Application Support/Ollo QA/reminders.json`: `jq . "$HOME/Library/Application Support/Ollo QA/reminders.json"`.

## Per feature: what to do, how to verify

- **Export** (meeting panel, Export ▾): Markdown, Word, Transcript, SRT, VTT go to `~/Downloads` (browser) - note
  each file name. `.docx`: `textutil -convert txt -stdout "<file>"` shows the headings, summary, decisions, action
  items with owners, and transcript; `qlmanage -p "<file>"` previews the layout (close it after). `.srt`/`.vtt`:
  `cat` them: numbered cues / `WEBVTT` header, increasing `HH:MM:SS,mmm --> …` (`.` in VTT) times, speaker names and
  correction rules applied. **PDF** opens the print dialog with only the meeting: check, then Cancel. Delete the files
  you exported.
- **Copy summary / Copy action items**: then `osascript -e 'the clipboard as «class HTML»'` (hex-encoded HTML: look
  for `<h`/`<ul>`/checkbox markup; `| xxd -r -p` after stripping `«data HTML` and `»` decodes it) and `pbpaste` for
  the Markdown. It overwrites the clipboard; say so in the report.
- **Draft email**: browser - it opens a `mailto:`; cancel the browser's "Open Mail?" prompt, or if the body was too
  long it says it copied it: `pbpaste` shows subject "Notes: <title>", gist, decisions, action items with owners, open
  questions, and no transcript. Mac app - the share menu opens: check it lists Mail/Messages/Notes, press Escape.
- **Task apps** (Settings → Task app; in the Mac app at the top of Action items): the per-item button, **Send open
  items to …** on a meeting, **Send all open to …** in Action items. Things/OmniFocus/Todoist: stop at the browser's
  open-app prompt and cancel (never in the Mac app: it opens them directly). Apple Reminders (Mac QA app only): send,
  then read reminders.json: one entry per open item, notes with "Owner: … / From: … / link".
- **Meeting types**: Settings → Meeting types (Mac: sidebar) - make one (name + sections with instructions), edit,
  delete; built-ins can only be read and copied. A project's ⋯ menu sets its type; a meeting's panel or the Brief sets its own.
  Change a summarized meeting's type: the panel offers **Summarize again as <type>**; after it, the summary has that
  type's sections (GraphQL `summary { typeName sections { name items } }`) and the Obsidian note in
  `ops/qa/.qa/home/notes` has them under a heading of the type's name and `type:` in its front matter.
- **Calendar** (Mac QA app): turn it on, press Record: the panel/Brief name "Design review", **Name speakers** offers
  Dana, Marcus, Lucy; Budget review, the offsite and the Dentist (other calendar, no people) are never chosen. Wait
  for the Acme check-in: a notification "Acme check-in starts at HH:MM. Record?" arrives about a minute before; its
  **Record** starts recording (the recording notice comes first, once). Stop and discard test recordings.
- **MCP**: `bash ops/qa/mcp.sh`, give the user the printed command to add it (don't edit their Claude config
  yourself unless asked), or call it with curl as mcp.sh does: `tools/call` `search_meetings` {"query":"pilot"},
  `get_meeting` (8-char id prefix works; `include_transcript`), `list_action_items` (`owner`, `only_mine`),
  `list_projects`, `recent_meetings`. Discarded meetings and dismissed review items must not appear. Afterwards
  `claude mcp remove --scope local ollo-qa` if it was added.
- **Share / Print** (Mac app): open the share menu or print panel from the page's buttons, check it shows the right
  content, Cancel. Never pick a target.
- **Review, corrections, speakers, Ask**: use the seeded meetings (Keep/Dismiss with Y/N/U; Fix a word; Name speakers;
  Ask "what did we decide about search?" should cite Search planning).

## Finish

Run `bash ops/qa/down.sh` and/or `bash ops/qa/mac-down.sh` (whichever you started), delete exported files you made in
`~/Downloads`, remove an `ollo-qa` MCP entry if one was added, and report: what you tested, what passed or failed
(with the command or steps to reproduce), and what the down scripts printed as removed, plus anything you left and
how to remove it.
