// Records two inputs into one two-channel file: your microphone on the left, the call on the right. The call is
// either BlackHole (which your call app's Multi-Output Device feeds), or, in the Mac app, everything the Mac plays:
// the app hears it through a Core Audio tap and sends it here in pieces (SYSTEM_CALL, below). Kept apart, so the app can tell your turns from everyone else's. The same
// two sides also go out as 16 kHz pieces, once a second, for live transcription.
//
// Firefox has no tab or app audio capture, so the call comes in as a second microphone; Firefox opens several
// microphones at once. Both are opened raw: no echo cancelling (you wear headphones, and it would eat the call), no
// noise suppression, no automatic gain (it pushed the microphone into clipping).
import { closingOnThrow } from "./guard";
import { pickMime } from "./mime";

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

const LIVE_RATE = 16000;

export function supported(): boolean {
  return (
    typeof navigator !== "undefined" &&
    !!navigator.mediaDevices?.getUserMedia &&
    typeof MediaRecorder !== "undefined" &&
    typeof AudioContext !== "undefined"
  );
}

export function isCallDevice(d: MediaDeviceInfo): boolean {
  return /blackhole/i.test(d.label);
}

/** The call's side from the Mac app instead of an input: everything this Mac plays, with nothing to install. */
export const SYSTEM_CALL = "ollo:system";

declare global {
  interface Window {
    /** From the Mac app's Settings → Recording: the microphone's name, and the call side ("system", "none" or a name). */
    olloRecording?: { mic: string; call: string };
    olloSystemAudio?: (base64: string, rate: number) => void;
    olloSystemAudioFailed?: (why: string) => void;
  }
}

/** Whether the Mac app can record what this Mac plays (macOS 14.4 and later). */
export function systemAudioAvailable(): boolean {
  return !!window.olloApp?.systemAudio;
}

/**
 * The Mac app's choices (Settings → Recording) as this page's inputs, matched by name; null when there are none, or
 * the microphone or the call input isn't connected (then the page asks).
 */
export async function choiceFromApp(): Promise<DeviceChoice | null> {
  const chosen = window.olloRecording;
  if (!chosen) return null;
  const found = await listInputs();
  const named = (name: string) => found.find((d) => d.label === name) ?? found.find((d) => d.label && (d.label.includes(name) || name.includes(d.label)));
  const mic = chosen.mic ? named(chosen.mic) : found.find((d) => !isCallDevice(d));
  if (!mic) return null;
  if (chosen.call === "none") return { micId: mic.deviceId, micLabel: mic.label, callId: "", callLabel: "" };
  if (chosen.call === "system")
    return systemAudioAvailable() ? { micId: mic.deviceId, micLabel: mic.label, callId: SYSTEM_CALL, callLabel: "Everything this Mac plays" } : null;
  const call = named(chosen.call);
  return call ? { micId: mic.deviceId, micLabel: mic.label, callId: call.deviceId, callLabel: call.label } : null;
}

function tellAppAudio(want: "start" | "stop"): void {
  window.webkit?.messageHandlers?.ollo?.postMessage({ systemAudio: want });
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
  /** Set by startCapture: the app couldn't record what this Mac plays. */
  onLost?: (why: string) => void;
  merger: ChannelMergerNode;
  /** Between your microphone and the recording: 1 to record you, 0 when muted. The meter reads before it. */
  gate: GainNode;
  levels(): Levels;
  close(): Promise<void>;
}

/** Both inputs, open, merged left/right, with a meter on each. */
async function openGraph(choice: DeviceChoice): Promise<Graph> {
  const system = choice.callId === SYSTEM_CALL;
  const streams = await openInputs(choice, system);
  let ctx: AudioContext | null = null;
  let tapping = false;
  let closed = false;
  // Everything opened so far, closed once: by the graph's close(), or by a setup step that throws.
  const release = async () => {
    if (closed) return;
    closed = true;
    if (tapping) {
      tellAppAudio("stop");
      window.olloSystemAudio = undefined;
      window.olloSystemAudioFailed = undefined;
    }
    streams.forEach((s) => s.getTracks().forEach((t) => t.stop()));
    await ctx?.close().catch(() => undefined);
  };
  return closingOnThrow(release, async () => {
    const audio = new AudioContext();
    ctx = audio;
    // Without the worklets live text is off, but a BlackHole or microphone recording goes on; the Mac's sound needs one.
    await loadWorklets(audio).catch((e: unknown) => {
      if (system) throw e;
      console.warn("the page's audio worklets could not load", e);
    });
    const merger = audio.createChannelMerger(2);
    const gate = audio.createGain();
    gate.connect(merger, 0, 0);
    const sources: AudioNode[] = streams.map((stream) => audio.createMediaStreamSource(stream));
    let graph: Graph | null = null;
    if (system) {
      // The app's pieces, played into the right channel, kept in step with the microphone (SYSTEM below).
      const node = new AudioWorkletNode(audio, "ollo-system", { numberOfInputs: 0, numberOfOutputs: 1, outputChannelCount: [1] });
      window.olloSystemAudio = (base64, rate) => {
        const bytes = Uint8Array.from(atob(base64), (c) => c.charCodeAt(0));
        node.port.postMessage({ pcm: new Int16Array(bytes.buffer), rate });
      };
      window.olloSystemAudioFailed = (why) => graph?.onLost?.(why);
      tapping = true;
      tellAppAudio("start");
      sources.push(node);
    }
    const meters = sources.map((source, side) => {
      if (side === 0) source.connect(gate);
      else source.connect(merger, 0, side);
      const meter = audio.createAnalyser();
      meter.fftSize = 1024;
      source.connect(meter);
      return meter;
    });
    graph = {
      ctx: audio,
      streams,
      merger,
      gate,
      levels: () => (closed ? { you: 0, call: 0 } : { you: level(meters[0]), call: meters[1] ? level(meters[1]) : 0 }),
      close: release,
    };
    return graph;
  });
}

