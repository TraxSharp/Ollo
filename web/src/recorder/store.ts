// Where a recording lives until the app has it: IndexedDB in this browser, the audio as it is recorded (a piece every
// few seconds) and the recorder machine's snapshot beside it. A crash or reload loses at most the last piece.
// IndexedDB can be missing (blocked site data); then this visit keeps them in memory and says so.
import type { Snapshot } from "@traxsharp/state-machine";

const NAME = "ollo-recorder";
const RECORDINGS = "recordings";
const PIECES = "pieces";

interface Piece {
  id: string;
  seq: number;
  blob: Blob;
}

let opened: Promise<IDBDatabase | null> | null = null;
const memory = { recordings: new Map<string, Snapshot>(), pieces: new Map<string, Blob[]>() };

function open(): Promise<IDBDatabase | null> {
  opened ??= new Promise((resolve) => {
    try {
      const request = indexedDB.open(NAME, 1);
      request.onupgradeneeded = () => {
        const db = request.result;
        db.createObjectStore(RECORDINGS, { keyPath: "context.id" });
        db.createObjectStore(PIECES, { keyPath: ["id", "seq"] });
      };
      request.onsuccess = () => resolve(request.result);
      request.onerror = () => resolve(null);
      request.onblocked = () => resolve(null);
    } catch {
      resolve(null);
    }
  });
  return opened;
}

/** False when recordings only live in memory this visit (closing the tab would lose one). */
export async function durable(): Promise<boolean> {
  return (await open()) !== null;
}

function done(tx: IDBTransaction): Promise<void> {
  return new Promise((resolve, reject) => {
    tx.oncomplete = () => resolve();
    tx.onerror = () => reject(tx.error ?? new Error("IndexedDB write failed"));
    tx.onabort = () => reject(tx.error ?? new Error("IndexedDB write aborted"));
  });
}

function all<T>(request: IDBRequest<T[]>): Promise<T[]> {
  return new Promise((resolve, reject) => {
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error ?? new Error("IndexedDB read failed"));
  });
}

function range(id: string): IDBKeyRange {
  return IDBKeyRange.bound([id, 0], [id, Number.MAX_SAFE_INTEGER]);
}

export async function saveSnapshot(snapshot: Snapshot): Promise<void> {
  const db = await open();
  const id = String(snapshot.context.id);
  if (!db) {
    memory.recordings.set(id, snapshot);
    return;
  }
  const tx = db.transaction(RECORDINGS, "readwrite");
  tx.objectStore(RECORDINGS).put(snapshot);
  await done(tx);
}

export async function loadSnapshots(): Promise<unknown[]> {
  const db = await open();
  if (!db) return [...memory.recordings.values()];
  return all(db.transaction(RECORDINGS).objectStore(RECORDINGS).getAll());
}

export async function addPiece(id: string, seq: number, blob: Blob): Promise<void> {
  const db = await open();
  if (!db) {
    const list = memory.pieces.get(id) ?? [];
    list[seq] = blob;
    memory.pieces.set(id, list);
    return;
  }
  const tx = db.transaction(PIECES, "readwrite");
  tx.objectStore(PIECES).put({ id, seq, blob } satisfies Piece);
  await done(tx);
}

/** The recording so far, as one file: the pieces in order. */
export async function audioOf(id: string, mime: string): Promise<Blob> {
  const db = await open();
  if (!db) return new Blob((memory.pieces.get(id) ?? []).filter(Boolean), { type: mime });
  const pieces = await all<Piece>(db.transaction(PIECES).objectStore(PIECES).getAll(range(id)));
  pieces.sort((a, b) => a.seq - b.seq);
  return new Blob(
    pieces.map((p) => p.blob),
    { type: mime },
  );
}

/** Forgets a recording and its audio. */
export async function remove(id: string): Promise<void> {
  const db = await open();
  if (!db) {
    memory.recordings.delete(id);
    memory.pieces.delete(id);
    return;
  }
  const tx = db.transaction([RECORDINGS, PIECES], "readwrite");
  tx.objectStore(RECORDINGS).delete(id);
  tx.objectStore(PIECES).delete(range(id));
  await done(tx);
}
