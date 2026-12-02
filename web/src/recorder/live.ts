// Live transcription while recording: one link per recording, with its own small machine.
//
//   Opening --Opened--> Streaming --Close--> Closing --Closed--> Closed
//      └──────Lost──────────┴──> Lost --Close--> Closed        (Opening --Close--> Closed)
//
// Opening is startLive (the app's Live machine starts and opens a session); Streaming sends a piece of both sides each
// second and gets the new lines back in the answer; Closing is endLive, then reading the last lines the app decodes
// after Stop. Lost means the app stopped taking audio (restarted, or the session timed out): the recording itself
// carries on regardless, and its full transcript comes after upload as always.
import { SnapshotMachine, type MachineDefinition, type Snapshot } from "@traxsharp/state-machine";
import { endLive, startLive, TraxOperationError } from "../trax/index.g";
import { sessionKey } from "../key";
import { liveRefusal } from "../format";
import type { LivePiece } from "./capture";
import { readAgendaPrefs, type LiveAgendaView } from "./agenda";
import { setAgenda } from "./agendaApi";

export type LiveState = "Opening" | "Streaming" | "Closing" | "Closed" | "Lost";
type LiveTrigger = "Opened" | "Close" | "Closed" | "Lost";

export interface LiveLine {
  index: number;
  start: number;
  end: number;
  speaker: string;
  text: string;
}

/** A moment the decision model flagged: a decision, a task someone took on, or a question left open. */
export interface LiveFlag {
  index: number;
  kind: "decision" | "action" | "question";
  at: number;
  text: string;
  probability: number;
  /** Sure enough to note on its own; the others are offered. */
  strong: boolean;
}

/** What every live route answers (src/Ollo/Live/LiveAudio.cs). */
export interface LiveAnswer {
  lines: LiveLine[];
  ended?: boolean;
  flags?: LiveFlag[];
  gist?: string | null;
  /** The live agenda (agenda.ts), sent whole each time. */
  agenda?: LiveAgendaView | null;
}

const definition: MachineDefinition<LiveState, LiveTrigger> = {
  id: "live-link",
  version: 1,
  initialState: "Opening",
  createInitialContext: () => ({ reason: null }),
  states: ["Opening", "Streaming", "Closing", "Closed", "Lost"],
  transitions: [
    { from: "Opening", trigger: "Opened", to: "Streaming" },
    { from: "Opening", trigger: "Lost", to: "Lost", reduce: (c, i) => ({ ...c, ...(i as object) }) },
    { from: "Opening", trigger: "Close", to: "Closed" },
    { from: "Streaming", trigger: "Lost", to: "Lost", reduce: (c, i) => ({ ...c, ...(i as object) }) },
    { from: "Streaming", trigger: "Close", to: "Closing" },
    { from: "Closing", trigger: "Closed", to: "Closed" },
    { from: "Lost", trigger: "Close", to: "Closed" },
  ],
};
const engine = new SnapshotMachine<LiveState, LiveTrigger>(definition);

/** At most this much audio waits while the app is slow; older pieces are dropped (the recording keeps them). */
const MAX_QUEUED = 10;
const SAMPLES = 16000;

export class LiveLink {
  private snapshot: Snapshot = engine.createInitialSnapshot();
  private readonly queue: LivePiece[] = [];
  private sending: Promise<void> | null = null;
  lines: LiveLine[] = [];
  flags: LiveFlag[] = [];
  gist: string | null = null;
  agenda: LiveAgendaView | null = null;

  constructor(
    readonly id: string,
    private readonly onChange: () => void,
  ) {}

  get state(): LiveState {
    return this.snapshot.state as LiveState;
  }

  get reason(): string | null {
    return (this.snapshot.context.reason as string | null) ?? null;
  }

  async open(): Promise<void> {
    try {
      const answer = await startLive({ id: this.id });
      if (answer?.output?.problem) this.fire("Lost", { reason: liveRefusal(answer.output.problem) });
      else {
        this.fire("Opened");
        // This browser's switches (Settings → Recording) go first: with the agenda off nothing is asked.
        void setAgenda(this.id, readAgendaPrefs(storage()))
          .then((a) => a && this.takeAgenda(a))
          .catch(() => undefined);
      }
    } catch (e) {
      this.fire("Lost", { reason: e instanceof TraxOperationError ? `The app refused live text (${e.code}).` : "Couldn't reach the app." });
    }
    this.pump();
  }

