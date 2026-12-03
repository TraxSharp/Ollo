import { test } from "node:test";
import assert from "node:assert/strict";
import { briefGroups, briefKindLabel, briefProblemText, briefRefText, waitingCount, type BriefItem } from "../src/recorder/brief.ts";

const item = (kind: string, n: number): BriefItem => ({
  source: "github",
  sourceName: "GitHub",
  kind,
  ref: { owner: "me", repo: "Ollo", number: n },
  title: `#${n}`,
  why: "why",
});

test("what waits on you is grouped by kind, reviews first, in the order given within a kind", () => {
  const groups = briefGroups([item("assigned", 1), item("review", 2), item("weird", 3), item("review", 4), item("failing", 5)]);
  assert.deepEqual(
    groups.map((g) => [g.kind, g.items.map((i) => i.ref?.number)]),
    [
      ["review", [2, 4]],
      ["failing", [5]],
      ["assigned", [1]],
      ["other", [3]],
    ],
  );
  assert.equal(groups[0].label, "Reviews asked of you");
});

test("a kind the page doesn't know is 'Also waiting on you'", () => {
  assert.equal(briefKindLabel("question"), "Waiting on your answer");
  assert.equal(briefKindLabel("something new"), "Also waiting on you");
});

test("a reference shows as repo#number, from the server's object or the agenda's text", () => {
  assert.equal(briefRefText({ owner: "me", repo: "Ollo", number: 238 }), "Ollo#238");
  assert.equal(briefRefText("me/Ollo#238"), "Ollo#238");
  assert.equal(briefRefText(null), null);
});

test("the sources that didn't answer are named", () => {
  assert.equal(briefProblemText([]), null);
  assert.equal(briefProblemText([{ sourceName: "Tracker" }]), "Tracker didn't answer, so what waits on you there isn't shown.");
  assert.equal(briefProblemText([{ sourceName: "GitHub" }, { sourceName: "Tracker" }]), "GitHub and Tracker didn't answer, so what waits on you there isn't shown.");
});

test("the live section counts what waits, and what was discussed", () => {
  assert.equal(waitingCount([{ discussed: false }, { discussed: false }]), "2 waiting");
  assert.equal(waitingCount([{ discussed: true }, { discussed: false }, { discussed: false }]), "3 waiting · 1 discussed");
});
