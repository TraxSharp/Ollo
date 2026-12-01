// Records two inputs into one two-channel file: your microphone on the left, the call (BlackHole, which your call app's
// Multi-Output Device feeds) on the right. Kept apart, so the app can tell your turns from everyone else's. The same
// two sides also go out as 16 kHz pieces, once a second, for live transcription.
//
// Firefox has no tab or app audio capture, so the call comes in as a second microphone; Firefox opens several
// microphones at once. Both are opened raw: no echo cancelling (you wear headphones, and it would eat the call), no
// noise suppression, no automatic gain (it pushed the microphone into clipping).

export interface Levels {
  you: number;
  call: number;
}

export interface Capture {
  mime: string;
  /** Loudness of each side right now, 0–1. */
  levels(): Levels;
  /** Stops recording; resolves once the last piece has been handed over. */
  stop(): Promise<void>;
  /**
   * Silences your side (the call goes on being recorded). Silence rather than a cut, so the recording's times still
   * match the clock. Your call app's own mute can't be seen from the browser, so this is a separate switch.
   */
  setMuted(muted: boolean): void;
}

export interface Preview {
  levels(): Levels;
  stop(): void;
}

export interface DeviceChoice {
  micId: string;
  micLabel: string;
  callId: string;
  callLabel: string;
}

/** One second of both sides at 16 kHz, 16-bit: the left side's samples, then the right's. */
export type LivePiece = ArrayBuffer;

const MIMES = ["audio/ogg;codecs=opus", "audio/webm;codecs=opus", "audio/ogg", "audio/webm"];
const LIVE_RATE = 16000;

export function supported(): boolean {
  return (
    typeof navigator !== "undefined" &&
    !!navigator.mediaDevices?.getUserMedia &&
    typeof MediaRecorder !== "undefined" &&
    typeof AudioContext !== "undefined"
  );
}

export function extensionFor(mime: string): string {
  return mime.includes("ogg") ? "ogg" : "webm";
}

export function isCallDevice(d: MediaDeviceInfo): boolean {
  return /blackhole/i.test(d.label);
}

/** The microphones the browser will name. Asks for permission first if it has not been given (labels are blank until then). */
export async function listInputs(): Promise<MediaDeviceInfo[]> {
  const inputs = async () => (await navigator.mediaDevices.enumerateDevices()).filter((d) => d.kind === "audioinput");
  let found = await inputs();
  if (found.length === 0 || found.every((d) => !d.label)) {
    const probe = await navigator.mediaDevices.getUserMedia({ audio: true });
    probe.getTracks().forEach((t) => t.stop());
    found = await inputs();
  }
  return found.filter((d) => d.deviceId && d.deviceId !== "default");
}

function open(deviceId: string): Promise<MediaStream> {
  return navigator.mediaDevices.getUserMedia({
    audio: { deviceId: { exact: deviceId }, echoCancellation: false, noiseSuppression: false, autoGainControl: false },
  });
}

interface Graph {
  ctx: AudioContext;
  streams: MediaStream[];
  merger: ChannelMergerNode;
  /** Between your microphone and the recording: 1 to record you, 0 when muted. The meter reads before it. */
  gate: GainNode;
  levels(): Levels;
  close(): Promise<void>;
}

/** Both inputs, open, merged left/right, with a meter on each. */
async function openGraph(choice: DeviceChoice): Promise<Graph> {
  const mic = await open(choice.micId);
  const streams = [mic];
  // No call input ("just this microphone": an in-person meeting, or no BlackHole): the right channel stays silent.
  if (choice.callId) {
    try {
      streams.push(await open(choice.callId));
    } catch (e) {
      mic.getTracks().forEach((t) => t.stop());
      throw e;
    }
  }
  const ctx = new AudioContext();
  const merger = ctx.createChannelMerger(2);
  const gate = ctx.createGain();
  gate.connect(merger, 0, 0);
  const meters = streams.map((stream, side) => {
    const source = ctx.createMediaStreamSource(stream);
    if (side === 0) source.connect(gate);
    else source.connect(merger, 0, side);
    const meter = ctx.createAnalyser();
    meter.fftSize = 1024;
    source.connect(meter);
    return meter;
  });
  const buffer = new Float32Array(1024);
  const level = (meter: AnalyserNode) => {
    meter.getFloatTimeDomainData(buffer);
    let sum = 0;
    for (const v of buffer) sum += v * v;
    const db = 10 * Math.log10(sum / buffer.length + 1e-12);
    return Math.min(1, Math.max(0, (db + 60) / 60));
  };
  let closed = false;
  return {
    ctx,
    streams,
    merger,
    gate,
    levels: () => (closed ? { you: 0, call: 0 } : { you: level(meters[0]), call: meters[1] ? level(meters[1]) : 0 }),
    async close() {
      if (closed) return;
      closed = true;
      streams.forEach((s) => s.getTracks().forEach((t) => t.stop()));
      await ctx.close().catch(() => undefined);
    },
  };
}

