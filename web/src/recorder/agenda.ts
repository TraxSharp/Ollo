// The live agenda: the TypeScript twin of src/Ollo/Live/Agenda/LiveAgendaView.cs and the records beside it (AgendaItem,
// AgendaSection, LiveTalk, LiveCatchUp, EarlierMeetingRef, and src/Ollo/Context's ContextCard, ContextFacet, ContextNote,
// ContextQuestion, ContextOption). The server owns the agenda and sends it whole as `agenda` in
// every live answer (POST /live/{id}/audio, GET /live/{id}/lines, and the agenda routes in agendaApi.ts); the page's
// live view only shows it and sends what you do. The two files change together.
//
// Only types and pure helpers here (no fetch, no window), so `node --test` can read it.
import type { FiledWork } from "../filing";

import type { AgendaWaiting } from "./brief";

/** An earlier meeting of the project, to link to (`/?meeting=<sha256>`). */
export interface EarlierMeetingRef {
  sha256: string;
  title: string;
  /** ISO 8601. */
  date: string;
}

/** Something in a live session a meeting may settle: a review's thread, a spec's section, or a question. */
export interface SessionTarget {
  type: "thread" | "section" | "question";
  id: string;
  title: string;
  text: string;
  /** Only `open` ones may be contributed to. */
  state: string;
  options: ContextOption[];
}

/** A live working session on an item, as its source words it. */
export interface WorkSession {
  id: string;
  shape: "interview" | "review" | "spec" | "other";
  name: string;
  people: string[];
  waitsOn: string | null;
  url: string | null;
  joinable: boolean;
  /** Read once joined; empty before. */
  targets: SessionTarget[];
}

/** A card's live session, from one source, and whether this meeting joined it. */
export interface CardSession {
  source: string;
  sourceName: string;
  session: WorkSession;
  joined: boolean;
  /** Links to what was sent to it from this meeting. */
  sent: string[];
}

export type ContributionKind = "decision" | "answer" | "question" | "comment";

/** The kinds a contribution to this target may be: an answer only to a question. */
export function contributionKinds(target: SessionTarget | null): ContributionKind[] {
  return target?.type === "question" ? ["answer", "decision", "comment"] : ["decision", "question", "comment"];
}

/** Why a live session's join, leave or contribution didn't go through, in words. */
export function sessionProblem(problem: string | null | undefined, sourceName: string, message?: string | null): string {
  if (problem === "NO_TARGET") return "That was closed or changed meanwhile: the session shows it as it is now.";
  if (problem === "NOT_JOINED") return "Join the session first.";
  if (problem === "NOT_LISTED") return `${sourceName} doesn't list that session any more. Refresh the card.`;
  if (problem === "NO_SESSION") return "The recording has ended.";
  if (problem === "BAD_CONTRIBUTION") return "Write something first (4,000 characters at most).";
  if (problem === "KEEPS_LOCAL") return "This project keeps its meetings on this Mac.";
  if (problem === "FAILED") return `${sourceName} didn't take it${message ? `: ${message}` : "."}`;
  return "Couldn't reach it. Try again.";
}

/** A question asked in the meeting about a card ("did that fix pass CI?"), and what its sources said then. */
export interface ContextReply {
  asked: string;
  /** Checks | Review | State | Assignee. */
  aspect: string;
  /** "GitHub: Checks: 2 failing", each source's after the other. */
  text: string;
  /** Seconds from Record where it was asked. */
  at: number;
}

/** An action item of an earlier meeting: whose (a speaker's name, or You), what, and whether it was ticked done. */
export interface PastAction {
  owner: string;
  task: string;
  done: boolean;
}

/** An earlier meeting that named a card's issue or pull request, and what it decided and who took what on there. */
export interface PastMeeting {
  from: EarlierMeetingRef;
  decisions: string[];
  actions: PastAction[];
}

/** What an earlier meeting said about a card, in one line ("Decided: sessions; Sam: the test (done)"); empty when nothing was said near its mention. */
export function pastSaid(past: Pick<PastMeeting, "decisions" | "actions">): string {
  return [...past.decisions.map((d) => `Decided: ${d}`), ...past.actions.map((a) => `${a.owner}: ${a.task}${a.done ? " (done)" : ""}`)].join("; ");
}

export type AgendaKind = "question" | "brief" | "action" | "decision" | "section" | "recall" | "reversal" | "context";

/** One detail of a source's view: `Checks: failing`, with a link where there is one. */
export interface ContextNote {
  label: string;
  text: string;
  url?: string | null;
}

/** An answer a source's question offers. */
export interface ContextOption {
  label: string;
  description?: string | null;
  recommended: boolean;
}

