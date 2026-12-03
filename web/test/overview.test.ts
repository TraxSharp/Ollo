import { test } from "node:test";
import assert from "node:assert/strict";
import { actionRows, decisionRows, filterActions, greeting, needKey, needs, newestFirst, startsIn, type MeetingLike, type NotesLike } from "../src/overview.ts";

const NOW = new Date("2026-03-10T09:00:00Z").getTime();
const day = 24 * 3600 * 1000;

const meeting = (sha: string, daysAgo: number, extra: Partial<MeetingLike> = {}): MeetingLike => ({
  sha256: sha,
  title: `Meeting ${sha}`,
  fileName: `${sha}.m4a`,
  state: "Summarized",
  archived: false,
  projectKey: "acme",
  recordedAt: new Date(NOW - daysAgo * day).toISOString(),
  announcedAt: new Date(NOW - daysAgo * day).toISOString(),
  speakerNames: [],
  ...extra,
});

const notes = (sha: string, extra: Partial<NotesLike> = {}): NotesLike => ({
  sha256: sha,
  decisions: [],
  decisionNotes: [],
  actionItems: [],
  toReview: 0,
  followUps: [],
  reversals: [],
  suggestedProject: null,
  ...extra,
});

test("the greeting follows the time of day", () => {
  assert.equal(greeting(new Date(2026, 2, 10, 8)), "Good morning");
  assert.equal(greeting(new Date(2026, 2, 10, 13)), "Good afternoon");
  assert.equal(greeting(new Date(2026, 2, 10, 21)), "Good evening");
});

test("Needs you: reviews, meetings to file and changed decisions, newest first, without archived, old or put-off ones", () => {
  const ms = [
    meeting("a", 1),
    meeting("b", 0, { projectKey: null }),
    meeting("c", 2),
    meeting("old", 30),
    meeting("archived", 0, { archived: true }),
  ];
  const ns = new Map<string, NotesLike>([
    ["a", notes("a", { toReview: 3 })],
    ["b", notes("b", { suggestedProject: { key: "acme", name: "Acme" } })],
    ["c", notes("c", { reversals: [{ decision: "Ship in May", earlier: "Ship in April", earlierSha256: "x", earlierTitle: "Planning", earlierDate: "2026-03-01" }] })],
    ["old", notes("old", { toReview: 2 })],
    ["archived", notes("archived", { toReview: 1 })],
  ]);
  const all = needs(ms, ns, NOW);
  assert.deepEqual(
    all.map((n) => [n.kind, n.meeting.sha256]),
    [
      ["file", "b"],
      ["review", "a"],
      ["changed", "c"],
    ],
  );
  const review = all.find((n) => n.kind === "review");
  assert.equal(review?.kind === "review" && review.count, 3);

  const later = needs(ms, ns, NOW, new Set([needKey(all[0]!), needKey(all[2]!)]));
  assert.deepEqual(
    later.map((n) => n.kind),
    ["review"],
  );
});

test("a filed meeting isn't offered for filing", () => {
  const ns = new Map([["a", notes("a", { suggestedProject: { key: "acme", name: "Acme" } })]]);
  assert.deepEqual(needs([meeting("a", 0)], ns, NOW), []);
});

test("action items across meetings, with what a later meeting said, and Mine, Everyone and Done", () => {
  const first = meeting("first", 3, { speakerNames: [{ label: "Speaker 2", name: "Dana" }] });
  const second = meeting("second", 1);
  const ns = new Map<string, NotesLike>([
    [
      "first",
      notes("first", {
        actionItems: [
          { owner: "You", task: "Send the deck", done: false, at: 12, maybe: false },
          { owner: "Speaker 2", task: "Book the room", done: false, at: null, maybe: true },
          { owner: "You", task: "Write the brief", done: true, at: null, maybe: false },
        ],
      }),
    ],
    [
      "second",
      notes("second", {
        actionItems: [{ owner: "You", task: "Call Lee", done: false, at: 5, maybe: false }],
        followUps: [{ fromSha256: "first", owner: "Dana", task: "book the room ", status: "Blocked", closed: false }],
      }),
    ],
  ]);
  const rows = actionRows([first, second], ns);
  assert.deepEqual(
    rows.map((r) => r.task),
    ["Call Lee", "Send the deck", "Book the room", "Write the brief"],
  );
  const room = rows.find((r) => r.task === "Book the room")!;
  assert.equal(room.who, "Dana");
  assert.equal(room.said?.status, "Blocked");
  assert.equal(room.said?.by.sha256, "second");
  assert.equal(rows.find((r) => r.task === "Send the deck")!.said, null);

  assert.deepEqual(
    filterActions(rows, "mine").map((r) => r.task),
    ["Call Lee", "Send the deck"],
  );
  assert.deepEqual(
    filterActions(rows, "everyone").map((r) => r.task),
    ["Call Lee", "Send the deck", "Book the room"],
  );
  assert.deepEqual(
    filterActions(rows, "done").map((r) => r.task),
    ["Write the brief"],
  );
});

test("decisions across meetings, each with the later meeting that changed it", () => {
  const first = meeting("first", 5);
  const second = meeting("second", 1);
  const ns = new Map<string, NotesLike>([
    [
      "first",
      notes("first", {
        decisions: ["Ship in April", "Keep the logo"],
        decisionNotes: [
          { text: "Ship in April", at: 30, maybe: false },
          { text: "Keep the logo", at: 60, maybe: true },
        ],
      }),
    ],
    [
      "second",
      notes("second", {
        decisions: ["Ship in May"],
        decisionNotes: [],
        reversals: [{ decision: "Ship in May", earlier: "ship in april", earlierSha256: "first", earlierTitle: "Meeting first", earlierDate: "2026-03-05" }],
      }),
    ],
  ]);
  const rows = decisionRows([first, second], ns);
  assert.deepEqual(
    rows.map((r) => [r.meeting.sha256, r.text, r.at]),
    [
      ["second", "Ship in May", null],
      ["first", "Ship in April", 30],
      ["first", "Keep the logo", 60],
    ],
  );
  assert.equal(rows[1]!.changedBy?.meeting.sha256, "second");
  assert.equal(rows[1]!.changedBy?.decision, "Ship in May");
  assert.equal(rows[2]!.changedBy, null);
  assert.equal(rows[2]!.maybe, true);
});

test("newest first, and when the next event starts", () => {
  assert.deepEqual(
    newestFirst([meeting("a", 3), meeting("b", 1), meeting("c", 2)]).map((m) => m.sha256),
    ["b", "c", "a"],
  );
  const now = new Date(NOW);
  const after = (min: number) => new Date(NOW + min * 60000);
  assert.equal(startsIn(after(4), now), "in 4 minutes");
  assert.equal(startsIn(after(1), now), "in a minute");
  assert.equal(startsIn(after(0), now), "now");
  assert.equal(startsIn(after(-5), now), "now");
  assert.equal(startsIn(after(60), now), "in an hour");
  assert.equal(startsIn(after(150), now), "in 3 hours");
});
