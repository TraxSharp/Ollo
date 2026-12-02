import { test } from "node:test";
import assert from "node:assert/strict";
import { createHmac } from "node:crypto";
import { base64url, checkServer, expectedProof, guardFetch, newNonce, NotYourServer, sameProof, ServerTrust, socketParams } from "../src/identity.ts";

const KEY = "u".repeat(40);
const NONCE = "abcdefghijklmnopqrstuvwxyz0123456789ABCD-_x";

/** The proof as the server computes it (src/Ollo/Intake/Identity.cs). */
function serverProof(key: string, nonce: string): string {
  return createHmac("sha256", key).update(`ollo-identity:${nonce}`).digest("base64url");
}

type Call = { url: string; key: string | null };

/** A server on this address: Ollo holding `held` (or something else, with `held` null), recording every request. */
function server(held: string | null, calls: Call[], down = false): typeof fetch {
  return async (input, init) => {
    const url = String(input);
    calls.push({ url, key: new Headers(init?.headers).get("X-Api-Key") });
    if (down) throw new TypeError("Failed to fetch");
    if (url === "/identity") {
      const { nonce } = JSON.parse(String(init?.body)) as { nonce: string };
      return held ? Response.json({ proof: serverProof(held, nonce) }) : new Response("<!doctype html>", { status: 200 });
    }
    return Response.json({ data: {} });
  };
}

function guarded(held: string | null, calls: Call[]) {
  const inner = server(held, calls);
  const trust = new ServerTrust(() => KEY, (key) => checkServer(key, inner));
  return { trust, fetch: guardFetch(inner, trust) };
}

const keyed = { headers: { "X-Api-Key": KEY } };

test("the page computes the proof exactly as the server does", async () => {
  assert.equal(await expectedProof(KEY, NONCE), serverProof(KEY, NONCE));
  assert.notEqual(await expectedProof("other".repeat(8), NONCE), serverProof(KEY, NONCE));
});

test("a nonce is 32 random bytes in the 43 base64url characters the server accepts", () => {
  const nonce = newNonce();
  assert.match(nonce, /^[A-Za-z0-9_-]{43}$/);
  assert.notEqual(newNonce(), nonce);
  assert.equal(base64url(new Uint8Array([0xfb, 0xff])), "-_8");
});

test("proofs are compared whole", () => {
  assert.equal(sameProof("abc", "abc"), true);
  assert.equal(sameProof("abc", "abd"), false);
  assert.equal(sameProof("abc", "abcd"), false);
});

test("the check asks with a fresh nonce for the user key, and never sends the key", async () => {
  const sent: RequestInit[] = [];
  const verdict = await checkServer(KEY, async (_url, init) => {
    sent.push(init);
    return Response.json({ proof: serverProof(KEY, (JSON.parse(String(init.body)) as { nonce: string }).nonce) });
  });
  assert.equal(verdict, "ours");
  const body = JSON.parse(String(sent[0].body)) as { nonce: string; key: string };
  assert.equal(body.key, "user");
  assert.match(body.nonce, /^[A-Za-z0-9_-]{43}$/);
  assert.equal(JSON.stringify(sent).includes(KEY), false);
});

test("a wrong proof, no proof, or another program's answer is not ours; no answer is unreachable", async () => {
  assert.equal(await checkServer(KEY, async () => Response.json({ proof: serverProof("x".repeat(40), NONCE) }), NONCE), "notOurs");
  assert.equal(await checkServer(KEY, async () => Response.json({})), "notOurs");
  assert.equal(await checkServer(KEY, async () => new Response("<html>", { status: 200 })), "notOurs");
  assert.equal(await checkServer(KEY, async () => new Response(null, { status: 404 })), "notOurs");
  assert.equal(await checkServer(KEY, async () => new Response(null, { status: 429 })), "unreachable");
  assert.equal(await checkServer(KEY, async () => new Response(null, { status: 503 })), "unreachable");
  assert.equal(await checkServer(KEY, async () => Promise.reject(new TypeError("Failed to fetch"))), "unreachable");
});

test("the first keyed request waits for the proof, and later ones go straight through", async () => {
  const calls: Call[] = [];
  const { fetch } = guarded(KEY, calls);
  await fetch("/trax/graphql", keyed);
  await fetch("/trax/graphql", keyed);
  assert.deepEqual(calls.map((c) => c.url), ["/identity", "/trax/graphql", "/trax/graphql"]);
  assert.equal(calls[0].key, null, "the check itself carries no key");
});

test("on a mismatch the key is never sent, then or later, and the page is told", async () => {
  const calls: Call[] = [];
  const { trust, fetch } = guarded(null, calls);
  let told = 0;
  trust.subscribe(() => told++);
  await assert.rejects(fetch("/trax/graphql", keyed), NotYourServer);
  await assert.rejects(fetch("/recordings/abc", { method: "PUT", ...keyed }), NotYourServer);
  await assert.rejects(socketParams(trust, KEY)(), NotYourServer);
  assert.equal(trust.notOurs, true);
  assert.equal(told, 1);
  assert.deepEqual(calls.map((c) => c.url), ["/identity"], "asked once, and nothing else was sent");
  assert.equal(calls.some((c) => c.key !== null), false);
});

test("after a failed request the server proves itself again before the key is sent", async () => {
  const calls: Call[] = [];
  let up = true;
  const inner: typeof fetch = async (input, init) => {
    if (!up && String(input) !== "/identity") throw new TypeError("Failed to fetch");
    return server(KEY, calls)(input, init);
  };
  const trust = new ServerTrust(() => KEY, (key) => checkServer(key, inner));
  const fetch = guardFetch(inner, trust);
  await fetch("/trax/graphql", keyed);
  up = false;
  await assert.rejects(fetch("/trax/graphql", keyed));
  up = true;
  await fetch("/trax/graphql", keyed);
  await fetch("/trax/graphql", { headers: new Headers({ "X-Api-Key": KEY }) });
  assert.deepEqual(calls.map((c) => c.url), ["/identity", "/trax/graphql", "/identity", "/trax/graphql", "/trax/graphql"]);
});

test("a server that stops answering gets no key until it proves itself", async () => {
  const calls: Call[] = [];
  const trust = new ServerTrust(() => KEY, (key) => checkServer(key, server(KEY, calls, true)));
  const fetch = guardFetch(server(KEY, calls, true), trust);
  await assert.rejects(fetch("/trax/graphql", keyed), /isn't answering/);
  assert.equal(trust.notOurs, false, "no answer is not a mismatch: the next request asks again");
  assert.deepEqual(calls.map((c) => c.url), ["/identity"]);
});

test("every socket (re)connect proves the server again before the key goes in connection_init", async () => {
  const calls: Call[] = [];
  const { trust } = guarded(KEY, calls);
  const params = socketParams(trust, KEY);
  assert.deepEqual(await params(), { apiKey: KEY });
  assert.deepEqual(await params(), { apiKey: KEY });
  assert.deepEqual(calls.map((c) => c.url), ["/identity", "/identity"]);
});

test("requests without the key pass without a check", async () => {
  const calls: Call[] = [];
  const { fetch } = guarded(null, calls);
  await fetch("/key-handoff/redeem", { method: "POST" });
  assert.deepEqual(calls.map((c) => c.url), ["/key-handoff/redeem"]);
});
