# Using Ollo

## Your first meeting

1. Press **Record**, say a few sentences, and watch the live transcript appear.
2. Press **Stop**. The recording uploads, is transcribed within a minute or two, and is summarized once your model
   answers.
3. Open `~/Ollo/notes` in [Obsidian](https://obsidian.md). Each meeting is a note: front matter for Obsidian's
   Bases, the summary, decisions, action items as checkboxes, your own notes, and the transcript. What you change
   there comes back to the app.

You can also drop audio or video files into `~/Ollo/inbox` (anything ffmpeg reads: `.m4a`, `.mp3`, `.wav`, `.mp4`,
`.mov`…), use **Import a file** (at the top of Meetings), or drop a file anywhere on the page.

## Finding your way

The sidebar has **Record** at the top (`r`), then the views (`1`–`5`), your projects, and at its foot what Ollo is
running on (the models, speech, notes sync; a *cloud* pill when a cloud model is on) and **Settings**.

- **Home:** the next event on your calendar with **Record** (the Mac app, calendar on), what waits on you in GitHub and
  your context servers (below), **Needs you** (summaries to review, meetings that look like one of your projects, decisions a later meeting changed), your recent meetings, and
  your open action items.
- **Meetings:** every meeting as a **Timeline** (a list, a week or a month), as **Notes** (a card per meeting), or by
  **Tags**; filter by project, tag, or the archived ones. A project in the sidebar opens Meetings filtered to it, and
  a meeting dragged onto a project is filed there. The search box searches everything, transcripts too.
- **A meeting** opens in place of the list: its type, date, length and speakers, the title, **Draft email**,
  **Export** and **⋯** (Review, Summarize again, Archive, Discard); the **Notes**, **Transcript** and **Audio** tabs;
  and its **Details** on the right (project, type, when, tags, your notes, people, what wrote it). The back link (or
  `Esc`) returns to where you opened it, and `j`/`k` go to the next and previous one.
- **Action items:** every meeting's, in one list: **Mine**, **Everyone** or **Done**, for one project or all. Each
  says who has it, which meeting it came from, and what a later meeting said about it (progressed, blocked, done).
  Tick one off here, in its meeting or in Obsidian.
- **Decisions:** every meeting's, newest first, with the later meeting that changed it, if one did.
- **Ask:** a question about your meetings, answered from the ones that match best (below).
- **Settings:** a section each for General, Recording, Models, Live agenda, Calendar, Meeting types, Notes and sync,
  AI apps (MCP) and Keys. In the Mac app, what only the app can change (models, keys, the calendar, what's recorded)
  opens the app's own Settings window from there.

## While recording

Recording opens the **live view** in the main window: the live agenda first, the transcript in a rail on its right.
Its header has the clock, when the calendar event ends, the Brief's project, the title, **Catch me up** and **Wrap up**.
The red **Recording** line in the sidebar brings it back from any other view.

- **Live transcript:** your words and the call's, a second or two behind, in the rail. It follows the newest line
  unless you scroll up to read.
- **Brief:** pick the meeting's project and see its open action items and recent decisions. Pick its type here too
  (below).
- **So far:** a three-line summary every few minutes.
- **Flagged moments:** when something is decided, someone takes on a task, or a question is left open, the moment is
  noted on the recording. Less certain ones are offered to note.
- **The live agenda,** in two cards (what's happening now; what's left from last time), kept by the app as the
  meeting goes (Settings → Live agenda turns it off; nothing leaves your machine, unless a [cloud model](#a-cloud-model-optional) is on and the recording's project
  isn't kept local):
  - **Open questions:** each question raised goes on a list, and moves down once it's answered or set aside, linked to
    the moment.
  - **The Brief as a checklist:** the project's open action items tick off as someone says they're done (or show
    progressed or blocked).
  - **You took on:** each task taken on says who took it: you, someone on the call, or unclear.
  - **The meeting type's sections:** what's said for a section collects under it (a Standup's Blockers, a customer
    call's Objections). General has none.
  - **From earlier meetings:** when someone refers to an earlier meeting, the project's best matching decision or
    action item shows as a card, with its meeting and date; a decision that changes one of the project's recent ones
    says "Changes the decision of" its date.
  - **Talk time:** your share of the speaking and the call's, and a quiet note when you've talked for 3 minutes
    without the call side speaking (Settings turns the note off).
  - **Catch me up:** a short recap of the last 5 minutes (or 10, or since the start), on request only.
  - **Not discussed yet:** Brief items and questions nobody has come back to, always at the bottom, and emphasised in
    the last 5 minutes of the calendar event, or once you press **Wrap up**.
  - **Keep or dismiss** each item: with one focused (Tab to it; `j`/`k` move between them), `y` keeps it and `n`
    dismisses it. Keeping or dismissing only changes
    what the agenda shows: it isn't recorded, and nothing learns from it.
- **Note** (`n`) writes your own note at that second, such as a link. **Mute me** (`m`) leaves your voice out; your
  call app's own mute can't be seen from the browser, so mute here too.

### Issues and pull requests in a meeting

When someone names an issue or pull request ("PR 238 in WidgetShop", "issue 12 in Ollo"), the live agenda shows a
card for it at the top: PR or Issue, its title (a link), its state (open, draft, merged, closed), and what each
connected source knows, side by side: GitHub's checks and reviews, and a context server's state, its notes and what
it's waiting on. Ollo spots the reference itself, without a model.

- **Named without a number:** when what's said matches the title of something waiting on you ("the zip code lookup
  bug", "Kim's sign-up PR"), a card asks *Did you mean this?*; **Yes, look it up** looks it up like any other, and
  dismissing it drops it. The matching runs on this Mac by the title's words: nothing is sent until you press Yes.
- **Live sessions:** a context server may run working sessions on an item (an interview, a review, a spec being
  written). Its card lists them; **Join** takes the meeting in as a participant (only the meeting's title and date
  go to it), and each open thread, section or question gets a **Send** for what the room settled, in your words.
  Nothing is sent until you press Send; **Leave**, or stopping the recording, leaves. Never for a Keep-local project.
- **Answers in the moment:** when someone asks about a card ("did that fix pass CI?", "who's reviewing it?"), Ollo
  reads it again from its sources and shows what they say under it: *Asked 3:20: “did that fix pass CI?” GitHub:
  Checks: 2 failing*. The model only picks which card and what about it; only the reference is looked up, never the
  question. Never for a Keep-local project.
- **What earlier meetings said:** under the card, *Last discussed* names the latest meeting that talked about it (a
  link to it), with the decisions and action items said there ("Decided: sessions; Sam: the test (done)"), and up to
  two before it. Read from your summaries on this Mac; meetings of another Keep-local project are left out, and
  meetings summarized before Ollo noted references name none.
- **Only the reference leaves the Mac** (owner/repo#238), never the transcript. Projects kept local are never looked
  up: their cards say *Not looked up* and show only what earlier meetings said.
- **Add one by hand** with **Add issue or PR** (`owner/repo#238`, `repo#238`, or `#238` for the repository last
  named). **Refresh** asks again when a source failed; dismiss a card like any agenda item.
- **A context server's question** waiting on someone shows with its answers (the recommended one marked) and a box for
  your own words. Your answer goes to that server as you. A picker that asks several things at once shows each of them;
  choose or type an answer for every one, then **Send answers**.
- **What the room settled:** while you record, Ollo checks whether what was just said answers a waiting question (at
  most two cards each round). When it's sure enough, the card says which answer the room seems to have agreed on
  ("Session, 86% sure") with a button to send it, or offers **Use what was said** for a question that takes words.
  Nothing is sent until you press it, and the suggestion goes away once the question changes.
- **Setting it up:** in the Mac app, **Settings → Connections**: GitHub's token (by default the command
  `gh auth token`, or any key source), the **Owners** whose repositories may be named, **Aliases** for names people
  say differently (`shopfront=acme/WidgetShop`), and the **Context servers'** addresses, one per line. Then
  sign in to each context server in the page's **Settings → Connections**: open the link, check it shows the code, and
  allow it. On a server, set the `Ollo:Context:*` settings instead (`Ollo:Context:Servers:0:Url`, `…:1:Url`, …).
- **Jira** (Cloud): set its site (`https://acme.atlassian.net`), your Atlassian account's email and an API token
  (from id.atlassian.com → Security → API tokens; kept in the Keychain or read by a command, like GitHub's), and
  optionally the **Projects** whose issues may be named. A meeting names an issue by its key, "WID-238" or "wid two
  thirty eight", with no "issue" before it. Its card shows the summary, status, type, assignee, priority, sprint and
  links; what waits on you there is the open issues assigned to you; an action item can be filed as a new task in a
  project, and either kind as a comment on an issue. On a server: `Ollo:Context:Jira:Url`, `…:Email`, `…:Projects`,
  and the token as the key file `Ollo__Context__Jira__Token`. Only the issue's key goes to Jira, never the transcript.
- **Context servers** are trackers that speak Ollo's own protocol: any tool can, and
  [context-servers.md](context-servers.md) says how. Each shows under the name it gives itself, and offers only the
  parts it has (questions, what waits on you, filing, live sessions).

### What's waiting on you

With GitHub or a context server set up, Ollo also shows what waits on you there, so you walk into a meeting knowing
it: pull requests asking for your review, your own with changes asked for or checks failing, open issues assigned to
you, and whatever a context server says waits on you (questions, handoffs and the like). Each is a link.

- **On Home,** under the next event (**Before your next meeting**; **Waiting on you** without one), grouped by kind.
- **In the live agenda,** **Waiting on you** is read as the recording starts, before anyone speaks, and folded under its
  count. Once someone names one of them, it's marked **Discussed**, with a link to its card.
- **What leaves the Mac:** nothing about the meeting. GitHub is asked for your reviews, pull requests and issues (only
  the **Owners**' repositories are shown, when set); a context server for what waits on you there. A recording in a project kept local
  doesn't ask at all. Ollo keeps the answer two minutes.

### Filing action items and decisions

An action item or a decision, on the live agenda or in a meeting's notes, has **File…** (shown on hover). It opens a
picker: a comment (GitHub), or what a context server offers, on each issue or pull request the meeting named, first;
then a new issue (GitHub), or a context server's own, in a repository you pick. It shows the title, which you can
change, and the exact text that will be sent. Nothing is filed until you press **Send**.

- **What is sent:** the item in plain words, its owner, the meeting's title and day, and the lines it was said in
  (four at most), quoted. Never the rest of the transcript.
- **Context servers** say what they take and how: a title or not, the lines quoted or not, and how long the text may
  be. A way that takes no quotes gets the item alone (the meeting's title and day go beside it); a long text loses its
  last quotes first. Either way the picker shows exactly what will be sent.
- **Once per source:** a filed item shows its link, and isn't offered to that source again. A saved meeting keeps
  the links with its other details; a live one keeps them while the live view is open.
- **Keep-local projects** never file anything out.

## Your calendar (the Mac app)

Turn it on in **Settings → Calendar**. It's off until you do, and it reads only the calendars on your Mac.

- **Home** shows the next event (one that started in the last 10 minutes, or the next within 12 hours), with
  **Record**.
- **When you record,** Ollo finds the meeting happening now or starting within 5 minutes. It skips all-day events
  and ones you declined, and prefers one with other people in it.
- **The meeting's title** comes from the event when the meeting has none. If it has another, its Details suggest the
  event's: **Use** fills it in, and you save.
- **The project:** the meeting's Details and the Brief suggest the project of your earlier meetings from the same series, or
  with the same title.
- **Name speakers** offers the people invited. Click a name to give it to the next speaker without one. When a
  speaker introduced themselves ("I'm Kim") or was handed the floor by name twice ("Kim, go ahead"), their name is
  suggested beside them (**Kim?**); click it to use it. That comes from the words alone, in the page: nothing about
  anyone's voice is used or kept.
- **Remind me to record:** a notification about a minute before a meeting with other people. **Record** in it starts
  recording. Ollo never starts on its own.

## After the meeting

- **Meetings from your notes:** a note in your vault for a meeting this copy of Ollo doesn't have (recorded by
  another copy, or before a reinstall) brings the meeting back by itself: transcript, summary, decisions, action items
  and your notes, but not the audio. In the Mac app, **Settings → Notes & Sync → Import from Notes…** offers every note again.
- **Review:** once a meeting is summarized, **Needs you** on Home offers its open questions, decisions and action
  items to **Keep** or **Dismiss** (**Later** puts it off) (`Y` / `N`, `U` to undo). Dismissed ones leave your notes, the Obsidian note, the
  brief before the project's next meeting and the follow-ups; the summary keeps them, so **Review** (the meeting's ⋯)
  brings them back.
- **Checked notes:** each decision and action item links to where it was said. Ones the transcript doesn't clearly back
  up are listed apart as "maybe".
- **Since last time:** open action items from the project's earlier meetings that this one talked about. One reported
  done is ticked in its own meeting.
- **Changes earlier decisions:** decisions that reverse one from an earlier meeting of the project.
- **Suggested filing:** a title, and the project the meeting probably belongs in. **Use** fills them in; you save.
- **Name the speakers:** **Name speakers** turns "Speaker 1" into a name everywhere, including the next summary.
- **Fix words:** select words in a transcript and **Fix a word**, or add rules in **Settings → Recording → Word
  corrections**
  ("K 8 S" → "Kubernetes"). Summaries also suggest corrections there, to add or dismiss. Rules apply everywhere you
  read, past meetings included; the original transcript is kept.
- **Meeting types:** a type adds sections to the summary. A standup gets Yesterday, Today and Blockers, per person.
  The built-in types are General (the summary as it always was), 1:1, Standup, Interview, Customer call, Planning
  and Retro. Make your own in **Settings → Meeting types**: a name, and a few sections, each with a line on what goes
  there. A project's **⋯** menu sets the type its meetings get. One meeting can have its own, in its Details or in the
  Brief while recording. Change the type of a meeting that's already summarized, and its notes offer to **Summarize
  again**. The sections are the model's summary, like the summary's
  text: they aren't checked against the transcript the way decisions and action items are. In Obsidian they sit under
  a heading of the type's name, and the note's `type` property names it.
- **Copy summary** and **Copy action items** put the notes on the clipboard twice over: as rich text, so a paste into
  Google Docs, Word, Notion, Apple Notes or Slack keeps the headings, lists and boxes, and as Markdown, for anything
  that takes plain text.
- **Ask** answers questions across your meetings ("What did we decide about pricing?") and links the meetings it used.
- **Action items** shows every meeting's in one list: **Mine**, **Everyone** or **Done**.
- **Settings → General** has notifications for when a transcript or summary is ready, the task app, the keyboard
  shortcuts, every setting the app runs with, and the setup checklist.

Press `?` (or **Shortcuts** at the foot of the sidebar) for the keyboard cheatsheet: `/` search, `a` ask, `r` record
or stop, `m` mute, `n` note, `j`/`k` next and previous meeting, `1`–`5` Home, Meetings, Action items, Decisions and
Ask, `Esc` back.

<table>
  <tr>
    <td width="50%"><img src="images/notes.png" alt="The Notes view: a card per meeting with its project, summary, decisions and action items, each item labelled with who owns it."></td>
    <td width="50%"><img src="images/actions.png" alt="The Action items view: every open item across meetings, grouped by who owns it, each linking back to its meeting."></td>
  </tr>
  <tr>
    <td><b>Notes</b>: every meeting's summary, decisions and action items at a glance.</td>
    <td><b>Action items</b>: everything still open, across meetings, with who has it.</td>
  </tr>
</table>

The screenshots show made-up meetings: the voices are macOS's text-to-speech, and the summaries come from a local model.

## Sharing a meeting

Nothing here sends anything by itself. Each button makes a file or a draft, and you decide where it goes.

- **Export** (on the meeting) saves a file to Downloads:
  - **Markdown** (`.md`): the summary, decisions, action items, open questions, your notes and the transcript.
  - **Word** (`.docx`): the same, for Word, Pages or Google Docs.
  - **Transcript** (`.txt`), and **subtitles** (`.srt`, `.vtt`) timed from the transcript. Speaker names and word
    corrections are applied.
  - **PDF**: opens the print dialog with the meeting alone on the page. Choose **Save as PDF** there.
- **Draft email** writes a follow-up from the summary: the subject "Notes: " and the title, then the gist,
  decisions, action items with their owners, and open questions. It never includes the transcript. In a browser it
  opens in your mail app; if the notes are too long for a mail link, the body goes on the clipboard and you paste it
  in. In the Mac app it opens the share menu instead (Mail, Messages, Notes, AirDrop). Read it over, then send it
  yourself.
- **Task apps:** pick one in **Settings → General → Task app**. Each open action item then gets a button that sends
  it there. **Send open items** on the meeting, and **Send open** in Action items, send them all at once. Each task's notes say who owns it, and link back to the meeting.
  - **Apple Reminders**, in the Mac app only. It asks for access the first time.
  - **Things** and **OmniFocus** open with the tasks filled in.
  - **Todoist** opens its Quick Add with one task, so its items are sent one at a time.

## A cloud model (optional)

Ollo summarizes with a model server on your machine or your own network. If you'd rather have a cloud model write the
summaries (it's faster, and needs no GPU), you can turn one on: **Anthropic** (Claude), **OpenAI**, or another
OpenAI-compatible API at an `https://` address. It's off by default.

- **In the Mac app:** Settings → AI Models → *Cloud model*. Choose the provider, change the models if you like (the
  fields show the defaults), paste the API key (or, with your keys kept by a command, the command that prints it),
  and **Turn On…**. **Turn Off** goes back to local only and forgets the key (a key command stays, unused).
- **In Docker:** `bash ops/docker/local.sh --cloud` asks for the provider and the key (or runs
  `OLLO_CLOUD_KEY_COMMAND`), and `--cloud-off` turns it off ([install.md](install.md#optional-a-cloud-model)).
- **On a server:** not supported yet ([server.md](server.md#a-cloud-model)).

Before anything is sent, Ollo shows this, once, and asks you to agree:

> For every meeting outside a project marked "Keep local", Ollo then sends to *the provider's host*:
> - the full transcript, with the names you gave the speakers, your title, the date, your notes and your notes at
>   moments in the meeting, the tags you use, your corrections' spellings and your projects' names, to write the
>   summary;
> - the summary's points with the lines they cite, and the project's open action items and decisions from earlier
>   meetings (its memory), to check and follow them up; for a meeting with no project, your projects' recent meeting
>   titles and gists, to suggest where it belongs;
> - while you record: the newest lines of the live transcript every 20 seconds, with the project's memory, for the
>   live agenda; the whole live transcript every 5 minutes, for its "so far"; and the stretch you ask Catch me up
>   about;
> - your Ask questions, with the notes and passages of your meetings found for them;
> - with the provider's embedding model (OpenAI's) and none of your own: the text of your meetings, earlier ones too,
>   and of what is searched for, to search by meaning.
>
> A Keep-local project's meetings, name and tags are never sent.
>
> Speech recognition stays on this Mac: the audio is never sent.
>
> The provider's terms decide how long it keeps what it is sent, and whether it trains on it. Read them first.
>
> The people on your calls should know that what they say goes to *the provider's host*.

While it's on:

- **The sidebar says so**, on every view: *Summaries: Claude* with a *cloud* pill, and *Summaries (Keep local)* for
  your own model beside it, if you have one. **Settings → Models** shows which is chosen.
- **Each summary says what wrote it,** in the meeting's Details: *Written by claude-opus-5-5 in the cloud (Claude)*, or *… on your own model
  server (local)*. So does each Ask answer.
- **Keep local:** a project's **⋯** menu → *Keep local*. Its meetings never go to the cloud model: their summaries,
  checks, Ask within the project, and the live agenda while recording one use your own model server only. Without one,
  they wait, and say *Local only: no local model connected*. The project shows a *local* badge. An Ask across projects
  leaves Keep-local meetings out, and says how many; ask within the project to include them. A recording follows the
  project it is filed under at each moment, so pick a Keep-local project in the Brief before you start: what was said
  while it had none may already have gone to the cloud.
- **Search by meaning** uses your local embedding model if you have one. Otherwise, with OpenAI, its embedding model
  indexes meetings outside Keep-local projects, your earlier ones too, one each health check; Anthropic has none, so
  search goes by words.
- **Cost:** you pay the provider. With the defaults, a recorded hour costs roughly $0.40 (OpenAI) to $0.70
  (Anthropic), most of it the live "so far" every 5 minutes; an hour-long file dropped in, about $0.07 to $0.13
  ([the estimate](design.md#what-a-cloud-model-costs)).

## Use your meetings from Claude and other AI apps

Ollo serves your meetings to AI apps over the [Model Context Protocol](https://modelcontextprotocol.io) (MCP), so you
can ask Claude Code, Claude Desktop, Cursor or another MCP app "what did we decide about pricing?" or "what do I still
owe Dana?". The app reads; it can't change anything.

**Read this first: the AI app's model reads everything the app fetches.** Ollo hands the meetings to the app on your
machine, and the app sends them to its model. Claude Code, Claude Desktop, ChatGPT and Cursor use cloud models, so a
meeting they fetch (its summary, its action items, transcript lines, your notes) leaves your machine and goes to
Anthropic, OpenAI or whichever provider the app uses, under that provider's terms. Ollo can't see or limit what
happens to it there. The app may also keep it in its own history (Claude Code keeps each session's transcript in
`~/.claude/projects`). A search returns excerpts from several meetings at once. Only an app that runs its model on
your machine or your own network keeps the meetings there. If that isn't what you want, don't connect an app.

### What it can read

| Tool | Gives | Takes |
|---|---|---|
| `search_meetings` | The meetings that match, best first: id, date, title, project, gist, and the passages that matched. A search for an issue or pull request (`owner/repo#238`, `repo#238`) puts the meetings that named it first | `query`; optional `project`, `limit` (up to 25), `offset` |
| `meetings_about` | The meetings that named a GitHub issue or pull request, newest first: id, date, title, project, gist, the lines around each mention (who said them, and when), and the decisions and action items from those moments | `ref`: `owner/repo#238`, `owner/repo` (anything in it), `repo#238`, or a GitHub link; optional `project`, `limit` (up to 25), `offset` |
| `get_meeting` | One meeting: summary, decisions, action items with owners and whether they're done, open questions, your notes; with `include_transcript`, its transcript a page at a time | `id` (or its first 8 characters); optional `include_transcript`, `transcript_offset`, `transcript_limit` (up to 1000 lines) |
| `list_action_items` | Open action items across meetings, by owner, like the Action items view | optional `only_mine`, `owner`, `project`, `include_done`, `limit` (up to 200), `offset` |
| `list_projects` | Your projects, how many meetings each has, and the last one's date | nothing |
| `recent_meetings` | The newest meetings: date, title, project, gist, tags, open action items | optional `project`, `include_archived`, `limit` (up to 50), `offset` |

It reads what the page shows: your speaker names and correction rules apply, the items you dismissed in Review are
left out, and discarded meetings are gone. Archived meetings are left out of the action items and the recent list.
Search goes by words, and also by meaning when you've set an embedding model; then your search words go to your
model server, as Ask's do.

`meetings_about` knows the issues and pull requests a meeting named once it is summarized: by the repositories your
connections know ([Issues and pull requests in a meeting](#issues-and-pull-requests-in-a-meeting)), and any written in
full (`owner/repo#238`) with no connection at all. A decision or action item counts as said about one when the
transcript turns it cites are within two turns of a mention. Meetings summarized before Ollo noted them name none until
they're summarized again. What's kept is in [Where your data lives](data.md#issues-and-pull-requests-a-meeting-names).

### The address and the key

| Setup | Address |
|---|---|
| Docker only | `http://127.0.0.1:5400/mcp` |
| The Mac app, on this Mac | `http://127.0.0.1:5410/mcp` (5410 is the default; Settings → General shows the port) |
| A server | `https://<hostname>.<tailnet>.ts.net/mcp`, from a device on your tailnet |

Every request needs your **user key**, in an `X-Api-Key` header. The sync key is refused. In the Mac app, the
default *Keep them in: Nowhere* makes new keys each time Ollo starts, so an AI app set up with today's key stops
working after a restart: choose *This Mac's Keychain* or *A command* in Settings → General to keep one key.

The AI app keeps the key in its own settings file, in plain text (Claude Code's is `~/.claude.json`), so anything
that can read that file can read your meetings while Ollo runs. Claude Code can get the key from your password
manager instead: see below.

### Claude Code

```bash
claude mcp add --transport http --scope user ollo http://127.0.0.1:5400/mcp --header "X-Api-Key: <your user key>"
```

Use your setup's address. `--scope user` makes it available in every project; leave it out for this folder only.
Then `/mcp` in Claude Code shows `ollo` as connected.

To keep the key out of `~/.claude.json`, give Claude Code a command that prints the header (`headersHelper`); it runs
the command each time it connects. Save this as `~/bin/ollo-mcp-header`, with your password manager's command, and
`chmod 700` it:

```sh
#!/bin/sh
# Prints the header Claude Code sends to Ollo. Never put the key itself in this file.
printf '{"X-Api-Key":"%s"}' "$(op read 'op://<vault>/Ollo user key/password')"
```

```bash
claude mcp add-json --scope user ollo \
  '{"type":"http","url":"http://127.0.0.1:5400/mcp","headersHelper":"$HOME/bin/ollo-mcp-header"}'
```

### Claude Desktop

Claude Desktop's own connectors (Settings → Connectors) are reached from Anthropic's servers, which can't reach an
address on your Mac. Use a local bridge instead: [mcp-remote](https://github.com/geelen/mcp-remote), a third-party
npm package that `npx` downloads and runs, so it needs Node.js. In **Settings → Developer → Edit Config**, add Ollo
to `claude_desktop_config.json`, then restart Claude Desktop:

```json
{
  "mcpServers": {
    "ollo": {
      "command": "npx",
      "args": ["-y", "mcp-remote", "http://127.0.0.1:5400/mcp", "--header", "X-Api-Key:${OLLO_KEY}"],
      "env": { "OLLO_KEY": "<your user key>" }
    }
  }
}
```

The key is then in that file, in plain text.

### Other MCP clients

Any MCP client that can send a header can reach Ollo, `meetings_about` included: an agent or a tracker's own sessions
can ask what your meetings said about an issue before asking you. Give it the address above and the `X-Api-Key`
header with your user key, from a command or your Keychain where the client allows it rather than in its files.
Everything above about the AI app's model applies to it too.

### Cursor and other apps

Any app that speaks MCP over HTTP ("Streamable HTTP") and can send a header works. For Cursor, in
`~/.cursor/mcp.json`:

```json
{
  "mcpServers": {
    "ollo": { "url": "http://127.0.0.1:5400/mcp", "headers": { "X-Api-Key": "<your user key>" } }
  }
}
```

In a browser, the page shows its own address and a Claude Code command to copy in **Settings → AI apps (MCP)**.
