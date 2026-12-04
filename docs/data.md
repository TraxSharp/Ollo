# Where your data lives

In the Docker-only setup:

| What | Where | For how long |
|---|---|---|
| A recording in progress | Your browser's storage (IndexedDB), in pieces | Until it's uploaded, then deleted |
| A file you dropped in `~/Ollo/inbox` | That folder | Until the app has it, then deleted (`OLLO_KEEP_RECORDINGS=1` keeps it in `~/Ollo/sent`) |
| The recording in the app | The `ollo_data` Docker volume | Until its transcript is written, then deleted (`OLLO_KEEP_AUDIO=true` keeps it, so the page can play it back) |
| Transcripts, summaries, search indexes, the database | `ollo_data` | Until you delete them |
| Notes | `~/Ollo/notes`, and `ollo_data` | Yours |
| A recording the app refused (too big, say) | `~/Ollo/refused` | Until you delete it: nothing clears that folder |
| The two keys | The `ollo_keys` and `ollo_synckey` volumes; the user key also in your browser's session storage for the page | Until you rotate them (the browser's copy until you close the tab) |
| A cloud model's API key, if you turn one on | The `ollo_keys` volume (`Ollo__Cloud__ApiKey`) | Until `ops/docker/local.sh --cloud-off` |

`ops/docker/local.sh` makes `~/Ollo`, its inbox and its notes folder readable by your user only, and the sync job
writes each note that way.

