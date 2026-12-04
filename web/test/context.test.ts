import { test } from "node:test";
import assert from "node:assert/strict";
import {
  agendaOrder,
  contextAddProblem,
  isWebLink,
  pastSaid,
  answersReady,
  toggleOption,
  suggestionFor,
  contextAnswerProblem,
  contextKindLabel,
  contextNeedsRefresh,
  contextNotesShown,
  contextStateTone,
  facetProblemText,
  contributionKinds,
  sessionProblem,
  contextCardProblem,
  type AgendaItem,
  type ContextFacet,
  type LiveAgendaView,
} from "../src/recorder/agenda.ts";

const facet = (source: string, notes: number, problem: ContextFacet["problem"] = null): ContextFacet => ({
  source,
  sourceName: source === "github" ? "GitHub" : "Tracker",
  notes: Array.from({ length: notes }, (_, n) => ({ label: `L${n}`, text: `T${n}` })),
  problem,
});

const card = (status: string, facets: ContextFacet[]): AgendaItem => ({
  id: `c-${status}`,
  kind: "context",
  text: "me/Ollo#238",
  at: 12,
  status,
  statusAt: null,
  probability: 1,
  kept: false,
  card: { ref: "me/Ollo#238", repository: "me/Ollo", number: 238, kind: "pullRequest", facets, found: status === "Found" },
});

test("a card says PR or Issue, and nothing when no source said", () => {
  assert.equal(contextKindLabel("pullRequest"), "PR");
  assert.equal(contextKindLabel("issue"), "Issue");
  assert.equal(contextKindLabel(null), null);
});

test("states read as tones: open green, merged blue, closed red, drafts and a source's own words quiet", () => {
  assert.equal(contextStateTone("OPEN"), "ok");
  assert.equal(contextStateTone("MERGED"), "cloud");
  assert.equal(contextStateTone("closed"), "bad");
  assert.equal(contextStateTone("DRAFT"), "");
  assert.equal(contextStateTone("Review"), "");
  assert.equal(contextStateTone(null), "");
});

test("a source's problem says what to do", () => {
  assert.equal(facetProblemText({ problem: "SIGN_IN", sourceName: "Tracker" }), "Sign in to Tracker in Settings → Connections.");
  assert.equal(facetProblemText({ problem: "FAILED", sourceName: "GitHub" }), "GitHub didn't answer.");
  assert.equal(facetProblemText({ problem: "NOT_FOUND", sourceName: "GitHub" }), "GitHub doesn't know it.");
  assert.equal(facetProblemText({ problem: null, sourceName: "GitHub" }), null);
});

test("refresh is offered when nobody knew it or a source failed or needs signing in", () => {
  assert.equal(contextNeedsRefresh(card("Missing", [facet("github", 0, "NOT_FOUND")])), true);
  assert.equal(contextNeedsRefresh(card("Found", [facet("github", 2), facet("server:tracker.example.org", 0, "SIGN_IN")])), true);
  assert.equal(contextNeedsRefresh(card("Found", [facet("github", 2), facet("server:tracker.example.org", 0, "FAILED")])), true);
  assert.equal(contextNeedsRefresh(card("Found", [facet("github", 2), facet("server:tracker.example.org", 0, "NOT_FOUND")])), false);
  assert.equal(contextNeedsRefresh({ status: "Looking", card: null }), false);
});

test("a collapsed card shows the first two notes in all, in the sources' order", () => {
  const facets = [facet("github", 1), facet("server:tracker.example.org", 3)];
  assert.deepEqual(contextNotesShown(facets, false), { counts: [1, 1], more: 2 });
  assert.deepEqual(contextNotesShown(facets, true), { counts: [1, 3], more: 0 });
  assert.deepEqual(contextNotesShown([facet("github", 0)], false), { counts: [0], more: 0 });
});

