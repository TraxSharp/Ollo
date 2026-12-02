// The live agenda: the TypeScript twin of src/Ollo/Live/Agenda/LiveAgendaView.cs and the records beside it (AgendaItem,
// AgendaSection, LiveTalk, LiveCatchUp, EarlierMeetingRef). The server owns the agenda and sends it whole as `agenda` in
// every live answer (POST /live/{id}/audio, GET /live/{id}/lines, and the agenda routes in agendaApi.ts); the page and
// the Mac app's floating panel (/?view=live-panel) only show it and send what you do. The two files change together.
//
// Only types and pure helpers here (no fetch, no window), so `node --test` can read it.

/** An earlier meeting of the project, to link to (`/?meeting=<sha256>`). */
export interface EarlierMeetingRef {
  sha256: string;
  title: string;
  /** ISO 8601. */
  date: string;
}

export type AgendaKind = "question" | "brief" | "action" | "decision" | "section" | "recall" | "reversal";

/** One item of the live agenda. */
export interface AgendaItem {
  /** Unique within the recording: what POST /live/{id}/agenda/{item} names. */
  id: string;
  kind: AgendaKind;
  /** The lines it was raised in (question, action, decision, section), the Brief's task, or the earlier item (recall, reversal). */
  text: string;
  /** Seconds from Record where it came up; null for a Brief item not mentioned yet. */
  at: number | null;
  /**
   * question: Open | Answered | Dropped. brief: Open | Done | Progressed | Blocked. action: Pending | You | SomeoneElse |
   * Unclear. decision, section, recall: Found. reversal: Reverses.
   */
  status: string;
  /** Seconds from Record where the status last changed; else null. */
  statusAt: number | null;
  /** brief: who owns the task. */
  owner?: string | null;
  /** section: the section's name. */
  section?: string | null;
  /** brief, recall, reversal: the earlier meeting. */
  from?: EarlierMeetingRef | null;
  /** recall, reversal: the lines said now that brought it up. */
  now?: string | null;
  /** 0 to 1. */
  probability: number;
  /** Kept with `y`; dismissed ones (`n`) are not sent at all. */
  kept: boolean;
}

export interface AgendaSection {
  name: string;
  items: AgendaItem[];
}

/** Seconds of speech on each side so far, and their shares (0 to 1). */
export interface LiveTalk {
  you: number;
  call: number;
  youShare: number;
  callShare: number;
  /** A quiet note after 3 minutes of you talking without the call side; null otherwise or with talk notes off. */
  note?: string | null;
}

/** "Catch me up": a recap of the stretch from `from` to `to` (seconds from Record). */
export interface LiveCatchUp {
  from: number;
  to: number;
  pending: boolean;
  recap?: string | null;
  /** WAITING_FOR_MODEL while pending; FAILED or NOTHING_SAID once done. */
  problem?: string | null;
}

export interface LiveAgendaView {
  on: boolean;
  talkNotes: boolean;
  projectKey?: string | null;
  meetingType?: string | null;
  /** ISO 8601, when the page knows the calendar event's end. */
  endsAt?: string | null;
  /** "Wrap up" pressed, or the event ends within 5 minutes: "Not discussed yet" is emphasised. */
  wrapUp: boolean;
  /** Open first, then answered and dropped ones, latest first. */
  questions: AgendaItem[];
  /** Open, progressed and blocked first, done ones last. */
  brief: AgendaItem[];
  actions: AgendaItem[];
  decisions: AgendaItem[];
  sections: AgendaSection[];
  /** recall and reversal cards, latest first. */
  recalls: AgendaItem[];
  /** Brief items never mentioned and questions still open: the same items as in their lists. */
  notDiscussed: AgendaItem[];
  talk?: LiveTalk | null;
  catchUp?: LiveCatchUp | null;
}

/** What POST /live/{id}/agenda takes: only the properties sent change. */
export interface AgendaSettings {
  on?: boolean;
  talkNotes?: boolean;
  projectKey?: string | null;
  meetingType?: string | null;
  endsAt?: string | null;
  wrapUp?: boolean;
}