The app's only network route is to the model server on your Mac, which reads whole transcripts (below), and, if you
turn one on, to the cloud model's host ([below](#the-cloud-model-if-you-turn-one-on)). The sync
container has git off, so nothing is pushed anywhere from Docker; if you make `~/Ollo/notes` a git repository with a
remote yourself and push it, read [Your notes repo](#your-notes-repo) first. [SECURITY.md](../SECURITY.md) has the full
picture.

## Deleting everything

```bash
docker compose --profile local down
docker volume rm ollo_data ollo_keys ollo_synckey
rm -rf ~/Ollo
```

Then clear the site's data for 127.0.0.1:5400 in your browser. To make new keys instead, run
`bash ops/docker/local.sh --rotate-keys`.

## This Mac (the Mac app)

When the Mac app runs Ollo on this Mac, there is no Docker: the server, the speech tools and the sync job run as
your own user, with your user's network access. The server listens on `127.0.0.1` only.

| What | Where | For how long |
|---|---|---|
| Meetings: the database, transcripts, summaries, search indexes | `~/Library/Application Support/Ollo/data` | Until you delete them |
| A recording waiting to be transcribed | `intake/` in that folder | Until its transcript is written, then deleted. If transcription fails, the recording and its work files stay until you press **Retry** (which needs them) or **Discard** |
| Speech tools and models (about 600 MB, downloaded once you agree, and checked against the SHA-256 sums inside the app) | `~/Library/Application Support/Ollo/stt` | Until you uninstall, or *Re-download* in Settings → Storage |
| Logs (`app.log`, `server.log`, `sync.log`) | `~/Library/Logs/Ollo` | Until Settings → Storage → **Clear Logs**; each is started afresh past 10 MB, keeping one older copy. `sync.log` names recordings and meetings by the first 12 digits of their hash, never by file name or title |
| Inbox, notes | `~/Ollo/inbox`, `~/Ollo/notes`, readable by your user only | As above |
| A recording the app refused (too big, say) | `~/Ollo/refused` | Until you delete it: nothing clears that folder |
| The page's own storage: its session (the key, while the window is open), a recording in progress (IndexedDB `ollo-recorder`), caches | `~/Library/WebKit/net.traxsharp.ollo`, `~/Library/Caches/net.traxsharp.ollo`, `~/Library/HTTPStorages/net.traxsharp.ollo` | A recording until it's uploaded; the rest until you uninstall |
| The two keys | Your login Keychain (service "Ollo"), in memory only (new each launch), or wherever your key commands read them from, such as a password manager: Settings → General → *Keep them in* | Until you change them |
| The notes repo's access token, for an `https://` remote | Your login Keychain, through git's `osxkeychain` helper, for that repo only | Until you disconnect the repo or uninstall |
| A recording's calendar event, if Settings → Calendar is on: its title, times, calendar, place, series id, and the people invited (names and emails) | The page's storage (`~/Library/WebKit/net.traxsharp.ollo`), with the recording, then with its meeting | 30 days, or until you discard the meeting. Only the title reaches the server, as the meeting's title when it has none, and, while you record, the event's end time and title and the invited people's names (never their emails), kept in memory with the live agenda until the recording ends |

**Your calendar** is read on this Mac, with macOS's EventKit, only once you turn it on in Settings → Calendar: when
you record, when the live transcript's Brief opens, and every 15 seconds for the reminder to record if that is on.
Ollo keeps no copy of your calendars. What it keeps is the one event a recording was of, as above. Items you add to
Reminders go to Apple's Reminders, which syncs them as your Reminders account does. Uninstalling doesn't take back
macOS's permissions: `tccutil reset Calendar net.traxsharp.ollo` and `tccutil reset Reminders net.traxsharp.ollo` do.

**Deleting everything:** Settings → Storage → **Uninstall Ollo…**, with **Also delete my meetings** ticked, removes
the app, its data, speech tools, logs and settings, the page's WebKit storage and caches, Ollo's keys in your
Keychain (with the GitHub and Jira tokens it kept), and the notes repo's access token if Ollo saved it. Your notes and any keys in your password manager stay:
remove them with `rm -rf ~/Ollo`, and in your password manager.
Then clear the site data for `127.0.0.1` in any browser you opened Ollo in. [SECURITY.md](../SECURITY.md#this-mac-the-mac-app) has more.

### Spotlight and Time Machine

- **Spotlight:** the app keeps Spotlight out of its data folder (`~/Library/Application Support/Ollo/data`), so
  transcripts and summaries there aren't indexed. The notes vault, `~/Ollo/notes`, is indexed like any folder of
  yours, so its transcripts show up in Spotlight searches. To keep them out, add the folder in System Settings →
  Spotlight → Search Privacy.
- **Time Machine** backs up the data folder and the vault like everything else, so a meeting you discard stays in
  older backups until Time Machine deletes them. To leave Ollo out of backups:
  ```bash
  tmutil addexclusion ~/Library/Application\ Support/Ollo/data ~/Ollo
  ```
  In the Docker-only setup the meetings live in Docker's disk image, which Time Machine backs up unless you exclude it.

## What the model server sees

Everything Ollo asks a model goes to the one model server you set, on this Mac or your own network, unless you turn
on a cloud model: then the same requests for meetings outside Keep-local projects go to the cloud model instead
([below](#the-cloud-model-if-you-turn-one-on)). What it's sent:

| When | What |
|---|---|
| A summary | The whole transcript, in parts of up to 140,000 characters, with the names you gave the speakers; the meeting's title, date, your notes and your notes at moments in it; the tags you use, your corrections' spellings and your projects' names; and the meeting type's sections with what goes in each |
| The checks after a summary | The decisions and action items, with the transcript turns they cite; words the summary thinks were misheard, with their line; earlier decisions and open action items of the same project, with the stretches of this meeting most like them; for a meeting with no project, its title, gist and summary, and each active project's name with up to 5 of its meetings' titles and gists |
| Ask | Your question, and up to 8 meetings: their notes and the transcript lines that match |
| A live recording | The newest lines of the live transcript every 20 seconds, with the live agenda's checks: the questions raised so far, the Brief's open items, the meeting type's sections, and the project's recent decisions most like one just made; with a chat model (local or cloud; a trained decision model reads only the lines), the meeting so far, up to 1,600 characters: the latest "so far", the issues and pull requests named with what their sources say of them (kind, state, title, details, the question one waits on) and what the project's own last meeting about each decided and took on, the decisions, action items and questions on the agenda, without those you dismissed (and, for a question just asked, the cards' references and titles, to tell which one it is about), and what was known before anyone spoke: the calendar event's title and its attendees' names (never their addresses; the page sends them to Ollo's server, which holds them in memory with the recording), the project's open action items from earlier meetings, and up to 4 things waiting on you in the repositories the project's meetings named, with their cards; a "so far" of up to the last 60,000 characters every 5 minutes; and, when you press Catch me up, the lines of the stretch it covers |
| An embedding model, if you set one | Every transcript, with its decisions and action items, to index them (earlier meetings too, one at a time while the model is free); and what is searched for: Ask's question, the newest live lines (for recall), decisions and action items to compare, and the words of a search from an AI app (`search_meetings`) |

Ollo keeps none of this in its run history: the history records that a check or a summary ran, not what it read or
answered. What you keep or dismiss on the live agenda, send or ignore, or edit is not recorded for tuning or training
anything (older versions kept a keep or dismiss as a label; those go when Ollo starts). The live agenda itself
(what was found, the project and type you picked, the event's end) is in memory only, with the live session, and goes
when the session does (two quiet minutes after you stop, or a restart).

## Issues and pull requests a meeting names

When a meeting is summarized, Ollo notes the issues and pull requests it named, without a model: by the repositories
your connections know (Settings → Connections), and any written in full (`owner/repo#238`, or a GitHub link to one)
whether a connection is set up or not. It keeps them in the meeting's summary file (`summaries/<sha256>.json`, under
`references`): each as `owner/repo#number`, with every turn that named it (up to 8), its time, and the turn before,
the turn and the turn after, each cut to about 400 characters. Meetings in Keep-local projects are noted too: nothing
is looked up and nothing leaves your machine for this. The live agenda's cards read them too, on this Mac, to show
what earlier meetings said about an issue or pull request named again (another Keep-local project's meetings left
out). Otherwise only an AI app you connect reads them, through `meetings_about` and `search_meetings` ([Use your meetings from Claude and other AI apps](using.md#use-your-meetings-from-claude-and-other-ai-apps)),
and then its model reads those lines like any other part of a meeting it fetches. They go when the summary does
(discarding the meeting), and are written again when it's summarized again.

## The model server's own logs

The model server may keep its own copy of all of the above.

- **LM Studio** writes a log of the requests its server handles, request bodies included (so whole transcripts), in
  `~/.lmstudio/server-logs`, and keeps it until you delete it. Its documentation names no setting that stops this, so
  clear the folder now and then, and after you discard a meeting:
  ```bash
  rm -rf ~/.lmstudio/server-logs/*
  ```
  Look at LM Studio's Developer tab and its settings for a logging switch in your version, and check the folder after
  changing it. Uninstalling Ollo doesn't touch LM Studio's files.
- **Ollama** logs to `~/.ollama/logs/server.log` on a Mac, and to the system journal on Linux. By default those logs
  have the requests' sizes and timings, not their text; with `OLLAMA_DEBUG=1` set they can include what the model
  was sent, so leave it unset. `ollama run` keeps what you type in it in `~/.ollama/history`; Ollo's requests don't
  go there.
- **Any other server** (llama-server, vLLM, …): check what it logs. Request logging is often a flag.

## The cloud model, if you turn one on

Off by default. Turned on (the Mac app's Settings → AI Models, or `ops/docker/local.sh --cloud`), the requests in
[the table above](#what-the-model-server-sees) go to the provider you chose instead of your model server, for every
meeting outside a project marked **Keep local**, the same way (a long meeting in parts too), with one difference:
nothing of a Keep-local project goes with them. Its name and tags are left out of a summary's names and tags, its
meetings out of the filing suggestions and of an Ask across projects, and, when you move a recording out of it, its
Brief and memory out of the live agenda. With OpenAI's embedding model (or a custom provider's) and no local one,
meetings outside Keep-local projects are indexed by the provider too, earlier ones included, once each (Keep-local ones
are then found by their words only), and so are the searches above; a search from an AI app (`search_meetings`) stays
words-only, as it never goes to the cloud. With a local embedding model, all indexing stays on it. The audio is never
sent: speech recognition stays on your machine.

A recording goes where the project it is filed under at that moment says: the live checks of one with no project go to
the cloud model, and filing it under a Keep-local project keeps the rest local, not what went before. The health check
asks the provider for its model list every 5 minutes (every 30 seconds while it doesn't answer), with the key and
nothing else.

What the provider keeps, for how long, and whether it trains on it is up to its terms and your account's settings, not
Ollo. Read them before turning it on. Anthropic and OpenAI both keep API requests for a while for abuse monitoring,
and offer zero-data-retention agreements to some customers. Discarding a meeting in Ollo can't delete what a provider
already has.

Ollo keeps on your side only which model wrote a summary, and where (`cloud` or `local`, with the provider's name), in
the summary's file, so the page can say so. The API key never goes in a log or a file Ollo writes, apart from the key
file in Docker's `ollo_keys` volume.

A meeting of a Keep-local project never goes to the cloud model, and an Ask across projects leaves such meetings out.
Turning Keep local on for a project affects what is sent from then on, not what was sent before.

## Issue trackers you file to

When you file an action item or a decision (**File…**, then **Send**), Ollo sends it as you to the source you picked:
GitHub, with your token, Jira, with your API token, or a context server, signed in as you. It sends the item, its owner, the meeting's title
and day, and the lines it was said in (four at most, each cut at 500 characters, and none for a context server's way
that takes no quotes), never the rest of the transcript. Nothing is sent from a project kept local. What you file then
lives on GitHub, Jira or that server, under their own rules.

A live card for a Jira issue (`WID-238`) is looked up in Jira only, with the issue's key; GitHub and context servers
are never asked about it, nor Jira about anything else. Jira's API token comes from the Keychain (“Ollo Jira token”,
this Mac only) or a command you set, and is handed to Ollo's server on its stdin, never on a command line or in a log.

A context server's live sessions on an item are listed with its card. When you press **Join**, Ollo sends the
meeting's title and day; each **Send** sends what you wrote (or the option you picked) and which thread, section or
question it is for; **Leave**, or the recording ending, says so. Nothing else of the meeting goes to it, and nothing
from a project kept local.

Signed in to a context server, Ollo keeps its refresh token in `<DataRoot>/connections/servers/<host>.json`, readable by
your user only, until you sign out (Ollo then asks the server to revoke it, and deletes the file). The short-lived
access tokens stay in memory. Neither is ever logged.

Ollo keeps where each item went (the source, the issue or repository, the link and its title, and when), so it isn't
filed there twice: for a saved meeting, in the meeting's entry in the database (`filed`, beside its ticks and review),
until you discard the meeting; for a live item, in memory with the live agenda until the recording is dropped.

## AI apps you connect

If you connect an AI app (Claude Code, Claude Desktop, Cursor…) to Ollo's `/mcp`
([how](using.md#use-your-meetings-from-claude-and-other-ai-apps)), the app can read every meeting you haven't
discarded, a request at a time, with your user key. Nothing is connected until you set an app up.

- **The app's model reads what the app fetches.** With a cloud model, such as Claude or ChatGPT, that means the
  meetings it fetches leave your machine and go to the model's provider, under that provider's terms: summaries,
  decisions, action items, your notes, search excerpts, and transcript pages when it asks for them. Ollo can't see or
  limit what happens to them there. Only a model on your machine or your own network keeps them there.
- **The app may keep its own copy.** Claude Code, for one, keeps each session's transcript, tool answers included, in
  `~/.claude/projects` until you delete it.
- **The app keeps your user key,** usually in its settings file in plain text (Claude Code: `~/.claude.json`; Claude
  Desktop: `claude_desktop_config.json`). Anything that reads that file can read your meetings while Ollo runs.
  Remove the app's Ollo entry (`claude mcp remove ollo`) to disconnect it, and rotate the user key if the file may
  have been copied.
- **Ollo keeps nothing of it:** it doesn't log what an app asked for or was sent, and a tool call runs no train, so
  the run history has nothing of it either.
- **What it never reads:** items you dismissed in Review, and discarded meetings.

## Your notes repo

Connecting the vault to a git repository (Settings → Notes & Sync → **Connect a Repo…**, or a remote you add by hand)
copies your meetings to wherever that repository lives. Before you connect one:

- **Each note contains the meeting's full transcript,** with its summary, decisions, action items and your notes.
- **Anyone with access to the repository reads every meeting in it,** and every clone of it keeps them all.
- **Auto-sync is on once a repository is connected:** the sync job commits and pushes on its own once the vault has
  been quiet for 5 minutes. Turn it off with the switch on the page, and press **Sync** when you want to push.
- **A discarded meeting's note stays in the repository's history.** Discarding deletes the note from the vault and,
  on the next push, from the repository's current files, but every earlier commit still has it. Ollo never rewrites
  a repository's history for you.

### Purging a note from the repo's history

To remove a discarded meeting's note from the history too, by hand, with
[git filter-repo](https://github.com/newren/git-filter-repo):

1. Turn auto-sync off on the page, and press **Sync** once so everything is pushed.
2. Find every name the note had (a renamed note, and any conflict copy, had others). `<sha>` is the meeting's hash,
   the `meeting:` line in its front matter:
   ```bash
   git -C ~/Ollo/notes log --all --format= --name-only -S '<sha>' | sort -u
   ```
3. In a fresh clone (filter-repo refuses to work elsewhere), remove those files from every commit, then force-push:
   ```bash
   git clone <your repo's address> /tmp/notes-purge && cd /tmp/notes-purge
   git filter-repo --invert-paths --path 'Meetings/<the note>.md' --path 'Meetings/<its other name>.md'
   git remote add origin <your repo's address>
   git push --force --all origin && git push --force --tags origin
   ```
4. **Every other clone still has the old history,** your own `~/Ollo/notes` included, and pushes it back on its next
   sync. Replace each one with a fresh clone: move the old folder away, clone the repository in its place, and delete
   the old folder once the new one works. Ask everyone else with a clone to do the same.
5. Your git host may keep copies of its own (cached views, pull requests, forks). On GitHub, ask GitHub Support to
   remove cached views and references; elsewhere, see your host's documentation.
