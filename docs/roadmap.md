# Roadmap: a better harness around a meeting

Recorded 2026-12-03. What makes Ollo better at understanding a meeting and connecting it to the work around it, in
the order to build it. Each item says what exists today, what to add, and what must not change. Ollo's rules hold
throughout: the transcript never leaves the Mac, Keep-local projects send nothing, and nothing is sent or filed
until the person presses something.

**Not on this roadmap, by decision:** learning from the person's clicks (kept or dismissed items, sent or ignored
suggestions, edited filings) to tune thresholds or train anything. Ollo does not record that behaviour for learning.

## 1. A running memory of the meeting

**Today:** each live tick's checks (`src/Ollo/Live/Agenda/LiveChecks.cs`) read only `LiveWindow`: the newest lines
and a few before them. They don't see the agenda so far or what the context cards say.

**Add:** a short, structured memory of the meeting, kept by the live session and handed to every check as part of
its state: the topics so far, the references in play with each card's key facts (state, failing checks, the last
decision a source recorded), the decisions and action items so far, and the open questions. Bounded in size; the
newest and most-referenced first. It lives with the recording, like the agenda.

**Why first:** every existing check (decisions, owners, questions, "what the room settled") gets better at once, and
the facts are already on the cards.

**Built (2026-12-03):** `MeetingMemory`, written from the agenda each tick (no model), up to 1,600 characters, given to
the Tag, Question, Settle, Section and Owner checks when they go to a chat model (a trained decision model reads only
the lines it was trained on). A merged request writes it once, beside the states.

## 2. Knowing who is talking, with voice data protected

**Today:** live speech is labelled by side ("You" for the microphone, "Call" for system audio). After the meeting,
speaker diarization (sherpa-onnx, `SpeechTools`) splits the call side into Speaker 1, 2, … for that recording only.