  push(piece: LivePiece): void {
    if (this.state !== "Opening" && this.state !== "Streaming") return;
    this.queue.push(piece);
    if (this.queue.length > MAX_QUEUED) this.queue.shift();
    this.pump();
  }

  async close(): Promise<void> {
    if (this.state === "Opening" || this.state === "Lost") {
      this.fire("Close");
      return;
    }
    if (this.state !== "Streaming") return;
    this.fire("Close");
    while (this.sending) await this.sending;
    try {
      await endLive({ id: this.id });
      // The app decodes what was mid-sentence after Stop; read until two quiet answers in a row.
      let quiet = 0;
      for (let i = 0; i < 10 && quiet < 2; i++) {
        await new Promise((r) => window.setTimeout(r, 1000));
        quiet = (await this.read()) ? 0 : quiet + 1;
      }
    } catch {
      // The last line or two may be missing from the preview; the transcript will have them.
    }
    this.fire("Closed");
  }

  private pump(): void {
    if (this.sending || this.state !== "Streaming" || this.queue.length === 0) return;
    this.sending = this.send().finally(() => {
      this.sending = null;
      this.pump();
    });
  }

  private async send(): Promise<void> {
    const pieces = this.queue.splice(0, this.queue.length);
    const body = new Int16Array(pieces.length * SAMPLES * 2);
    pieces.forEach((p, k) => {
      const piece = new Int16Array(p);
      body.set(piece.subarray(0, SAMPLES), k * SAMPLES);
      body.set(piece.subarray(SAMPLES), (pieces.length + k) * SAMPLES);
    });
    try {
      const response = await fetch(`/live/${this.id}/audio?after=${this.lines.length}`, {
        method: "POST",
        headers: { "X-Api-Key": sessionKey() ?? "", "Content-Type": "application/octet-stream" },
        body,
      });
      if (!response.ok) {
        const problem = ((await response.json().catch(() => ({}))) as { problem?: string }).problem;
        this.fire("Lost", { reason: problem === "NO_SESSION" ? "The app restarted; live text stopped." : `Live text stopped (${problem ?? response.status}).` });
        return;
      }
      this.take((await response.json()) as LiveAnswer);
    } catch {
      // A blip: the next piece tries again.
    }
  }

  private async read(): Promise<boolean> {
    const response = await fetch(`/live/${this.id}/lines?after=${this.lines.length}`, { headers: { "X-Api-Key": sessionKey() ?? "" } });
    if (!response.ok) return false;
    return this.take((await response.json()) as LiveAnswer);
  }

  /** Takes the new lines, and the flags, "so far" and agenda (sent whole each time). True when there were new lines. */
  private take(answer: LiveAnswer): boolean {
    const fresh = answer.lines.filter((l) => l.index >= this.lines.length);
    const flags = answer.flags ?? this.flags;
    const gist = answer.gist ?? this.gist;
    const agenda = answer.agenda ?? this.agenda;
    const changed =
      fresh.length > 0 || flags.length !== this.flags.length || gist !== this.gist || JSON.stringify(agenda) !== JSON.stringify(this.agenda);
    this.lines = fresh.length > 0 ? [...this.lines, ...fresh] : this.lines;
    this.flags = flags;
    this.gist = gist;
    this.agenda = agenda;
    if (changed) this.onChange();
    return fresh.length > 0;
  }

  /** Takes the agenda from an answer of the agenda's own routes (a dismissal, a catch-up), so it shows at once. */
  takeAgenda(answer: LiveAnswer): void {
    if (!answer.agenda || JSON.stringify(answer.agenda) === JSON.stringify(this.agenda)) return;
    this.agenda = answer.agenda;
    this.onChange();
  }

  private fire(trigger: LiveTrigger, input?: Record<string, unknown>): void {
    const result = engine.advance(this.snapshot, trigger, input ?? {});
    if (result.outcome !== "transitioned") return;
    this.snapshot = result.snapshot;
    this.onChange();
  }
}

function storage(): Storage | null {
  try {
    return window.localStorage;
  } catch {
    return null;
  }
}
