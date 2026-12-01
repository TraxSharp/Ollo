# Using Ollo

## Your first meeting

1. Press **Record**, say a few sentences, and watch the live transcript appear.
2. Press **Stop**. The recording uploads, is transcribed within a minute or two, and is summarized once your model
   answers.
3. Open `~/Ollo/notes` in [Obsidian](https://obsidian.md). Each meeting is a note: front matter for Obsidian's
   Bases, the summary, decisions, action items as checkboxes, your own notes, and the transcript. What you change
   there comes back to the app.

You can also drop audio or video files into `~/Ollo/inbox` (anything ffmpeg reads: `.m4a`, `.mp3`, `.wav`, `.mp4`,
`.mov`…), use **Import a file**, or drop a file anywhere on the page.

## While recording

- **Live transcript:** your words and the call's, a second or two behind.
- **Brief:** pick the meeting's project and see its open action items and recent decisions.
- **So far:** a three-line summary every few minutes.
- **Flagged moments:** when something is decided, someone takes on a task, or a question is left open, the moment is
  noted on the recording. Less certain ones are offered to note.
- **Note** (`n`) writes your own note at that second, such as a link. **Mute me** (`m`) leaves your voice out; your
  call app's own mute can't be seen from the browser, so mute here too.

## After the meeting

- **Meetings from your notes:** a note in your vault for a meeting this copy of Ollo doesn't have (recorded by
  another copy, or before a reinstall) brings the meeting back by itself: transcript, summary, decisions, action items
  and your notes, but not the audio. In the Mac app, **Settings → Notes & Sync → Import from Notes…** offers every note again.
- **Review:** once a meeting is summarized, a banner over the timeline offers its open questions, decisions and action
  items to **Keep** or **Dismiss** (`Y` / `N`, `U` to undo). Dismissed ones leave your notes, the Obsidian note, the
  brief before the project's next meeting and the follow-ups; the summary keeps them, so **Review** on the meeting
  brings them back.
- **Checked notes:** each decision and action item links to where it was said. Ones the transcript doesn't clearly back
  up are listed apart as "maybe".
- **Since last time:** open action items from the project's earlier meetings that this one talked about. One reported
  done is ticked in its own meeting.
- **Changes earlier decisions:** decisions that reverse one from an earlier meeting of the project.
- **Suggested filing:** a title, and the project the meeting probably belongs in. **Use** fills them in; you save.
- **Name the speakers:** **Name speakers** turns "Speaker 1" into a name everywhere, including the next summary.
- **Fix words:** select words in a transcript and **Fix a word**, or add rules in **Settings → Corrections**
  ("K 8 S" → "Kubernetes"). Summaries also suggest corrections there, to add or dismiss. Rules apply everywhere you
  read, past meetings included; the original transcript is kept.
- **Copy summary** and **Copy action items** put Markdown on the clipboard.
- **Ask** answers questions across your meetings ("What did we decide about pricing?") and links the meetings it used.
- **Action items** shows everything open across meetings, by owner; **Only mine** narrows it to yours.
- **Settings** has notifications for when a transcript or summary is ready, every setting the app runs with, and the
  setup checklist.

Press `?` for the keyboard cheatsheet: `/` search, `a` ask, `r` record or stop, `m` mute, `n` note, `j`/`k` next and
previous meeting, `1`–`5` the views, `Esc` close.

<table>
  <tr>
    <td width="50%"><img src="images/notes.png" alt="The Notes view: a card per meeting with its project, summary, decisions and action items, each item labelled with who owns it."></td>
    <td width="50%"><img src="images/actions.png" alt="The Action items view: every open item across meetings, grouped by who owns it, each linking back to its meeting."></td>
  </tr>
  <tr>
    <td><b>Notes</b>: every meeting's summary, decisions and action items at a glance.</td>
    <td><b>Action items</b>: everything still open, across meetings, grouped by owner.</td>
  </tr>
</table>

The screenshots show made-up meetings: the voices are macOS's text-to-speech, and the summaries come from a local model.
