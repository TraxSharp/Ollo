import { test } from "node:test";
import assert from "node:assert/strict";
import { liveRefusal, speechToolsHelp, speechToolsLine, stateLabel } from "../src/format.ts";

test("the sidebar has a transcription line only while the speech tools are missing", () => {
  assert.equal(speechToolsLine(true), null);
  const line = speechToolsLine(false);
  assert.ok(line);
  assert.equal(`${line.role}: ${line.state}`, "Transcription: speech tools not downloaded");
});

test("says where to download the speech tools, in the app and in a browser", () => {
  assert.match(speechToolsHelp(true), /Settings → AI Models/);
  assert.match(speechToolsHelp(false), /in the Ollo app: Settings → AI Models → Download…/);
});

test("a meeting waiting for the speech tools says so on the timeline, without looking failed", () => {
  assert.deepEqual(stateLabel("WaitingForTools"), { text: "Waiting for speech tools", tone: "quiet" });
});

test("live text refused for want of the speech tools says the recording goes on", () => {
  assert.match(liveRefusal("NO_SPEECH_TOOLS"), /speech tools aren't downloaded yet\. The recording is kept/);
  assert.equal(liveRefusal("ENDED"), "The app refused live text (ENDED).");
});
