// The recorder's state machine: one instance per recording, from Record to the app saying it has it.
//
//   Idle --Start--> Recording --Stop------> Announcing --Announced----> Uploading --Uploaded--> Confirming --Confirmed--> Sent
//                     │  └─Interrupted─┘        └──AlreadyThere──────────────────────────────────────────────────────────┘
//                     ├─Mark, Type─> Recording (a note at a moment; the meeting type picked in the brief)
//                     └─Discard─> Idle    Announcing / Uploading / Confirming --Fail--> Failed --Retry--> Announcing
//                                                                                          └──Discard─> Idle
//
// Each network step (startRecording, the upload, recordingUploaded) runs only in its state, and its answer is the
// event that moves the recording on, so the page never guesses where a recording is. The snapshot is kept in
// IndexedDB beside the audio, so a reload or a crash picks up where it stopped: Recording becomes Interrupted (what
// was saved is uploaded), and a step that was in flight runs again (each step is safe to repeat).
import { SnapshotMachine, type MachineDefinition, type Snapshot } from "@traxsharp/state-machine";

export type RecState = "Idle" | "Recording" | "Announcing" | "Uploading" | "Confirming" | "Sent" | "Failed";
export type RecTrigger =
  | "Start"
  | "Stop"
  | "Interrupted"
  | "Discard"
  | "Announced"
  | "AlreadyThere"
  | "Uploaded"
  | "Confirmed"
  | "Fail"
  | "Retry"
  | "Mark"
  | "Type";

export interface RecContext {
  id: string;
  /** When Record was pressed, ISO. */
  startedAt: string;
  fileName: string;
  mime: string;
  sizeBytes: number;
  sha256: string | null;
  /** Why the last step failed, in words for the page. */
  error: string | null;
  /** A file chosen from disk rather than recorded here: its channels aren't you and the call. */
  imported?: boolean;
  /** Notes made while recording, each at its second into the recording; sent once the app has the meeting. */
  marks?: RecMark[];
  /** The meeting type picked in the brief while recording (its key); set on the meeting once the app has it. */
  meetingType?: string | null;
}

export interface RecMark {
  at: number;
  text: string;
}

const SHA = /^[0-9a-f]{64}$/;
const merge = (ctx: Record<string, unknown>, input: unknown) => ({ ...ctx, ...(input as Partial<RecContext>) });
const hasAudio = (_: Record<string, unknown>, input: unknown) => ((input as Partial<RecContext>)?.sizeBytes ?? 0) > 0;
const hashed = (ctx: Record<string, unknown>) => (typeof ctx.sha256 === "string" && SHA.test(ctx.sha256) ? null : "no hash");

const definition: MachineDefinition<RecState, RecTrigger> = {
  id: "recording",
  version: 1,
  initialState: "Idle",
  createInitialContext: () => ({ id: "", startedAt: "", fileName: "", mime: "", sizeBytes: 0, sha256: null, error: null }),
  states: ["Idle", "Recording", "Announcing", "Uploading", "Confirming", "Sent", "Failed"],
  transitions: [
    { from: "Idle", trigger: "Start", to: "Recording", reduce: merge },
    { from: "Recording", trigger: "Stop", to: "Announcing", guard: hasAudio, guardMessage: "Nothing was recorded.", reduce: merge },
    { from: "Recording", trigger: "Interrupted", to: "Announcing", guard: hasAudio, guardMessage: "Nothing was recorded.", reduce: merge },
    { from: "Recording", trigger: "Discard", to: "Idle" },
    {
      from: "Recording",
      trigger: "Mark",
      to: "Recording",
      reduce: (ctx, input) => ({ ...ctx, marks: [...((ctx.marks as RecMark[] | undefined) ?? []), input as RecMark] }),
    },
    { from: "Recording", trigger: "Type", to: "Recording", reduce: merge },
    { from: "Announcing", trigger: "Announced", to: "Uploading", reduce: merge },
    { from: "Announcing", trigger: "AlreadyThere", to: "Sent", reduce: merge },
    { from: "Uploading", trigger: "Uploaded", to: "Confirming" },
    { from: "Confirming", trigger: "Confirmed", to: "Sent" },
    { from: "Announcing", trigger: "Fail", to: "Failed", reduce: merge },
    { from: "Uploading", trigger: "Fail", to: "Failed", reduce: merge },
    { from: "Confirming", trigger: "Fail", to: "Failed", reduce: merge },
    { from: "Failed", trigger: "Retry", to: "Announcing", reduce: (ctx) => ({ ...ctx, error: null }) },
    { from: "Failed", trigger: "Discard", to: "Idle" },
  ],
  contextValidators: { Uploading: hashed, Confirming: hashed, Sent: hashed },
};

const engine = new SnapshotMachine<RecState, RecTrigger>(definition);

export function newRecording(): Snapshot {
  return engine.createInitialSnapshot();
}

/** Fires one trigger; the next snapshot, or null (logged) when the machine refuses it. */
export function fire(snapshot: Snapshot, trigger: RecTrigger, input?: Partial<RecContext>): Snapshot | null {
  const result = engine.advance(snapshot, trigger, input ?? {});
  if (result.outcome === "transitioned") return result.snapshot;
  console.warn(`recording ${String(snapshot.context.id)}: ${trigger} refused in ${snapshot.state} (${result.reason})`, result.detail);
  return null;
}

/** Reads a snapshot kept from an earlier visit; null when it is not one of ours. */
export function restore(raw: unknown): Snapshot | null {
  const result = engine.rehydrate(JSON.stringify(raw));
  return result.result === "ok" ? result.snapshot : null;
}

export function context(snapshot: Snapshot): RecContext {
  return snapshot.context as unknown as RecContext;
}

export function stateOf(snapshot: Snapshot): RecState {
  return snapshot.state as RecState;
}