/** A question a source waits on a person to answer (a design review's), which the meeting may settle. */
export interface ContextQuestion {
  /** Opaque: the server takes it back to the source. */
  id: string;
  /** What asked it, in the source's words (`design review`). */
  asker?: string | null;
  text: string;
  /** The answers offered when it asks one thing; empty: it takes words, or see `parts`. */
  options: ContextOption[];
  /** When it asks several things at once (a session's picker): each, answered together, in order. */
  parts?: ContextQuestionPart[];
}

/** One of several things a question asks at once. */
export interface ContextQuestionPart {
  text: string;
  header?: string | null;
  multiSelect: boolean;
  options: ContextOption[];
}

/** An answer to a question or one of its parts: options chosen by label, and/or your own words. */
export interface ContextAnswer {
  selected: string[];
  other?: string | null;
}

/**
 * What the meeting seems to have settled for a source's waiting question: the option the room agreed on, or (for one
 * that takes words) what was said that answers it. Nothing is sent until you press it.
 */
export interface ContextSuggestion {
  source: string;
  /** The question's id: shown only while it is still the question waiting. */
  question: string;
  option?: string | null;
  words?: string | null;
  confidence: number;
  at: number;
}

/** Why a source has nothing: it doesn't know it, its sign-in was refused or ran out, or it failed. */
export type ContextProblem = "NOT_FOUND" | "SIGN_IN" | "FAILED";

/** One source's view of an issue or pull request. */
export interface ContextFacet {
  /** The source's key: `github`, `server:tracker.example.org`. */
  source: string;
  /** GitHub, Tracker. */
  sourceName: string;
  kind?: "issue" | "pullRequest" | null;
  title?: string | null;
  /** As the source puts it: OPEN, CLOSED, MERGED, DRAFT, or the source's own word (Review). */
  state?: string | null;
  url?: string | null;
  notes: ContextNote[];
  question?: ContextQuestion | null;
  problem?: ContextProblem | null;
}

/** Every configured source's view of one reference, side by side; title, kind, state and link from the first that has them. */
export interface ContextCard {
  /** `owner/repo#number`. */
  ref: string;
  /** `owner/repo`. */
  repository: string;
  number: number;
  kind?: "issue" | "pullRequest" | null;
  title?: string | null;
  state?: string | null;
  url?: string | null;
  facets: ContextFacet[];
  /** Whether any source found it. */
  found: boolean;
}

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
   * Unclear. decision, section, recall: Found. reversal: Reverses. context: Looking | Found | Missing | Suggested (recognised from what was said; looked up once confirmed) | Local (not looked up:
   * the project keeps its meetings on this Mac).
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
  /** recall, reversal, context: the lines said now that brought it up (context: what was typed, when added by hand). */
  now?: string | null;
  /** 0 to 1. */
  probability: number;
  /** Kept with `y`; dismissed ones (`n`) are not sent at all. */
  kept: boolean;
  /** context: each source's view of the issue or pull request; null while they're asked. */
  card?: ContextCard | null;
  /** context: what the meeting seems to have settled for a source's waiting question; null when nothing yet. */
  suggestion?: ContextSuggestion | null;
  /** action, decision: where you filed it (an issue, a comment…), each with its link. */
  filed?: FiledWork[];
  /** context: earlier meetings that named it, newest first. */
  past?: PastMeeting[];
  /** context: the live working sessions on it a meeting may join (an interview, a review, a spec being written). */
  sessions?: CardSession[];
  /** context: the last question asked about it in the meeting, answered from its sources then. */
  reply?: ContextReply | null;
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
  /** Issues and pull requests named in the meeting (kind context), latest first, with what the context sources know. */
  context: AgendaItem[];
  /** Brief items never mentioned and questions still open: the same items as in their lists. */
  notDiscussed: AgendaItem[];
  /** What waits on you in the context sources, read at the start (brief.ts); empty in a project kept local. */
  waiting?: AgendaWaiting[];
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
  /** The calendar event's title and attendees' names (never their addresses), for the meeting so far; null for none. */
  event?: { title: string; attendees: string[] } | null;
}

/** The most attendees sent with the event (the server's bound). */
export const MAX_EVENT_ATTENDEES = 50;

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
  const lists = [a.context ?? [], a.recalls, a.questions, a.brief, a.actions, a.decisions, ...a.sections.map((s) => s.items), a.notDiscussed];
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

// --- Issues and pull requests named in the meeting (kind context) ---

/** "PR" or "Issue", or null when no source said which. */
export function contextKindLabel(kind: string | null | undefined): string | null {
  return kind === "pullRequest" ? "PR" : kind === "issue" ? "Issue" : null;
}