/** Opens both inputs and only shows their levels: the dialog's Test. */
export async function preview(choice: DeviceChoice): Promise<Preview> {
  const graph = await openGraph(choice);
  return { levels: graph.levels, stop: () => void graph.close() };
}

// Hands each block of both channels to the page as it is heard. A Blob URL, so the build needs no extra file.
const TAP = `
registerProcessor("ollo-tap", class extends AudioWorkletProcessor {
  process(inputs) {
    const input = inputs[0];
    if (input && input.length > 0) {
      const left = input[0], right = input[1] || input[0];
      this.port.postMessage([left.slice(), right.slice()]);
    }
    return true;
  }
});`;

export async function startCapture(
  choice: DeviceChoice,
  onPiece: (piece: Blob) => void,
  onLive: (piece: LivePiece) => void,
  onLost: (why: string) => void,
): Promise<Capture> {
  const graph = await openGraph(choice);
  const { ctx, merger, streams } = graph;
  const out = ctx.createMediaStreamDestination();
  out.channelCount = 2;
  merger.connect(out);

  // Live pieces: the same two sides, cut to 16 kHz. Live text is a preview; if this part fails, recording goes on.
  try {
    const url = URL.createObjectURL(new Blob([TAP], { type: "text/javascript" }));
    await ctx.audioWorklet.addModule(url);
    URL.revokeObjectURL(url);
    const tap = new AudioWorkletNode(ctx, "ollo-tap", { numberOfInputs: 1, numberOfOutputs: 1, channelCount: 2, channelCountMode: "explicit" });
    const mute = ctx.createGain();
    mute.gain.value = 0;
    merger.connect(tap);
    tap.connect(mute).connect(ctx.destination);
    const resample = new Resampler(ctx.sampleRate, LIVE_RATE);
    tap.port.onmessage = (e: MessageEvent<[Float32Array, Float32Array]>) => {
      const piece = resample.push(e.data[0], e.data[1]);
      if (piece) onLive(piece);
    };
  } catch (e) {
    console.warn("live transcription's audio tap could not start", e);
  }

  const mime = MIMES.find((m) => MediaRecorder.isTypeSupported(m)) ?? "";
  const recorder = new MediaRecorder(out.stream, mime ? { mimeType: mime, audioBitsPerSecond: 128_000 } : undefined);
  recorder.ondataavailable = (e) => {
    if (e.data.size > 0) onPiece(e.data);
  };
  const stopped = new Promise<void>((resolve) => {
    recorder.onstop = () => resolve();
  });
  recorder.onerror = () => onLost("The browser stopped the recording.");
  streams.forEach((stream, side) =>
    stream.getAudioTracks().forEach((track) => {
      track.onended = () => onLost(side === 0 ? "Your microphone went away." : "The call's input (BlackHole) went away.");
    }),
  );
  recorder.start(4000);

  let ended = false;
  return {
    mime: recorder.mimeType || mime || "audio/ogg",
    levels: graph.levels,
    setMuted(muted: boolean) {
      // A short ramp, so muting doesn't click.
      graph.gate.gain.setTargetAtTime(muted ? 0 : 1, ctx.currentTime, 0.015);
    },
    async stop() {
      if (ended) return;
      ended = true;
      if (recorder.state !== "inactive") recorder.stop();
      await stopped;
      await graph.close();
    },
  };
}

/** Cuts both sides from the context's rate to 16 kHz (averaging each output sample's span) and hands out whole seconds. */
class Resampler {
  private readonly step: number;
  private readonly left: number[] = [];
  private readonly right: number[] = [];
  private position = 0;
  private sumL = 0;
  private sumR = 0;
  private count = 0;

  constructor(from: number, private readonly to: number) {
    this.step = from / to;
  }

  push(left: Float32Array, right: Float32Array): LivePiece | null {
    for (let i = 0; i < left.length; i++) {
      this.sumL += left[i];
      this.sumR += right[i];
      this.count++;
      this.position++;
      if (this.position >= this.step) {
        this.position -= this.step;
        this.left.push(this.sumL / this.count);
        this.right.push(this.sumR / this.count);
        this.sumL = this.sumR = this.count = 0;
      }
    }
    if (this.left.length < this.to) return null;
    const n = this.to;
    const pcm = new Int16Array(n * 2);
    for (let i = 0; i < n; i++) {
      pcm[i] = clamp(this.left[i]);
      pcm[n + i] = clamp(this.right[i]);
    }
    this.left.splice(0, n);
    this.right.splice(0, n);
    return pcm.buffer;
  }
}

function clamp(v: number): number {
  return Math.max(-32768, Math.min(32767, Math.round(v * 32767)));
}

const CHOICE = "ollo.recorder.devices";

export function savedChoice(): DeviceChoice | null {
  try {
    const raw = window.localStorage.getItem(CHOICE);
    return raw ? (JSON.parse(raw) as DeviceChoice) : null;
  } catch {
    return null;
  }
}

export function saveChoice(choice: DeviceChoice): void {
  try {
    window.localStorage.setItem(CHOICE, JSON.stringify(choice));
  } catch {
    // Asked again next time.
  }
}
