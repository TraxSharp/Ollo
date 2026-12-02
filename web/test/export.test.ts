import { test } from "node:test";
import assert from "node:assert/strict";
import { escapeHtml, markdownHtml, noteHtml, noteMarkdown, listHtml, type Note } from "../src/richText.ts";
import { actionsHtml, actionsMarkdown, summaryHtml, summaryMarkdown, meetingNote, turnsOf } from "../src/copy.ts";
import { srtTime, toSrt, toText, toVtt, vttTime } from "../src/transcriptFiles.ts";
import { crc32, zipStored } from "../src/zip.ts";
import { bodyXml, docxBytes, escapeXml } from "../src/docx.ts";
import { followUpBody, followUpSubject, mailtoFor, MAILTO_LIMIT } from "../src/followUp.ts";
import { meetingLink, takesSeveral, taskNotes, taskPaper, taskUrl, type Task } from "../src/taskApps.ts";
import type { Meeting } from "../src/format.ts";
import type { SummaryResult, TranscriptResult } from "../src/trax/index.g.ts";

const meeting = {
  sha256: "a".repeat(64),
  fileName: "rec.webm",
  state: "Summarized",
  audioSeconds: 600,
  speakers: 2,
  gist: null,
  announcedAt: "2026-03-04T10:00:00Z",
  updatedAt: "2026-03-04T11:00:00Z",
  recordedAt: "2026-03-04T10:00:00Z",
  title: "Pricing <sync> & plans",
  projectKey: null,
  tags: [],
  notes: "Ask Sam about <b>Q3</b>\nand the budget",
  archived: false,
  done: ["Send the deck"],
  speakerNames: [{ label: "Speaker 1", name: "Dana" }],
  marks: [{ at: 65, text: "https://example.com/a?b=1&c=2" }],
} as unknown as Meeting;

const summary = {
  ready: true,
  gist: "We chose the <cheaper> plan.",
  summary: "We talked **pricing**.\n\n- one\n- two & three",
  decisions: ["Go with plan B"],
  decisionNotes: [],
  actionItems: [
    { owner: "Speaker 1", task: "Send the deck", at: 30, maybe: false },
    { owner: "You", task: "Book <room>", at: null, maybe: false },
  ],
  questions: ["Who signs?"],
} as unknown as NonNullable<SummaryResult>;

// ---- rich text ----

test("escapes everything that goes into HTML", () => {
  assert.equal(escapeHtml(`<a href="x" onclick='y'>&</a>`), "&lt;a href=&quot;x&quot; onclick=&#39;y&#39;&gt;&amp;&lt;/a&gt;");
  const html = summaryHtml(meeting, summary);
  assert.ok(!/<(?!\/?(h2|h3|h4|p|em|strong|ul|li|blockquote|br)>)/.test(html), html);
  assert.match(html, /<h2>Pricing &lt;sync&gt; &amp; plans<\/h2>/);
  assert.match(html, /<blockquote>We chose the &lt;cheaper&gt; plan.<\/blockquote>/);
  assert.match(html, /<li>☐ <strong>You<\/strong>: Book &lt;room&gt;<\/li>/);
  assert.match(html, /https:\/\/example.com\/a\?b=1&amp;c=2/);
});

test("rich text keeps the summary's headings, lists, bold and ticked boxes", () => {
  assert.equal(markdownHtml("Hi **there**\n\n# Next\n- a\n- b"), "<p>Hi <strong>there</strong></p><h4>Next</h4><ul><li>a</li><li>b</li></ul>");
  const html = summaryHtml(meeting, summary);
  assert.match(html, /<h3>Decisions<\/h3><ul><li>Go with plan B<\/li><\/ul>/);
  assert.match(html, /<li>☑ <strong>Dana<\/strong>: Send the deck<\/li>/);
  assert.match(html, /<h3>Open questions<\/h3>/);
  assert.equal(actionsHtml(meeting, summary), "<ul><li>☑ <strong>Dana</strong>: Send the deck</li><li>☐ <strong>You</strong>: Book &lt;room&gt;</li></ul>");
  assert.equal(listHtml([]), "<ul></ul>");
});

