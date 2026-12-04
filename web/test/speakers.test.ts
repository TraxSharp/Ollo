import { test } from "node:test";
import assert from "node:assert/strict";
import { suggestSpeakerNames } from "../src/speakers.ts";

const p = (speaker: string, text: string) => ({ speaker, text });

test("someone introducing themselves is suggested by name, from the attendees only", () => {
  const said = [p("You", "Morning all."), p("Speaker 1", "Hi, I'm Kim, I run the widgets team."), p("Speaker 2", "I'm Pat, just listening.")];
  assert.deepEqual(suggestSpeakerNames(said, ["Kim Lee", "Sam"], {}), { "Speaker 1": { name: "Kim Lee", why: "introduced themselves (“Kim”)" } });
});

test("being handed the floor twice suggests a name; once is not enough", () => {
  const once = [p("You", "Thanks. Sam, go ahead."), p("Speaker 2", "Sure.")];
  const twice = [...once, p("You", "And what do you think, Sam?"), p("Speaker 2", "Ship it.")];
  assert.deepEqual(suggestSpeakerNames(once, ["Sam"], {}), {});
  assert.equal(suggestSpeakerNames(twice, ["Sam"], {})["Speaker 2"]?.name, "Sam");
});

test("a speaker already named, a name already used, and You are left alone", () => {
  const said = [p("Speaker 1", "I'm Kim."), p("Speaker 2", "This is Sam."), p("You", "I'm Lee.")];
  assert.deepEqual(suggestSpeakerNames(said, ["Kim", "Sam", "Lee"], { "Speaker 1": "Kim", "Speaker 3": "Sam" }), {});
});

test("one name goes to one speaker", () => {
  const said = [p("Speaker 1", "I'm Kim."), p("Speaker 2", "I'm Kim too, the other one.")];
  assert.equal(Object.keys(suggestSpeakerNames(said, ["Kim"], {})).length, 1);
});
