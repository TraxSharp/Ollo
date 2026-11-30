// Drives every recording's machine: starts and stops the capture, runs the network step of whatever state each
// recording is in, and keeps each snapshot in IndexedDB as it moves.
import { useCallback, useEffect, useRef, useState } from "react";
import type { Snapshot } from "@traxsharp/state-machine";
import { context, fire, newRecording, restore, stateOf, type RecContext, type RecTrigger } from "./machine";
import { addPiece, audioOf, durable, loadSnapshots, remove, saveSnapshot } from "./store";
import { extensionFor, startCapture, type Capture, type DeviceChoice } from "./capture";
import { runStep } from "./steps";
import { LiveLink } from "./live";

const SENT_SHOWN_MS = 6000;
const STEPPING = new Set(["Announcing", "Uploading", "Confirming"]);

export interface Recorder {
  /** Every recording this browser still holds, oldest first. */
  recordings: Snapshot[];
  /** The one being recorded, if any. */
  live: Snapshot | null;
  levels: () => { you: number; call: number };
  /** Live text for the recording now (or just) made; null until Record, and after it is dismissed. */
  liveText: LiveLink | null;
  dismissLive: () => void;
  durable: boolean;
  start: (choice: DeviceChoice) => Promise<void>;
  stop: () => Promise<void>;
  retry: (id: string) => void;
  discard: (id: string) => Promise<void>;
  save: (id: string) => Promise<void>;
}

export function useRecorder(onSent: () => void): Recorder {
  const [items, setItems] = useState<Record<string, Snapshot>>({});
  const [isDurable, setDurable] = useState(true);
  const itemsRef = useRef<Record<string, Snapshot>>({});
  const capture = useRef<Capture | null>(null);
  const writes = useRef<Promise<void>>(Promise.resolve());
  const size = useRef(0);
  const inFlight = useRef(new Set<string>());
  const link = useRef<LiveLink | null>(null);
  const [, setLiveTick] = useState(0);
  const onSentRef = useRef(onSent);
  onSentRef.current = onSent;

  const commit = useCallback((next: Snapshot) => {
    const { id } = context(next);
    const state = stateOf(next);
    const all = { ...itemsRef.current };
    if (state === "Idle") {
      delete all[id];
      void remove(id);
    } else {
      all[id] = next;
      if (state === "Sent") {
        void remove(id);
        onSentRef.current();
        window.setTimeout(() => {
          const rest = { ...itemsRef.current };
          delete rest[id];
          itemsRef.current = rest;
          setItems(rest);
        }, SENT_SHOWN_MS);
      } else {
        void saveSnapshot(next).catch((e) => console.warn("could not keep the recording's state", e));
      }
    }
    itemsRef.current = all;
    setItems(all);
  }, []);

  const move = useCallback(
    (id: string, trigger: RecTrigger, input?: Partial<RecContext>) => {
      const current = itemsRef.current[id];
      if (!current) return;
      const next = fire(current, trigger, input);
      if (next) commit(next);
    },
    [commit],
  );

  // A recording left from an earlier visit: one that was still recording is uploaded as far as it got.
  useEffect(() => {
    let cancelled = false;
    void (async () => {
      setDurable(await durable());
      const kept = (await loadSnapshots()).map(restore).filter((s): s is Snapshot => s !== null);
      if (cancelled) return;
      for (const snapshot of kept) {
        const ctx = context(snapshot);
        itemsRef.current = { ...itemsRef.current, [ctx.id]: snapshot };
        if (stateOf(snapshot) === "Recording") {
          const audio = await audioOf(ctx.id, ctx.mime);
          move(ctx.id, audio.size > 0 ? "Interrupted" : "Discard", { sizeBytes: audio.size });
        } else if (stateOf(snapshot) === "Idle" || stateOf(snapshot) === "Sent") {
          void remove(ctx.id);
          const rest = { ...itemsRef.current };
          delete rest[ctx.id];
          itemsRef.current = rest;
        }
      }
      setItems(itemsRef.current);
    })();
    return () => {
      cancelled = true;
    };
  }, [move]);

  // The network step of each recording's state, one at a time per recording.
  useEffect(() => {
    for (const snapshot of Object.values(items)) {
      const { id } = context(snapshot);
      if (!STEPPING.has(snapshot.state) || inFlight.current.has(id)) continue;
      inFlight.current.add(id);
      void runStep(snapshot).then((result) => {
        inFlight.current.delete(id);
        if (result) move(id, result.trigger, result.input);
      });
    }
  }, [items, move]);

  const live = Object.values(items).find((s) => s.state === "Recording" && capture.current !== null) ?? null;

  // Leaving the page while recording would cut it short; the browser asks first.
  useEffect(() => {
    if (!live) return;
    const warn = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [live]);

  const stop = useCallback(async () => {
    const running = capture.current;
    const snapshot = Object.values(itemsRef.current).find((s) => s.state === "Recording");
    if (!running || !snapshot) return;
    await running.stop();
    capture.current = null;
    void link.current?.close();
    await writes.current;
    const { id } = context(snapshot);
    move(id, size.current > 0 ? "Stop" : "Discard", { sizeBytes: size.current });
  }, [move]);

  const start = useCallback(
    async (choice: DeviceChoice) => {
      if (capture.current) return;
      const id = crypto.randomUUID();
      const startedAt = new Date();
      size.current = 0;
      writes.current = Promise.resolve();
      let seq = 0;
      const live = new LiveLink(id.replaceAll("-", ""), () => setLiveTick((t) => t + 1));
      const running = await startCapture(
        choice,
        (piece) => {
          size.current += piece.size;
          const n = seq++;
          writes.current = writes.current.then(() => addPiece(id, n, piece)).catch((e) => console.error("could not keep a piece of the recording", e));
        },
        (piece) => live.push(piece),
        (why) => {
          console.warn(why);
          void stop();
        },
      );
      capture.current = running;
      link.current = live;
      void live.open();
      const next = fire(newRecording(), "Start", {
        id,
        startedAt: startedAt.toISOString(),
        mime: running.mime,
        fileName: `Recording ${stamp(startedAt)}.${extensionFor(running.mime)}`,
      });
      if (next) commit(next);
    },
    [commit, stop],
  );

  const save = useCallback(async (id: string) => {
    const snapshot = itemsRef.current[id];
    if (!snapshot) return;
    const ctx = context(snapshot);
    const url = URL.createObjectURL(await audioOf(id, ctx.mime));
    const a = document.createElement("a");
    a.href = url;
    a.download = ctx.fileName;
    a.click();
    window.setTimeout(() => URL.revokeObjectURL(url), 10_000);
  }, []);

  return {
    recordings: Object.values(items).sort((a, b) => context(a).startedAt.localeCompare(context(b).startedAt)),
    live,
    levels: () => capture.current?.levels() ?? { you: 0, call: 0 },
    liveText: link.current,
    dismissLive: () => {
      link.current = null;
      setLiveTick((t) => t + 1);
    },
    durable: isDurable,
    start,
    stop,
    retry: (id) => move(id, "Retry"),
    discard: async (id) => move(id, "Discard"),
    save,
  };
}

function stamp(d: Date): string {
  const p = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}.${p(d.getMinutes())}`;
}