test("plain text stays the Markdown it was", () => {
  const md = summaryMarkdown(meeting, summary);
  const lines = md.split("\n");
  assert.equal(lines[0], "## Pricing <sync> & plans");
  assert.match(lines[1], /^_.+_$/);
  assert.equal(
    md.slice(md.indexOf("\n> ") + 1),
    [
      "> We chose the <cheaper> plan.",
      "",
      "We talked **pricing**.\n\n- one\n- two & three",
      "",
      "### Decisions\n- Go with plan B",
      "",
      "### Action items\n- [x] **Dana**: Send the deck\n- [ ] **You**: Book <room>",
      "",
      "### Open questions\n- Who signs?",
      "",
      "### My notes during the meeting\n- 1:05 https://example.com/a?b=1&c=2",
      "",
    ].join("\n"),
  );
  assert.equal(actionsMarkdown(meeting, summary), "- [x] **Dana**: Send the deck\n- [ ] **You**: Book <room>");
});

test("leaves out sections with nothing in them", () => {
  const note: Note = [
    { kind: "gist", text: " " },
    { kind: "list", heading: "Decisions", items: [] },
    { kind: "text", heading: "My notes", text: "kept" },
  ];
  assert.equal(noteMarkdown(note), "### My notes\nkept\n");
  assert.equal(noteHtml(note), "<h3>My notes</h3><p>kept</p>");
});

// ---- the transcript ----

const transcript = {
  ready: true,
  lines: [
    { start: 1.2, end: 3.5, speaker: "Speaker 1", text: "Hello <all>" },
    { start: 3.5, end: 5, speaker: "Speaker 1", text: "and welcome." },
    { start: 3725.0049, end: 3726.5, speaker: "Speaker 2", text: "So --> next" },
    { start: 3727, end: 3727, speaker: "Speaker 2", text: "  " },
  ],
} as unknown as NonNullable<TranscriptResult>;

const cues = transcript.lines.map((l) => ({ ...l, speaker: l.speaker === "Speaker 1" ? "Dana" : l.speaker }));

test("times subtitles as SubRip and WebVTT want them", () => {
  assert.equal(srtTime(0), "00:00:00,000");
  assert.equal(srtTime(3725.0049), "01:02:05,005");
  assert.equal(vttTime(59.9996), "00:01:00.000");
  assert.equal(vttTime(-2), "00:00:00.000");
  assert.equal(srtTime(36000 + 0.25), "10:00:00,250");
});

test("writes .srt cues numbered from 1, a speaker on each, blank cues left out", () => {
  assert.equal(
    toSrt(cues),
    "1\n00:00:01,200 --> 00:00:03,500\nDana: Hello <all>\n\n2\n00:00:03,500 --> 00:00:05,000\nDana: and welcome.\n\n3\n01:02:05,005 --> 01:02:06,500\nSpeaker 2: So --> next\n",
  );
});

test("writes .vtt with voices, escaping what WebVTT can't hold", () => {
  const vtt = toVtt(cues);
  assert.ok(vtt.startsWith("WEBVTT\n\n00:00:01.200 --> 00:00:03.500\n<v Dana>Hello &lt;all&gt;\n"));
  assert.match(vtt, /<v Speaker 2>So --&gt; next\n$/);
  assert.equal(vtt.match(/-->/g)?.length, 3);
});

test("a cue with no length still lasts a moment", () => {
  assert.match(toSrt([{ start: 4, end: 4, speaker: "A", text: "hm" }]), /00:00:04,000 --> 00:00:04,500/);
});

test("the transcript as text joins a speaker's lines into one turn, by the name you gave", () => {
  const turns = turnsOf(meeting, transcript);
  assert.deepEqual(turns, [
    { speaker: "Dana", at: "0:01", text: "Hello <all> and welcome." },
    { speaker: "Speaker 2", at: "1:02:05", text: "So --> next" },
  ]);
  assert.equal(toText("T", "W", turns), "T\nW\n\nDana [0:01]\nHello <all> and welcome.\n\nSpeaker 2 [1:02:05]\nSo --> next\n");
});

// ---- the Word document ----

test("computes zip's CRC-32", () => {
  const enc = new TextEncoder();
  assert.equal(crc32(enc.encode("123456789")), 0xcbf43926);
  assert.equal(crc32(new Uint8Array()), 0);
  assert.equal(crc32(enc.encode("The quick brown fox jumps over the lazy dog")), 0x414fa339);
});

