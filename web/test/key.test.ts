import { test } from "node:test";
import assert from "node:assert/strict";
import { parseFragment, redeemHandoff } from "../src/key.ts";

const KEY = "a".repeat(40);
const CODE = "Ab-_".repeat(10) + "xyz";

test("reads a handoff code, or an older app's key, from the fragment", () => {
  assert.deepEqual(parseFragment(`#handoff=${CODE}`), { handoff: CODE });
  assert.deepEqual(parseFragment(`#key=${KEY}`), { key: KEY });
  assert.equal(parseFragment(""), null);
  assert.equal(parseFragment("#handoff=short"), null);
  assert.equal(parseFragment(`#handoff=${CODE}&x=1`), null);
  assert.equal(parseFragment(`#key=${"a".repeat(10)}`), null);
});

test("swaps the code for the key with one POST", async () => {
  const calls: { url: string; init: RequestInit }[] = [];
  const key = await redeemHandoff(CODE, async (url, init) => {
    calls.push({ url, init });
    return Response.json({ key: KEY });
  });
  assert.equal(key, KEY);
  assert.equal(calls.length, 1);
  assert.equal(calls[0].url, "/key-handoff/redeem");
  assert.equal(calls[0].init.method, "POST");
  assert.deepEqual(JSON.parse(String(calls[0].init.body)), { code: CODE });
});

test("an unknown, used or expired code, or a strange answer, gives no key", async () => {
  assert.equal(await redeemHandoff(CODE, async () => new Response(null, { status: 404 })), null);
  assert.equal(await redeemHandoff(CODE, async () => Response.json({ key: "<script>" })), null);
  assert.equal(await redeemHandoff(CODE, async () => new Response("not json")), null);
});
