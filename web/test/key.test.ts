import { test } from "node:test";
import assert from "node:assert/strict";
import { forgetKey, parseFragment, readKey, redeemHandoff, saveKey } from "../src/key.ts";

const KEY = "a".repeat(40);
const CODE = "Ab-_".repeat(10) + "xyz";

test("reads a handoff code from the fragment, and never a key", () => {
  assert.deepEqual(parseFragment(`#handoff=${CODE}`), { handoff: CODE });
  assert.equal(parseFragment(`#key=${KEY}`), null);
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

/** A page's storage, in memory. */
function memory(): Storage {
  const items = new Map<string, string>();
  return {
    get length() {
      return items.size;
    },
    clear: () => items.clear(),
    getItem: (k) => items.get(k) ?? null,
    key: (i) => [...items.keys()][i] ?? null,
    removeItem: (k) => void items.delete(k),
    setItem: (k, v) => void items.set(k, String(v)),
  };
}

function browser(): { local: Storage; session: Storage } {
  const local = memory();
  const session = memory();
  (globalThis as { window?: unknown }).window = { localStorage: local, sessionStorage: session };
  return { local, session };
}

test("the key is kept for this tab only, never in storage that outlives it", () => {
  const { local, session } = browser();
  saveKey(KEY);
  assert.equal(session.getItem("ollo.userKey"), KEY);
  assert.equal(local.getItem("ollo.userKey"), null);
  assert.equal(readKey(), KEY);
});

test("a key an older page left in local storage is moved to this tab once, and deleted there", () => {
  const { local, session } = browser();
  local.setItem("ollo.userKey", KEY);
  assert.equal(readKey(), KEY);
  assert.equal(local.getItem("ollo.userKey"), null);
  assert.equal(session.getItem("ollo.userKey"), KEY);
  assert.equal(readKey(), KEY);
});

test("signing out forgets the key everywhere", () => {
  const { local, session } = browser();
  session.setItem("ollo.userKey", KEY);
  local.setItem("ollo.userKey", KEY);
  forgetKey();
  assert.equal(session.getItem("ollo.userKey"), null);
  assert.equal(local.getItem("ollo.userKey"), null);
  assert.equal(readKey(), null);
});
