import { test } from "node:test";
import assert from "node:assert/strict";
import { canSend, filedFor, filedLabel, filingPicks, filingProblem, filingTarget, type FiledItem, type FilingChoice } from "../src/filing.ts";

const choice = (source: string, how: string, name: string, onRef: boolean, titled: boolean): FilingChoice => ({
  source,
  sourceName: source === "github" ? "GitHub" : "Tracker",
  how,
  name,
  onRef,
  titled,
  body: "Action item: Send the notes",
});

const options = [choice("github", "issue", "New issue", false, true), choice("github", "comment", "Comment", true, false), choice("server:tracker.example.org", "new-item", "New item", false, true)];

test("the meeting's issues and pull requests come first, each with every option on one; then the options in a repository", () => {
  const picks = filingPicks({ options, refs: ["acme/web#12", "acme/api#3"] });

  assert.deepEqual(
    picks.map((p) => p.label),
    ["Comment on acme/web#12 · GitHub", "Comment on acme/api#3 · GitHub", "New issue · GitHub", "New item · Tracker"],
  );
  assert.equal(new Set(picks.map((p) => p.key)).size, picks.length, "each line has a key of its own");
  assert.deepEqual(
    filingPicks({ options, refs: [] }).map((p) => p.choice.how),
    ["issue", "new-item"],
    "with no issue named, nothing goes on one",
  );
});

test("a pick goes on its reference, or in the repository picked beside it", () => {
  const [onRef, , inRepo] = filingPicks({ options, refs: ["acme/web#12"] });

  assert.equal(filingTarget(onRef, "ignored/repo"), "acme/web#12");
  assert.equal(filingTarget(inRepo, " acme/web "), "acme/web");
  assert.equal(filingTarget(inRepo, "acme"), null);
  assert.equal(filingTarget(inRepo, "acme/web#3"), null);
});

test("Send needs a target, and a title for an option that has one", () => {
  const [onRef, inRepo] = filingPicks({ options, refs: ["acme/web#12"] });

  assert.equal(canSend(null, "acme/web", "T"), false);
  assert.equal(canSend(onRef, "", ""), true, "a comment has no title");
  assert.equal(canSend(inRepo, "acme/web", "  "), false);
  assert.equal(canSend(inRepo, "acme/web", "x".repeat(201)), false);
  assert.equal(canSend(inRepo, "acme/web", "Send the notes"), true);
});

test("a saved meeting's item is matched to what was filed by its kind and text, in any case", () => {
  const filed: FiledItem[] = [
    { kind: "action", text: "Send the notes", url: "u1", title: "t", source: "github", sourceName: "GitHub", how: "issue", target: "acme/web", at: "" },
    { kind: "decision", text: "Send the notes", url: "u2", title: "t", source: "github", sourceName: "GitHub", how: "comment", target: "acme/web#12", at: "" },
  ];

  assert.deepEqual(
    filedFor(filed, "action", " send the NOTES ").map((f) => f.url),
    ["u1"],
  );
  assert.equal(filedLabel(filed[0]), "Issue in acme/web");
  assert.equal(filedLabel(filed[1]), "Comment on acme/web#12");
});

test("a refusal says why, and a source's failure says what it said", () => {
  assert.match(filingProblem("KEEPS_LOCAL"), /kept local/);
  assert.equal(filingProblem("FAILED", "GitHub refused the token."), "It didn't go through: GitHub refused the token.");
  assert.equal(filingProblem("SOMETHING_NEW"), "It didn't go through. Try again.");
});
