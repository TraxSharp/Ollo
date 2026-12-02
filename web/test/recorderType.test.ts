import { test } from "node:test";
import assert from "node:assert/strict";
import { context, fire, newRecording } from "../src/recorder/machine.ts";

const recording = () => {
  const started = fire(newRecording(), "Start", { id: "r1", startedAt: "2026-12-01T09:00:00Z", fileName: "r1.webm", mime: "audio/webm" });
  assert.ok(started);
  return started;
};

test("the type picked in the brief is kept with the recording, and can be changed while it records", () => {
  const standup = fire(recording(), "Type", { meetingType: "standup" });
  assert.equal(standup && context(standup).meetingType, "standup");
  const none = standup && fire(standup, "Type", { meetingType: null });
  assert.equal(none && context(none).meetingType, null);
});

test("the type stays once the recording has stopped, and can't be changed then", () => {
  const typed = fire(recording(), "Type", { meetingType: "retro" });
  const stopped = typed && fire(typed, "Stop", { sizeBytes: 10 });
  assert.equal(stopped && context(stopped).meetingType, "retro");
  assert.equal(stopped && fire(stopped, "Type", { meetingType: "standup" }), null);
});