test("adding by hand and answering say what went wrong", () => {
  assert.match(contextAddProblem("BAD_REF"), /owner\/repo#123/);
  assert.match(contextAddProblem("BAD_REF"), /WID-238/);
  assert.match(contextCardProblem("KEEPS_LOCAL"), /kept local/);
  assert.equal(contextCardProblem("UNREACHABLE"), "Couldn't look it up. Try again.");
  assert.match(contextAddProblem("UNKNOWN_REPO"), /repository/);
  assert.equal(contextAddProblem("SOMETHING"), "Couldn't add it. Try again.");
  assert.equal(contextAnswerProblem("FAILED", "Tracker", "timed out"), "Tracker didn't take the answer: timed out");
  assert.equal(contextAnswerProblem("FAILED", "Tracker"), "Tracker didn't take the answer.");
  assert.match(contextAnswerProblem("NO_QUESTION", "Tracker"), /isn't waiting/);
});

test("the keyboard reaches issues and pull requests first", () => {
  const empty: LiveAgendaView = { on: true, talkNotes: true, wrapUp: false, questions: [], brief: [], actions: [], decisions: [], sections: [], recalls: [], context: [], notDiscussed: [] };
  const q: AgendaItem = { ...card("Found", []), id: "q1", kind: "question", status: "Open", card: null };
  assert.deepEqual(agendaOrder({ ...empty, questions: [q], context: [card("Found", [])] }).map((i) => i.id), ["c-Found", "q1"]);
});

test("only http and https links from a source become links", () => {
  assert.equal(isWebLink("https://github.com/x/1"), true);
  assert.equal(isWebLink("http://localhost:5410/?machine=1"), true);
  assert.equal(isWebLink("javascript:alert(1)"), false);
  assert.equal(isWebLink("data:text/html,hi"), false);
  assert.equal(isWebLink(null), false);
});

test("a part takes one option unless it takes several, and every part needs an answer", () => {
  const none = { selected: [], other: "" };
  assert.deepEqual(toggleOption(toggleOption(none, "Session", false), "Cookie", false).selected, ["Cookie"]);
  assert.deepEqual(toggleOption(toggleOption(none, "Sign-up", true), "Profile", true).selected, ["Sign-up", "Profile"]);
  assert.deepEqual(toggleOption({ selected: ["Session"] }, "Session", false).selected, []);
  assert.equal(answersReady([{ selected: ["Session"] }, { selected: [], other: "  " }], 2), false);
  assert.equal(answersReady([{ selected: ["Session"] }, { selected: [], other: "the profile" }], 2), true);
  assert.equal(answersReady([{ selected: ["Session"] }], 2), false);
});

test("a suggestion shows only for the question still waiting, from its own source", () => {
  const facet = { source: "server:tracker.example.org", sourceName: "Tracker", notes: [], question: { id: "q1", text: "Where?", options: [] } };
  const suggestion = { source: "server:tracker.example.org", question: "q1", option: "Session", confidence: 0.9, at: 70 };
  const item = { id: "c1", kind: "context", text: "a/b#1", status: "Found", probability: 1, kept: false, suggestion } as never;
  assert.equal(suggestionFor(item, facet), suggestion);
  assert.equal(suggestionFor(item, { ...facet, question: { ...facet.question, id: "q2" } }), null);
  assert.equal(suggestionFor(item, { ...facet, source: "github" }), null);
});

test("an earlier meeting's past reads as one line: its decisions, then who took what", () => {
  assert.equal(
    pastSaid({ decisions: ["Sessions, not tokens"], actions: [{ owner: "Sam", task: "write the test", done: true }, { owner: "You", task: "ask Kim", done: false }] }),
    "Decided: Sessions, not tokens; Sam: write the test (done); You: ask Kim",
  );
  assert.equal(pastSaid({ decisions: [], actions: [] }), "", "named, but nothing decided or taken on near it");
});

test("a Keep-local card is never offered a refresh", () => {
  assert.equal(contextNeedsRefresh({ status: "Local", card: null }), false);
});

test("a session's question takes an answer; a thread, a section or the whole session never does", () => {
  const target = (type: "thread" | "section" | "question") => ({ type, id: "t", title: "x", text: "", state: "open", options: [] });
  assert.deepEqual(contributionKinds(target("question")), ["answer", "decision", "comment"]);
  assert.ok(!contributionKinds(target("thread")).includes("answer"));
  assert.ok(!contributionKinds(target("section")).includes("answer"));
  assert.ok(!contributionKinds(null).includes("answer"));
});

test("a live session's refusal says what happened", () => {
  assert.match(sessionProblem("NO_TARGET", "Tracker"), /closed or changed meanwhile/);
  assert.equal(sessionProblem("FAILED", "Tracker", "gone"), "Tracker didn't take it: gone");
  assert.equal(sessionProblem("NOT_JOINED", "Tracker"), "Join the session first.");
  assert.match(sessionProblem("NOT_LISTED", "Tracker"), /Tracker doesn't list that session/);
  assert.equal(sessionProblem("NO_SESSION", "Tracker"), "The recording has ended.");
});
