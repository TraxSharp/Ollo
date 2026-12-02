import type { TimelineResult } from "./trax/index.g";

export type Meeting = TimelineResult["meetings"][number];
export type Project = TimelineResult["projects"][number];

/** When the meeting happened: when it was recorded, or when it was announced if that is not known. */
export function when(m: Meeting): Date {
  return new Date(m.recordedAt ?? m.announcedAt);
}

/** A transcript's speaker label (or an action item's owner) as the user named it in this meeting. */
export function speakerName(m: Pick<Meeting, "speakerNames"> | undefined, label: string): string {
  return m?.speakerNames.find((n) => n.label === label)?.name ?? label;
}

export function title(m: Meeting): string {
  return m.title ?? m.fileName.replace(/\.[^.]+$/, "");
}

export function duration(seconds: number | null): string | null {
  if (seconds == null) return null;
  const total = Math.round(seconds);
  const h = Math.floor(total / 3600);
  const min = Math.floor((total % 3600) / 60);
  if (h > 0) return `${h} h ${min} min`;
  if (min > 0) return `${min} min`;
  return `${total} s`;
}

export function clock(seconds: number): string {
  const s = Math.floor(seconds);
  const h = Math.floor(s / 3600);
  const m = Math.floor((s % 3600) / 60);
  const ss = String(s % 60).padStart(2, "0");
  return h > 0 ? `${h}:${String(m).padStart(2, "0")}:${ss}` : `${m}:${ss}`;
}

const dayFormat = new Intl.DateTimeFormat(undefined, { weekday: "long", month: "long", day: "numeric" });
const dayFormatYear = new Intl.DateTimeFormat(undefined, { weekday: "long", month: "long", day: "numeric", year: "numeric" });
const monthFormat = new Intl.DateTimeFormat(undefined, { month: "long", year: "numeric" });
const timeFormat = new Intl.DateTimeFormat(undefined, { hour: "numeric", minute: "2-digit" });

export function dayKey(d: Date): string {
  return `${d.getFullYear()}-${d.getMonth()}-${d.getDate()}`;
}

export function monthKey(d: Date): string {
  return `${d.getFullYear()}-${d.getMonth()}`;
}

export function dayLabel(d: Date, now = new Date()): string {
  const today = new Date(now.getFullYear(), now.getMonth(), now.getDate());
  const that = new Date(d.getFullYear(), d.getMonth(), d.getDate());
  const days = Math.round((today.getTime() - that.getTime()) / 86_400_000);
  if (days === 0) return "Today";
  if (days === 1) return "Yesterday";
  return d.getFullYear() === now.getFullYear() ? dayFormat.format(d) : dayFormatYear.format(d);
}

export const monthLabel = (d: Date) => monthFormat.format(d);
export const timeLabel = (d: Date) => timeFormat.format(d);

