import { test } from "node:test";
import assert from "node:assert/strict";
import {
  actionLead,
  AGENDA_KEY,
  agendaOrder,
  catchUpFrom,
  clock,
  moveFocus,
  readAgendaPrefs,
  statusWord,
  TALK_NOTES_KEY,
  talkLine,
  writeAgendaPref,
  type AgendaItem,
  type LiveAgendaView,
} from "../src/recorder/agenda.ts";

function store(): Pick<Storage, "getItem" | "setItem"> {
  const kept = new Map<string, string>();
  return { getItem: (k) => kept.get(k) ?? null, setItem: (k, v) => void kept.set(k, v) };
}

const item = (id: string, kind: AgendaItem["kind"], status = "Open"): AgendaItem => ({
  id,
  kind,
  text: id,
  at: 1,
  status,
  statusAt: null,
  probability: 0.9,
  kept: false,
});

const empty: LiveAgendaView = {
  on: true,
  talkNotes: true,
  wrapUp: false,
  questions: [],
  brief: [],
  actions: [],
  decisions: [],
  sections: [],
  recalls: [],
  context: [],
  notDiscussed: [],
};

test("the live agenda and talk notes are on until turned off, per browser", () => {
  const s = store();
  assert.deepEqual(readAgendaPrefs(s), { on: true, talkNotes: true });
  writeAgendaPref(s, AGENDA_KEY, false);
  assert.deepEqual(readAgendaPrefs(s), { on: false, talkNotes: true });
  writeAgendaPref(s, TALK_NOTES_KEY, false);
  writeAgendaPref(s, AGENDA_KEY, true);
  assert.deepEqual(readAgendaPrefs(s), { on: true, talkNotes: false });
  assert.deepEqual(readAgendaPrefs(null), { on: true, talkNotes: true });
});

test("storage that throws leaves both on", () => {
  const broken = { getItem: () => { throw new Error("blocked"); }, setItem: () => { throw new Error("blocked"); } };
  assert.deepEqual(readAgendaPrefs(broken), { on: true, talkNotes: true });
  assert.doesNotThrow(() => writeAgendaPref(broken, AGENDA_KEY, false));
});

test("catch me up covers the last minutes, never before the start", () => {
  assert.equal(catchUpFrom("5", 1000), 700);
  assert.equal(catchUpFrom("10", 1000), 400);
  assert.equal(catchUpFrom("10", 100), 0);
  assert.equal(catchUpFrom("start", 1000), 0);
});

test("talk time reads as shares, and nothing before anyone spoke", () => {
  assert.equal(talkLine({ you: 62, call: 38, youShare: 0.62, callShare: 0.38 }), "You 62% · Call 38%");
  assert.equal(talkLine({ you: 0, call: 0, youShare: 0, callShare: 0 }), null);
  assert.equal(talkLine(null), null);
});

test("a task says who took it on", () => {
  assert.equal(actionLead("You"), "You took on");
  assert.equal(actionLead("SomeoneElse"), "Someone else took on");
  assert.equal(actionLead("Unclear"), "Taken on");
  assert.equal(actionLead("Pending"), "Taken on");
});

test("statuses worth saying have a word", () => {
  assert.equal(statusWord("Answered"), "answered");
  assert.equal(statusWord("Done"), "done");
  assert.equal(statusWord("Open"), null);
  assert.equal(statusWord("Found"), null);
});

test("the keyboard goes through every item once, not discussed ones last", () => {
  const q = item("q1", "question");
  const b = item("b2", "brief");
  const agenda = { ...empty, questions: [q], brief: [b], recalls: [item("r3", "recall", "Found")], notDiscussed: [b, q, item("b4", "brief")] };
  assert.deepEqual(agendaOrder(agenda).map((i) => i.id), ["r3", "q1", "b2", "b4"]);
});

test("moving focus stays at the ends and starts at the first", () => {
  const ids = ["a", "b", "c"];
  assert.equal(moveFocus(ids, null, 1), "a");
  assert.equal(moveFocus(ids, null, -1), "c");
  assert.equal(moveFocus(ids, "a", 1), "b");
  assert.equal(moveFocus(ids, "c", 1), "c");
  assert.equal(moveFocus(ids, "a", -1), "a");
  assert.equal(moveFocus([], "a", 1), null);
});

test("seconds read as minutes and seconds", () => {
  assert.equal(clock(0), "0:00");
  assert.equal(clock(65.7), "1:05");
  assert.equal(clock(-3), "0:00");
});
