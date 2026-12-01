import { test } from "node:test";
import assert from "node:assert/strict";
import { extensionFor, pickMime } from "../src/recorder/mime.ts";

test("names a recording for what it is", () => {
  assert.equal(extensionFor("audio/ogg;codecs=opus"), "ogg");
  assert.equal(extensionFor("audio/webm;codecs=opus"), "webm");
  assert.equal(extensionFor("audio/mp4"), "m4a");
  assert.equal(extensionFor("audio/mp4;codecs=mp4a.40.2"), "m4a");
  assert.equal(extensionFor("audio/aac"), "m4a");
  assert.equal(extensionFor(""), "webm");
});

test("records MP4 where the browser makes nothing else, and prefers Opus", () => {
  assert.equal(pickMime((m) => m === "audio/mp4"), "audio/mp4");
  assert.equal(pickMime((m) => m.includes("webm") || m === "audio/mp4"), "audio/webm;codecs=opus");
  assert.equal(pickMime(() => true), "audio/ogg;codecs=opus");
  assert.equal(pickMime(() => false), "");
});