**Add:**
- Name the speakers: match the meeting's speakers to the calendar event's attendees, and attendees to the logins
  sources know (a GitHub login, a context server's `/me`). Action items get real owners; the brief can say who in the
  room is waiting on what.
- Remember voices across meetings, so a person is recognised without naming them each time.

**Voice data is biometric data, and most of it belongs to other people.** Requirements:
- **Consent first.** Remembering a voice (a voice embedding kept beyond one recording) needs that person's consent;
  in some places it is the law (Illinois' BIPA, the GDPR's special categories, Texas, Washington). Without it,
  speakers are named per meeting only, by the person picking names from the attendees, and nothing about the voice
  is kept. The person's own voice ("You") can be remembered on their own say-so.
- **Encrypted at rest, readable by nobody else.** Voice embeddings are stored only encrypted (AES-GCM, a random key),
  and that key lives in the macOS Keychain: `kSecAttrAccessibleWhenUnlockedThisDeviceOnly`, not synchronizable (never
  in iCloud Keychain), with an access control list naming only the signed Ollo app; preferably wrapped by a Secure
  Enclave key that can't be exported. Without the key the file is noise. The server process gets embeddings only from
  the Mac app over the existing local handover, in memory, never on disk in the clear.
- **Never leaves the Mac.** Not synced to the vault, not in exports, not in Ask, not over MCP or to any AI app or
  context server, not in logs or the run log. A server (Docker) install without a Keychain doesn't offer remembered
  voices at all.
- **Deletable.** Forget one person (their embedding and every link from it), or all of them; forgetting removes the
  Keychain key too when nothing is left. Shown in Settings with who is remembered and since when.
- Document it in `docs/data.md` and `SECURITY.md` before shipping.

**Design:** [speakers.md](speakers.md), written before any code. **Built (2026-12-03), stage 1 only:** **Name
speakers** suggests an attendee for a speaker who introduced themselves ("I'm Kim") or was handed the floor twice right
before speaking ("Kim, go ahead"), in the page, from the words alone; nothing about a voice is used or kept. Not yet:
names mapped to logins, and stage 2 (remembered voices), which waits for a Developer ID build and the design's open
questions.

## 3. Prepared before the meeting

**Today:** the brief (what waits on you in GitHub and context servers) is shown on Home and at the top of the live
agenda, but the model never sees it.

**Add:** at Record, load the calendar event's agenda and attendees, the brief's items for the meeting's
repositories, and those items' cards into the meeting's memory (item 1), so the checks start knowing what the meeting
is probably about.

**Built (2026-12-03):** the page sends the event's title and attendees' names (`event` in the agenda settings); the
meeting's memory adds them, the project's open action items, and up to 4 things waiting on you in the repositories
the project's earlier meetings named, each with its card. The event's own notes are left out, by decision: they can hold call
links and passcodes.

## 4. Recognising references from what people mean

**Today:** `ContextSpotter` matches patterns: "PR 238 in Widgets", "issue two thirty", aliases.

**Add:** match what was said against the titles of the open issues and pull requests Ollo already knows (the brief,
each source's lists), so "the zip code bug" or "Kim's sign-up PR" becomes a suggested card the person confirms. Local
only: the titles are fetched as today; the matching runs on the Mac.

**Built (2026-12-03):** `ContextByMeaning` matches the newest lines against the titles of what waits on you, by words
(most of a title's distinctive words, or the person it's about with a kind word and part of the title); a match is a
`Suggested` card, looked up only when confirmed, and confirmed by itself if its number is said after all. Not yet:
each source's own lists of open issues (sources have no such call today), and matching by meaning with a local
embedding model.

## 5. The past, live

**Today:** a summarized meeting keeps the references it named (`MeetingSummary.References`), and `meetings_about`
answers other apps over MCP.

**Add:** when a card appears, show what earlier meetings said about it: "Last discussed Nov 26: decided session; Sam
took the test", linked to that meeting. Same data, read locally. A quick win.

**Built (2026-12-03):** `LivePast` reads every summarized meeting's references once a recording (as `meetings_about`
does, through the shared `MentionNear`), and each card shows up to three earlier meetings. Another Keep-local
project's meetings are left out; the recording's own project's last one also goes into the meeting's memory (item 1).
A Keep-local recording now spots references too, without asking any source, for cards that show only their past.

## 6. Answering questions in the moment

**Today:** lookup only: a reference is spotted and its card is read.

**Add:** when someone asks something a source can answer ("did that fix pass CI?", "who's reviewing it?"), the model
picks a read-only tool on a source (GitHub's API, a context server) and the answer appears on the card. Read-only
tools only; only references and the question's subject go out, never the transcript; Keep-local projects never.

**Built (2026-12-03):** a second-round check (`Answer`) for each question just found while cards are up: the model
picks the card (of the 3 newest) and the aspect (checks, review, state, assignee); the card is read again from every
source (the one read-only tool: the item itself) and what they say about that aspect shows on it (`ContextReply`).
Not yet: tools beyond the item (a check run's log, a file), which need the protocol to offer them.

## 7. Live sessions on a context server

Some trackers run working sessions on an issue that several people take part in: a design interview, a review, a
spec being written. A meeting about that issue should be able to take part.

**Add to the context server protocol** (`docs/context-servers.md`), as an optional feature `sessions`:
- List the live sessions on an item: what kind (the server's words), who is in it, what it waits on.
- Join a session as the meeting: settled outcomes from the room (a decision, an answer, an open question) go to it as
  contributions, each one confirmed by the person, never the transcript.
- **Review sessions:** a pull request's open review threads on its card; feedback the room settles goes back as a
  review comment (a filing offer whose target is the thread).
- **Spec sessions:** decisions and open questions go into the spec's sections as they're settled (filing offers whose
  target is a section).
Generic wire shapes only; the server maps its own sessions onto them, as it does for questions today.

**Built (2026-12-03):** the `sessions` feature in [context-servers.md](context-servers.md) (`interview`, `review`,
`spec` shapes; `thread`, `section` and `question` targets) and Ollo's side: a card lists its item's sessions; **Join**
sends the meeting's title and date and reads what it may contribute to; each open thread, section or question has its
own Send (a decision, an answer with the question's own options, an open question or a comment, in the person's words);
**Leave**, or the recording ending, leaves. A Keep-local recording never lists or joins one. Not yet: a suggestion of
what the room settled for a session's targets (the `Settle` check does that for an item's question today).

## 8. More built-in sources

GitHub is built in because its API is public. Others with public APIs get built-in adapters the same way, starting
with **Jira**: issue keys (`WID-238`, said "WID two thirty eight") alongside `owner/repo#n` in `ContextRef` and the
spotter; status, assignee, sprint and links on the card; action items as issues and decisions as comments; a brief
from "assigned to me" and "waiting on me"; sign-in by Atlassian OAuth or an API token from a key source. Linear the
same way after.

**Built (2026-12-03):** Jira Cloud with an API token (`JiraSource`, Settings → Connections → Jira): its projects are
named as `jira/KEY`, an issue as `WID-238` (said "wid two thirty eight", or by the project's name with a kind word,
"widgets ticket 238"); a card with summary, status, type, assignee, priority, sprint (the usual `customfield_10020`)
and links; a brief of the open issues assigned to you; a new task or a comment when filing. GitHub and context servers
are never asked about a Jira key, nor Jira about anything else. Not yet: Atlassian OAuth (it needs a registered app
and its secret, which a local app can't keep), "waiting on me" beyond assignment, Jira Server/Data Center, the
`meetings_about` tool for Jira keys, and Linear.

## 9. The protocol over GraphQL

Version 2 of the context server protocol is a GraphQL schema Ollo owns,
[ollo-context.graphql](ollo-context.graphql): the same features as version 1, plus what the person may do next
(`actions`, worked out by the server), an idempotency key on every request that changes something, and a push when a
joined session changes (with a re-read every 60 seconds when there's no socket). Version 1 (REST) stays for servers
that speak only REST; both sit behind the same source interfaces. The design, Ollo's session machines and the order of
the work are in [context-servers-graphql.md](context-servers-graphql.md). Today's features (items, questions, the brief,
filing) are built on it, on Trax 1.74; live sessions, their push and the session machines are next.

## Order

1 and 5 first (cheap; every feature gets smarter), then 3 and 4, then 2 (most valuable, most work, and the consent
and encryption design comes before any code), then 6, 7 and 8; 9's live sessions next.
