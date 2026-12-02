import { test } from "node:test";
import assert from "node:assert/strict";
import { draftOf, effectiveType, GENERAL, toInput, typeChanged, typeName, type TypeOption } from "../src/meetingTypes.ts";

const types: TypeOption[] = [
  { key: "general", name: "General", builtIn: true, sections: [] },
  { key: "standup", name: "Standup", builtIn: true, sections: [{ name: "Blockers", instruction: "what blocks each person" }] },
  { key: "my-board", name: "Board", builtIn: false, sections: [{ name: "Votes", instruction: "" }] },
];

test("a meeting's own type wins, then its project's, then General", () => {
  assert.equal(effectiveType("my-board", "standup", types), "my-board");
  assert.equal(effectiveType(null, "standup", types), "standup");
  assert.equal(effectiveType(null, null, types), GENERAL);
});

test("a type that was deleted counts as not set", () => {
  assert.equal(effectiveType("gone", "standup", types), "standup");
  assert.equal(effectiveType("gone", "also-gone", types), GENERAL);
});

test("a summary from before types was General", () => {
  assert.equal(typeChanged(null, GENERAL), false);
  assert.equal(typeChanged(null, "standup"), true);
  assert.equal(typeChanged("standup", "standup"), false);
});

test("names a type, and General for one it doesn't know", () => {
  assert.equal(typeName("my-board", types), "Board");
  assert.equal(typeName(null, types), "General");
  assert.equal(typeName("gone", types), "General");
});

test("sends your types trimmed, without empty rows", () => {
  const input = toInput([{ key: null, name: "  Board ", sections: [{ name: " Votes ", instruction: " how each voted " }, { name: " ", instruction: "" }] }]);
  assert.deepEqual(input, [{ key: null, name: "Board", sections: [{ name: "Votes", instruction: "how each voted" }] }]);
});

test("a built-in type copied as a start for yours has no key and a name of its own", () => {
  const copy = draftOf(types[1], true);
  assert.equal(copy.key, null);
  assert.equal(copy.name, "My Standup");
  copy.sections[0].name = "Changed";
  assert.equal(types[1].sections[0].name, "Blockers", "the copy is its own");
});