/** Your microphone, and the call's input when it is one (not the Mac's sound, which the app sends). */
async function openInputs(choice: DeviceChoice, system: boolean): Promise<MediaStream[]> {
  const mic = await open(choice.micId);
  // No call input ("just this microphone": an in-person meeting, or no BlackHole): the right channel stays silent.
  if (!choice.callId || system) return [mic];
  try {
    return [mic, await open(choice.callId)];
  } catch (e) {
    mic.getTracks().forEach((t) => t.stop());
    throw e;
  }
}

const meterBuffer = new Float32Array(1024);

/** A meter's loudness right now, 0–1 (-60 dB to 0 dB). */
function level(meter: AnalyserNode): number {
  meter.getFloatTimeDomainData(meterBuffer);
  let sum = 0;
  for (const v of meterBuffer) sum += v * v;
  const db = 10 * Math.log10(sum / meterBuffer.length + 1e-12);
  return Math.min(1, Math.max(0, (db + 60) / 60));
}

/** Opens both inputs and only shows their levels: the dialog's Test. */
export async function preview(choice: DeviceChoice): Promise<Preview> {
  const graph = await openGraph(choice);
  return { levels: graph.levels, stop: () => void graph.close() };
}

// The page's two audio worklets, from a Blob URL so the build needs no extra file:
// - ollo-tap hands each block of both channels to the page as it is heard (live transcription);
// - ollo-system plays the Mac app's pieces of what this Mac plays. They arrive on the app's clock, not this
//   context's, so it keeps about 150 ms in hand and reads a touch faster or slower to stay there: the two sides stay
//   in step through a long meeting instead of drifting apart. Until enough has arrived, and on a gap, it is silent.
const WORKLETS = `
registerProcessor("ollo-tap", class extends AudioWorkletProcessor {
  process(inputs) {
    const input = inputs[0];
    if (input && input.length > 0) {
      const left = input[0], right = input[1] || input[0];
      this.port.postMessage([left.slice(), right.slice()]);
    }
    return true;
  }
});
registerProcessor("ollo-system", class extends AudioWorkletProcessor {
  constructor() {
    super();
    this.buf = new Float32Array(48000 * 8);
    this.w = 0;
    this.r = 0;
    this.rate = 48000;
    this.playing = false;
    this.port.onmessage = (e) => {
      const { pcm, rate } = e.data;
      this.rate = rate;
      const n = this.buf.length;
      for (let i = 0; i < pcm.length; i++) this.buf[(this.w + i) % n] = pcm[i] / 32768;
      this.w += pcm.length;
      if (this.w - this.r > n) this.r = this.w - n;
    };
  }
  process(inputs, outputs) {
    const out = outputs[0][0];
    const n = this.buf.length;
    const target = this.rate * 0.15;
    let have = this.w - this.r;
    if (!this.playing) {
      if (have < target) return true;
      this.playing = true;
    }
    if (have > this.rate) {
      this.r = this.w - target;
      have = target;
    }
    const adjust = Math.max(-0.003, Math.min(0.003, ((have - target) / target) * 0.003));
    const step = (this.rate / sampleRate) * (1 + adjust);
    for (let i = 0; i < out.length; i++) {
      if (this.w - this.r < 2) {
        this.playing = false;
        break;
      }
      const k = Math.floor(this.r), f = this.r - k;
      out[i] = this.buf[k % n] * (1 - f) + this.buf[(k + 1) % n] * f;
      this.r += step;
    }
    return true;
  }
});`;

async function loadWorklets(ctx: AudioContext): Promise<void> {
  const url = URL.createObjectURL(new Blob([WORKLETS], { type: "text/javascript" }));
  try {
    await ctx.audioWorklet.addModule(url);
  } finally {
    URL.revokeObjectURL(url);
  }
}

export async function startCapture(
  choice: DeviceChoice,
  onPiece: (piece: Blob) => void,
  onLive: (piece: LivePiece) => void,
  onLost: (why: string) => void,
): Promise<Capture> {
  const graph = await openGraph(choice);
  graph.onLost = onLost;
  return closingOnThrow(graph.close, () => record(graph, onPiece, onLive, onLost));
}

/** Records the open graph: the two-channel file in pieces, and the live pieces beside it. */
function record(graph: Graph, onPiece: (piece: Blob) => void, onLive: (piece: LivePiece) => void, onLost: (why: string) => void): Capture {
  const { ctx, merger, streams } = graph;
  const out = ctx.createMediaStreamDestination();
  out.channelCount = 2;
  merger.connect(out);

  // Live pieces: the same two sides, cut to 16 kHz. Live text is a preview; if this part fails, recording goes on.
  try {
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

  const mime = pickMime((m) => MediaRecorder.isTypeSupported(m));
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