type Entry = { name: string; data: Uint8Array; crc: number };

/** Reads a zip the way an unzipper does: from the end record, through the central directory, to each local header. */
function unzip(bytes: Uint8Array): Entry[] {
  const v = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const end = bytes.length - 22;
  assert.equal(v.getUint32(end, true), 0x06054b50, "end of central directory");
  const count = v.getUint16(end + 10, true);
  const size = v.getUint32(end + 12, true);
  let at = v.getUint32(end + 16, true);
  assert.equal(at + size, end, "the directory ends where the end record starts");
  const out: Entry[] = [];
  for (let i = 0; i < count; i++) {
    assert.equal(v.getUint32(at, true), 0x02014b50, "central header");
    const crc = v.getUint32(at + 16, true);
    const length = v.getUint32(at + 24, true);
    const nameLength = v.getUint16(at + 28, true);
    const local = v.getUint32(at + 42, true);
    const name = new TextDecoder().decode(bytes.subarray(at + 46, at + 46 + nameLength));
    assert.equal(v.getUint32(local, true), 0x04034b50, "local header");
    assert.equal(v.getUint16(local + 8, true), 0, "stored");
    assert.equal(v.getUint32(local + 14, true), crc, "the local header's CRC");
    const start = local + 30 + v.getUint16(local + 26, true) + v.getUint16(local + 28, true);
    out.push({ name, crc, data: bytes.subarray(start, start + length) });
    at += 46 + nameLength;
  }
  return out;
}

test("a zip of stored entries reads back, each entry's CRC right", () => {
  const enc = new TextEncoder();
  const zip = zipStored([
    { name: "a.txt", data: enc.encode("hello") },
    { name: "dir/ü.txt", data: enc.encode("wörld") },
    { name: "empty", data: new Uint8Array() },
  ]);
  const entries = unzip(zip);
  assert.deepEqual(
    entries.map((e) => [e.name, new TextDecoder().decode(e.data)]),
    [
      ["a.txt", "hello"],
      ["dir/ü.txt", "wörld"],
      ["empty", ""],
    ],
  );
  for (const e of entries) assert.equal(crc32(e.data), e.crc);
});

test("the .docx holds a Word package, with the meeting's text escaped", () => {
  const note = meetingNote(meeting, summary, transcript);
  const entries = unzip(docxBytes("Pricing <sync> & plans", note));
  assert.equal(entries[0].name, "[Content_Types].xml");
  const names = entries.map((e) => e.name);
  for (const part of ["_rels/.rels", "word/document.xml", "word/_rels/document.xml.rels", "word/styles.xml", "word/numbering.xml", "docProps/core.xml"])
    assert.ok(names.includes(part), part);
  for (const e of entries) assert.equal(crc32(e.data), e.crc, e.name);
  const doc = new TextDecoder().decode(entries.find((e) => e.name === "word/document.xml")!.data);
  assert.match(doc, /Pricing &lt;sync&gt; &amp; plans/);
  assert.match(doc, /Book &lt;room&gt;/);
  assert.match(doc, /☑ /);
  assert.match(doc, /<w:t xml:space="preserve">Dana<\/w:t>/);
  assert.match(doc, /Hello &lt;all&gt; and welcome\./);
  assert.match(doc, /Ask Sam about &lt;b&gt;Q3&lt;\/b&gt;/);
  assert.ok(!doc.includes("<all>") && !doc.includes("<room>"));
  for (const heading of ["Decisions", "Action items", "Open questions", "My notes", "Transcript"]) assert.match(doc, new RegExp(`Heading2"/></w:pPr><w:r><w:t xml:space="preserve">${heading}<`));
});

test("XML gets no control characters it can't hold", () => {
  assert.equal(escapeXml("a\u0001b\u000Bc\td\ne & \"f\""), "abc\td\ne &amp; &quot;f&quot;");
  assert.equal(escapeXml("x\uD800y"), "xy");
  assert.equal(escapeXml("😀"), "😀");
  assert.match(bodyXml([{ kind: "markdown", text: "**bold** text\n- item" }]), /<w:b\/><\/w:rPr><w:t xml:space="preserve">bold<\/w:t>.*numId w:val="1"/);
});

