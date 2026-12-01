import { test } from "node:test";
import assert from "node:assert/strict";
import { closingOnThrow } from "../src/recorder/guard.ts";

test("closes what is open when a setup step throws, then throws on", async () => {
  let closed = 0;
  const failure = new Error("NotSupportedError");
  await assert.rejects(
    closingOnThrow(
      () => void closed++,
      () => {
        throw failure;
      },
    ),
    failure,
  );
  assert.equal(closed, 1);
});

test("a failing close does not hide the setup's error", async () => {
  const failure = new Error("setup");
  await assert.rejects(
    closingOnThrow(
      async () => {
        throw new Error("close");
      },
      async () => {
        throw failure;
      },
    ),
    failure,
  );
});

test("leaves it open when setup succeeds", async () => {
  let closed = 0;
  assert.equal(await closingOnThrow(() => void closed++, async () => "recording"), "recording");
  assert.equal(closed, 0);
});
