import { test } from "node:test";
import assert from "node:assert/strict";
import { loadAudio, type Audio, type AudioLoadDeps } from "../src/audioLoad.ts";

/** A fetch that answers only when told to, and URLs that are counted. */
function fake() {
  let answer!: (r: Response) => void;
  let signal: AbortSignal | undefined;
  const made: string[] = [];
  const revoked: string[] = [];
  const deps: AudioLoadDeps = {
    fetch: (_url, init) => {
      signal = init.signal ?? undefined;
      return new Promise((resolve) => (answer = resolve));
    },
    createObjectURL: () => {
      const url = `blob:${made.length}`;
      made.push(url);
      return url;
    },
    revokeObjectURL: (url) => revoked.push(url),
  };
  return { deps, made, revoked, answer: (r: Response) => answer(r), signal: () => signal };
}

const settle = () => new Promise((r) => setTimeout(r, 0));

test("cancelling before the download finishes aborts it and never makes a URL", async () => {
  const f = fake();
  const states: Audio[] = [];
  const cancel = loadAudio("abc", "key", (a) => states.push(a), f.deps);
  cancel();
  assert.equal(f.signal()?.aborted, true);
  f.answer(new Response(new Uint8Array(10)));
  await settle();
  assert.deepEqual(f.made, []);
  assert.deepEqual(states.map((s) => s.state), ["loading"]);
});

test("a finished download is ready, and cancelling then frees its URL", async () => {
  const f = fake();
  const states: Audio[] = [];
  const cancel = loadAudio("abc", "key", (a) => states.push(a), f.deps);
  f.answer(new Response(new Uint8Array(10)));
  await settle();
  assert.deepEqual(states.at(-1), { state: "ready", url: "blob:0", error: null });
  cancel();
  assert.deepEqual(f.revoked, ["blob:0"]);
});

test("no kept recording, and errors, are reported without a URL", async () => {
  for (const [status, state] of [[404, "none"], [500, "error"]] as const) {
    const f = fake();
    const states: Audio[] = [];
    loadAudio("abc", "key", (a) => states.push(a), f.deps);
    f.answer(new Response(null, { status }));
    await settle();
    assert.equal(states.at(-1)?.state, state);
    assert.deepEqual(f.made, []);
  }
});
