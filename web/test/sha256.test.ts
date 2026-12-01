import { test } from "node:test";
import assert from "node:assert/strict";
import { Sha256, sha256OfBlob } from "../src/sha256.ts";

const text = (s: string) => new TextEncoder().encode(s);
const random = (size: number) => {
  const data = new Uint8Array(size);
  for (let i = 0; i < size; i += 65_536) crypto.getRandomValues(data.subarray(i, i + 65_536));
  return data;
};
const subtle = async (bytes: Uint8Array<ArrayBuffer>) =>
  Buffer.from(await crypto.subtle.digest("SHA-256", bytes)).toString("hex");

test("matches the FIPS 180-4 vectors", () => {
  assert.equal(new Sha256().hex(), "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
  assert.equal(new Sha256().update(text("abc")).hex(), "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
  assert.equal(
    new Sha256().update(text("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq")).hex(),
    "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1",
  );
  const million = new Sha256();
  const a = text("a".repeat(1000));
  for (let i = 0; i < 1000; i++) million.update(a);
  assert.equal(million.hex(), "cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0");
});

test("matches crypto.subtle on random data cut into random pieces", async () => {
  for (const size of [0, 1, 55, 56, 63, 64, 65, 119, 120, 127, 128, 1000, 65_537, 300_001]) {
    const data = random(size);
    const hash = new Sha256();
    for (let at = 0; at < size; ) {
      const n = Math.floor(Math.random() * 200) + 1;
      hash.update(data.subarray(at, at + n));
      at += n;
    }
    assert.equal(hash.hex(), await subtle(data), `size ${size}`);
  }
});

test("hashes a Blob piece by piece, never reading it whole", async () => {
  const data = random(100_003);
  const blob = new Blob([data]);
  let largest = 0;
  const watched = {
    size: blob.size,
    slice: (from: number, to: number) => {
      const piece = blob.slice(from, to);
      largest = Math.max(largest, piece.size);
      return piece;
    },
  } as unknown as Blob;
  assert.equal(await sha256OfBlob(watched, 4096), await subtle(data));
  assert.equal(largest, 4096);
  assert.equal(await sha256OfBlob(new Blob([])), await subtle(new Uint8Array(0)));
});

test("refuses more data once finished", () => {
  const hash = new Sha256();
  hash.hex();
  assert.throws(() => hash.update(text("x")));
});