// --- This browser's settings (Settings → Recording), on by default ---

export const AGENDA_KEY = "ollo.liveAgenda";
export const TALK_NOTES_KEY = "ollo.talkNotes";

type Store = Pick<Storage, "getItem" | "setItem"> | null;

/** The live agenda and talk-time notes switches, as this browser keeps them; both on unless turned off. */
export function readAgendaPrefs(store: Store): { on: boolean; talkNotes: boolean } {
  const read = (key: string) => {
    try {
      return store?.getItem(key) !== "off";
    } catch {
      return true;
    }
  };
  return { on: read(AGENDA_KEY), talkNotes: read(TALK_NOTES_KEY) };
}

export function writeAgendaPref(store: Store, key: typeof AGENDA_KEY | typeof TALK_NOTES_KEY, on: boolean): void {
  try {
    store?.setItem(key, on ? "on" : "off");
  } catch {
    // Not remembered past this visit.
  }
}

// --- Showing it ---

/** "Catch me up" since: the last 5 or 10 minutes, or the start. */
export type CatchUpSince = "5" | "10" | "start";

/** The second to recap from, given the newest line's end. */
export function catchUpFrom(since: CatchUpSince, lastEnd: number): number {
  if (since === "start") return 0;
  return Math.max(0, lastEnd - Number(since) * 60);
}

export function clock(seconds: number): string {
  const t = Math.max(0, Math.floor(seconds));
  return `${Math.floor(t / 60)}:${String(t % 60).padStart(2, "0")}`;
}

/** "You 62% · Call 38%", or null before anyone spoke. */
export function talkLine(talk: LiveTalk | null | undefined): string | null {
  if (!talk || talk.you + talk.call <= 0) return null;
  return `You ${Math.round(talk.youShare * 100)}% · Call ${Math.round(talk.callShare * 100)}%`;
}

/** How a task taken on live is introduced. */
export function actionLead(status: string): string {
  switch (status) {
    case "You":
      return "You took on";
    case "SomeoneElse":
      return "Someone else took on";
    default:
      return "Taken on";
  }
}

const statusWords: Record<string, string> = {
  Answered: "answered",
  Dropped: "set aside",
  Done: "done",
  Progressed: "progressed",
  Blocked: "blocked",
};

/** A short word for an item's status, or null when there's nothing to say (open, found). */
export function statusWord(status: string): string | null {
  return statusWords[status] ?? null;
}

/** "Changes the decision of 12 Nov" for a reversal card. */
export function reversalLead(date: string, locale?: string): string {
  return `Changes the decision of ${new Date(date).toLocaleDateString(locale, { day: "numeric", month: "short" })}`;
}

/** Every item the agenda shows, in the order the keyboard moves through them (Not discussed yet last, not repeated). */
export function agendaOrder(a: LiveAgendaView): AgendaItem[] {
  const seen = new Set<string>();
  const out: AgendaItem[] = [];
  const lists = [a.recalls, a.questions, a.brief, a.actions, a.decisions, ...a.sections.map((s) => s.items), a.notDiscussed];
  for (const list of lists)
    for (const item of list)
      if (!seen.has(item.id)) {
        seen.add(item.id);
        out.push(item);
      }
  return out;
}

/** The next item's id after a move (j/k, arrows), staying at the ends; the first one when nothing is focused. */
export function moveFocus(ids: readonly string[], current: string | null, step: 1 | -1): string | null {
  if (ids.length === 0) return null;
  const at = current === null ? -1 : ids.indexOf(current);
  if (at < 0) return step === 1 ? ids[0] : ids[ids.length - 1];
  return ids[Math.min(ids.length - 1, Math.max(0, at + step))];
}

/** Whether the agenda has anything to show at all. */
export function agendaEmpty(a: LiveAgendaView): boolean {
  return agendaOrder(a).length === 0 && !a.catchUp && !talkLine(a.talk);
}
