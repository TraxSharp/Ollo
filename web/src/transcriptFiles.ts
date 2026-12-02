// The transcript as files: plain text, and subtitles (.srt, .vtt) timed from the transcript's own lines.
// Speakers come in already named, and the text already corrected (the server applies the rules when it's read).
// Pure, so node --test reads it as it is.
import type { Turn } from "./richText.ts";

/** A transcript line with its times in seconds from the start of the recording. */
export type Cue = { start: number; end: number; speaker: string; text: string };

function parts(seconds: number) {
  const ms = Math.max(0, Math.round(seconds * 1000));
  const p = (n: number, w = 2) => String(n).padStart(w, "0");
  return {
    hms: `${p(Math.floor(ms / 3_600_000))}:${p(Math.floor(ms / 60_000) % 60)}:${p(Math.floor(ms / 1000) % 60)}`,
    ms: p(ms % 1000, 3),
  };
}

/** 01:02:03,456: SubRip's time. */
export function srtTime(seconds: number): string {
  const t = parts(seconds);
  return `${t.hms},${t.ms}`;
}

/** 01:02:03.456: WebVTT's time. */
export function vttTime(seconds: number): string {
  const t = parts(seconds);
  return `${t.hms}.${t.ms}`;
}

/** The lines worth a cue: with text, on one line each, and lasting at least a moment. */
function cuesOf(cues: readonly Cue[]): Cue[] {
  return cues
    .map((c) => ({ ...c, text: c.text.replace(/\s+/g, " ").trim(), speaker: c.speaker.replace(/\s+/g, " ").trim() }))
    .filter((c) => c.text)
    .map((c) => ({ ...c, start: Math.max(0, c.start), end: Math.max(c.end, Math.max(0, c.start) + 0.5) }));
}

export function toSrt(cues: readonly Cue[]): string {
  return cuesOf(cues)
    .map((c, i) => `${i + 1}\n${srtTime(c.start)} --> ${srtTime(c.end)}\n${c.speaker}: ${c.text}\n`)
    .join("\n");
}

/** Cue text in WebVTT can't hold &, < or > as they are (nor "-->", which this escapes too). */
const vttEscape = (s: string) => s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");

export function toVtt(cues: readonly Cue[]): string {
  const body = cuesOf(cues)
    .map((c) => `${vttTime(c.start)} --> ${vttTime(c.end)}\n<v ${vttEscape(c.speaker)}>${vttEscape(c.text)}\n`)
    .join("\n");
  return `WEBVTT\n\n${body}`;
}

/** The transcript as plain text: a speaker and time, then what they said, a blank line between turns. */
export function toText(title: string, when: string, turns: readonly Turn[]): string {
  return `${title}\n${when}\n\n${turns.map((t) => `${t.speaker} [${t.at}]\n${t.text}\n`).join("\n")}`;
}