/** An ISO instant as the value of an <input type="datetime-local">, in this browser's time zone. */
export function toLocalInput(iso: string | null): string {
  if (!iso) return "";
  const d = new Date(iso);
  const p = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`;
}

export function fromLocalInput(value: string): string | null {
  if (!value) return null;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

/** States in which the meeting has a transcript to read. */
export function hasTranscript(state: string): boolean {
  return ["Transcribed", "Summarizing", "Summarized", "SummarizeFailed"].includes(state);
}

/** What the model link's state means for summaries. */
export function modelLabel(state: string): { text: string; tone: "busy" | "done" | "bad" | "quiet" } {
  switch (state) {
    case "Available":
      return { text: "Summaries: ready", tone: "done" };
    case "Busy":
      return { text: "Summaries: working", tone: "busy" };
    case "Unavailable":
      return { text: "Summaries: off (AI app not answering)", tone: "bad" };
    default:
      return { text: "Summaries: checking…", tone: "quiet" };
  }
}

/** The sidebar's transcription line, beside the summaries one: shown only while the speech tools are missing. */
export function speechToolsLine(ready: boolean): { role: string; state: string } | null {
  return ready ? null : { role: "Transcription", state: "speech tools not downloaded" };
}

/**
 * How to get the speech tools: in the Mac app, a button opens Settings → AI Models, so this only says what it does; in
 * a browser (the Mac's own Ollo, opened from the app), where to go in the app.
 */
export function speechToolsHelp(app: boolean): string {
  return app
    ? "Download them in Settings → AI Models…"
    : "Download them in the Ollo app: Settings → AI Models → Download…";
}

/** Why there is no live text, from startLive's problem. Without the speech tools the recording still goes on. */
export function liveRefusal(problem: string): string {
  return problem === "NO_SPEECH_TOOLS"
    ? "No live text: the speech tools aren't downloaded yet. The recording is kept and transcribed once they are."
    : `The app refused live text (${problem}).`;
}

/** "just now", "5 min ago", "3 h ago", or the date. */
export function ago(iso: string | null | undefined, now = Date.now()): string {
  if (!iso) return "never";
  const s = Math.max(0, Math.round((now - new Date(iso).getTime()) / 1000));
  if (s < 45) return "just now";
  if (s < 3600) return `${Math.round(s / 60)} min ago`;
  if (s < 86400) return `${Math.round(s / 3600)} h ago`;
  return new Date(iso).toLocaleDateString();
}

/** What a meeting's state means to the user, and whether it is still moving. */
export function stateLabel(state: string): { text: string; tone: "busy" | "done" | "bad" | "quiet" } {
  switch (state) {
    case "Announced":
      return { text: "Arriving", tone: "busy" };
    case "WaitingForTools":
      return { text: "Waiting for speech tools", tone: "quiet" };
    case "Transcribing":
      return { text: "Transcribing", tone: "busy" };
    case "Transcribed":
      return { text: "Transcribed", tone: "done" };
    case "Summarizing":
      return { text: "Summarizing", tone: "busy" };
    case "Summarized":
      return { text: "Summarized", tone: "done" };
    case "SummarizeFailed":
      return { text: "Summary failed", tone: "bad" };
    case "TranscribeFailed":
      return { text: "Failed", tone: "bad" };
    case "Cancelled":
      return { text: "Cancelled", tone: "bad" };
    case "Discarded":
      return { text: "Discarded", tone: "quiet" };
    case "Restoring":
    case "RestoringTranscript":
      return { text: "Importing", tone: "busy" };
    default:
      return { text: state, tone: "quiet" };
  }
}

const problems: Record<string, string> = {
  BAD_TITLE: "That title is too long (120 characters at most).",
  BAD_TAG: "A tag can be 30 characters at most.",
  TOO_MANY_TAGS: "A meeting can have 20 tags at most.",
  BAD_NOTES: "The notes are too long (20,000 characters at most).",
  NO_PROJECT: "That project no longer exists.",
  PROJECT_ARCHIVED: "That project is archived. Restore it first.",
  NO_MEETING: "This meeting no longer exists.",
  BAD_NAME: "A project needs a name of 60 characters at most.",
  NO_TRANSITION: "That can't be done in the meeting's current state.",
  CONFLICT: "Someone else changed this at the same moment. Try again.",
  MODEL_UNAVAILABLE: "The model server isn't answering, or the model isn't loaded. The summary starts once it is.",
  MODEL_BUSY: "Another summary is being made. Try again in a minute.",
  LOCAL_ONLY_UNAVAILABLE: "Local only: no local model connected. This project keeps its meetings off the cloud model, so it waits for your own model server.",
  NOT_SET_UP: "The vault isn't connected to a git repo yet. Connect one in the Mac app's Settings → Notes & Sync.",
  SYNCING: "A sync is already under way.",
  BAD_SIZE: "The upload's size didn't match the recording. Retry.",
  HASH_MISMATCH: "The upload arrived damaged. Retry.",
  NOT_IN_INTAKE: "The app doesn't have the upload. Retry.",
  TRAX_AUTHORIZATION: "The app refused the key. Sign in again.",
  BAD_SPEAKER: "A speaker's name can be 60 characters at most, without * [ or ].",
  TOO_MANY_SPEAKERS: "A meeting can have 30 named speakers at most.",
  BAD_RULE: "A correction's words can be 100 characters at most.",
  TOO_MANY_RULES: "There can be 200 corrections at most.",
  BAD_MARK: "A note can be 2,000 characters at most.",
  TOO_MANY_MARKS: "A meeting can have 200 notes at most.",
  BAD_QUESTION: "Ask a question of 3 to 500 characters.",
  NO_MEETINGS: "There are no transcribed meetings to answer from yet.",
  MODEL_FAILED: "The model server couldn't answer. Try again, or check it's running.",
  NO_TYPE: "That meeting type no longer exists.",
  BAD_TYPE_NAME:
    "Each type needs its own name of 40 characters at most, not a built-in type's, and not a heading the note uses (Summary, Decisions…).",
  NO_SECTIONS: "A type needs at least one section.",
  TOO_MANY_SECTIONS: "A type can have 8 sections at most.",
  BAD_SECTION: "Each section needs its own name of 40 characters at most, and what goes there in 300 characters at most.",
  TOO_MANY_TYPES: "There can be 30 types of your own at most.",
};

export function problemText(code: string): string {
  return problems[code] ?? `Refused (${code}).`;
}

/** A stable colour for a project or speaker, from a small palette that reads in light and dark. */
export function hue(seed: string): number {
  let h = 0;
  for (let i = 0; i < seed.length; i++) h = (h * 31 + seed.charCodeAt(i)) >>> 0;
  return [212, 152, 32, 280, 350, 190, 100, 250][h % 8];
}