// ---- the follow-up email ----

const followUp = {
  title: "Pricing sync",
  gist: "We chose plan B.",
  decisions: ["Go with plan B"],
  actions: [
    { owner: "Dana", task: "Send the deck", done: true },
    { owner: "You", task: "Book a room", done: false },
  ],
  questions: ["Who signs?"],
};

test("drafts the follow-up from the notes, without the transcript", () => {
  assert.equal(followUpSubject("  Pricing\n sync "), "Notes: Pricing sync");
  assert.equal(
    followUpBody(followUp),
    "Hi all,\n\nHere are my notes from Pricing sync.\n\nWe chose plan B.\n\nDecisions:\n- Go with plan B\n\nAction items:\n- Dana: Send the deck (done)\n- You: Book a room\n\nOpen questions:\n- Who signs?\n",
  );
  assert.ok(!followUpBody({ ...followUp, decisions: [], questions: [] }).includes("Decisions"));
});

test("puts the body in the mailto link while it fits, and only the subject past that", () => {
  const short = mailtoFor("Notes: A & B", "line one\nline two");
  assert.equal(short.bodyFits, true);
  assert.equal(short.url, "mailto:?subject=Notes%3A%20A%20%26%20B&body=line%20one%0D%0Aline%20two");
  const long = mailtoFor("Notes: X", "word ".repeat(1000));
  assert.equal(long.bodyFits, false);
  assert.equal(long.url, "mailto:?subject=Notes%3A%20X");
  assert.ok(MAILTO_LIMIT <= 1800);
  // Right at the limit, and one past it.
  const base = "mailto:?subject=S&body=".length;
  assert.equal(mailtoFor("S", "a".repeat(MAILTO_LIMIT - base)).bodyFits, true);
  assert.equal(mailtoFor("S", "a".repeat(MAILTO_LIMIT - base + 1)).bodyFits, false);
});

// ---- task apps ----

const task: Task = { title: "Send the deck & notes", owner: "Dana", meeting: "Pricing sync, Mar 4", link: meetingLink("http://127.0.0.1:5400", "ab".repeat(32)) };

test("a task's notes say who owns it and link back to the meeting", () => {
  assert.equal(task.link, `http://127.0.0.1:5400/?meeting=${"ab".repeat(32)}`);
  assert.equal(taskNotes(task), `Owner: Dana\nFrom: Pricing sync, Mar 4\n${task.link}`);
});

test("builds each app's add link with its own parameters", () => {
  const notes = encodeURIComponent(taskNotes(task));
  assert.equal(taskUrl("things", [task]), `things:///add?title=Send%20the%20deck%20%26%20notes&notes=${notes}`);
  assert.equal(taskUrl("omnifocus", [task]), `omnifocus:///add?name=Send%20the%20deck%20%26%20notes&note=${notes}`);
  assert.equal(taskUrl("todoist", [task]), `todoist://openquickadd?content=Send%20the%20deck%20%26%20notes&description=${notes}`);
  assert.equal(taskUrl("reminders", [task]), null);
  assert.equal(taskUrl("none", [task]), null);
  assert.equal(taskUrl("things", []), null);
});

test("sends several tasks in one link where the app takes them", () => {
  const two = [task, { ...task, title: "Book a room", owner: "You" }];
  const things = taskUrl("things", two)!;
  assert.ok(things.startsWith("things:///json?data="));
  const data = JSON.parse(decodeURIComponent(things.slice("things:///json?data=".length)));
  assert.deepEqual(data[1], { type: "to-do", attributes: { title: "Book a room", notes: taskNotes(two[1]) } });
  const of = taskUrl("omnifocus", two)!;
  assert.ok(of.startsWith("omnifocus:///paste?target=inbox&content="));
  assert.equal(decodeURIComponent(of.split("content=")[1]), taskPaper(two));
  assert.equal(taskPaper([task]), `- Send the deck & notes\n\tOwner: Dana\n\tFrom: Pricing sync, Mar 4\n\t${task.link}`);
  assert.equal(taskUrl("todoist", two), null);
  assert.equal(takesSeveral("todoist"), false);
  assert.equal(takesSeveral("things"), true);
});