/** The pill's tone for a state as a source puts it: open green, merged blue, closed red, a draft or the source's own word quiet. */
export function contextStateTone(state: string | null | undefined): "ok" | "cloud" | "bad" | "busy" | "" {
  switch (state?.toUpperCase()) {
    case "OPEN":
      return "ok";
    case "MERGED":
      return "cloud";
    case "CLOSED":
      return "bad";
    case "BLOCKED":
      return "busy";
    default:
      return "";
  }
}

/** What a facet with a problem says, or null without one. */
export function facetProblemText(facet: Pick<ContextFacet, "problem" | "sourceName">): string | null {
  switch (facet.problem) {
    case "SIGN_IN":
      return `Sign in to ${facet.sourceName} in Settings → Connections.`;
    case "FAILED":
      return `${facet.sourceName} didn't answer.`;
    case "NOT_FOUND":
      return `${facet.sourceName} doesn't know it.`;
    default:
      return null;
  }
}

/** Whether a card is worth asking again: nobody knew it, or a source failed or needs signing in. */
export function contextNeedsRefresh(item: Pick<AgendaItem, "status" | "card">): boolean {
  return item.status === "Missing" || (item.card?.facets ?? []).some((f) => f.problem === "SIGN_IN" || f.problem === "FAILED");
}

/** Notes a collapsed card shows in all, across its facets. */
export const CONTEXT_NOTES_SHOWN = 2;

/**
 * How many of each facet's notes a card shows: all when expanded, else the first `CONTEXT_NOTES_SHOWN` in all, in the
 * facets' order. `more` is how many are hidden.
 */
export function contextNotesShown(facets: readonly Pick<ContextFacet, "notes">[], expanded: boolean): { counts: number[]; more: number } {
  let left = expanded ? Number.POSITIVE_INFINITY : CONTEXT_NOTES_SHOWN;
  let more = 0;
  const counts = facets.map((f) => {
    const n = Math.min(f.notes.length, left);
    left -= n;
    more += f.notes.length - n;
    return n;
  });
  return { counts, more };
}

const addProblems: Record<string, string> = {
  BAD_REF: "Type it as owner/repo#123, repo#123, #123 or a Jira key like WID-238.",
  UNKNOWN_REPO: "No source knows that repository or project. Try owner/repo#123 or WID-238.",
  NO_SESSION: "The recording has ended.",
};

const cardProblems: Record<string, string> = {
  KEEPS_LOCAL: "This project is kept local: its issues and pull requests aren't looked up.",
  NOT_SUGGESTED: "It's already looked up.",
  NO_ITEM: "That card is gone.",
  NO_SESSION: "The recording has ended.",
};

/** What refreshing or confirming a card says when it doesn't go through. */
export function contextCardProblem(problem: string | null | undefined): string {
  return cardProblems[problem ?? ""] ?? "Couldn't look it up. Try again.";
}

/** What "Add issue or PR" says when the server refuses it. */
export function contextAddProblem(problem: string | null | undefined): string {
  return addProblems[problem ?? ""] ?? "Couldn't add it. Try again.";
}

/** What answering a source's question says when it doesn't go through. */
export function contextAnswerProblem(problem: string | null | undefined, sourceName: string, message?: string | null): string {
  if (problem === "NO_QUESTION") return `${sourceName} isn't waiting on that question any more.`;
  if (problem === "FAILED") return `${sourceName} didn't take the answer${message ? `: ${message}` : "."}`;
  if (problem === "BAD_ANSWER") return "Write an answer first (4,000 characters at most).";
  return "Couldn't send the answer. Try again.";
}

/** Only http(s) links from a source become links: anything else (javascript:, data:) is shown as text. */
export function isWebLink(href: string | null | undefined): href is string {
  if (!href) return false;
  try {
    const { protocol } = new URL(href);
    return protocol === "https:" || protocol === "http:";
  } catch {
    return false;
  }
}

/** Whether every part of a question has an answer: an option chosen or words given. */
export function answersReady(answers: ContextAnswer[], parts: number): boolean {
  return answers.length === parts && answers.every((a) => a.selected.length > 0 || (a.other ?? "").trim().length > 0);
}

/** A part's answer with `label` chosen or unchosen: one option at a time unless the part takes several. */
export function toggleOption(answer: ContextAnswer, label: string, multi: boolean): ContextAnswer {
  const on = answer.selected.includes(label);
  if (multi) return { ...answer, selected: on ? answer.selected.filter((l) => l !== label) : [...answer.selected, label] };
  return { ...answer, selected: on ? [] : [label] };
}

/** The suggestion for this facet's waiting question, if it is still the one waiting. */
export function suggestionFor(item: AgendaItem, facet: ContextFacet): ContextSuggestion | null {
  const s = item.suggestion;
  return s && s.source === facet.source && facet.question && s.question === facet.question.id ? s : null;
}
