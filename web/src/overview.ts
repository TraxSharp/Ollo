// What Home, Action items and Decisions show across meetings, worked out from the timeline and the notes. Pure (no
// window, no fetch), so `node --test` can read it.

/** The parts of a meeting these need (format.ts's Meeting has them all). */
export type MeetingLike = {
  sha256: string;
  title: string | null;
  fileName: string;
  state: string;
  archived: boolean;
  projectKey: string | null;
  recordedAt: string | null;
  announcedAt: string;
  speakerNames: readonly { label: string; name: string }[];
};

/** The parts of a meeting's notes these need (the Notes query). */
export type NotesLike = {
  sha256: string;
  decisions: readonly string[];
  decisionNotes: readonly { text: string; at: number | null; maybe: boolean }[];
  actionItems: readonly { owner: string; task: string; done: boolean; at: number | null; maybe: boolean }[];
  toReview: number;
  followUps: readonly { fromSha256: string; owner: string; task: string; status: string; closed: boolean }[];
  reversals: readonly { decision: string; earlier: string; earlierSha256: string | null; earlierTitle: string; earlierDate: string }[];
  suggestedProject: { key: string; name: string } | null;
};

const at = (m: MeetingLike) => new Date(m.recordedAt ?? m.announcedAt).getTime();
const same = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase();

/** "Good morning" before noon, "Good afternoon" until six, then "Good evening". */
export function greeting(now: Date): string {
  const h = now.getHours();
  return h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening";
}

/** Newest first. */
export function newestFirst<M extends MeetingLike>(meetings: readonly M[]): M[] {
  return [...meetings].sort((a, b) => at(b) - at(a));
}

export type Need<M extends MeetingLike> =
  | { kind: "review"; meeting: M; count: number }
  | { kind: "file"; meeting: M; project: { key: string; name: string } }
  | { kind: "changed"; meeting: M; decision: string; earlier: string; earlierTitle: string; earlierDate: string; earlierSha256: string | null };

/**
 * Home's "Needs you", newest meeting first: summaries with items to keep or dismiss, meetings in no project that
 * look like one of yours, and decisions a meeting reversed. Archived meetings and ones put off (`later`) are left out;
 * only the last `days` days count.
 */
export function needs<M extends MeetingLike>(
  meetings: readonly M[],
  notes: ReadonlyMap<string, NotesLike>,
  now: number,
  later: ReadonlySet<string> = new Set(),
  days = 14,
): Need<M>[] {
  const since = now - days * 24 * 3600 * 1000;
  const out: Need<M>[] = [];
  for (const m of newestFirst(meetings)) {
    if (m.archived || at(m) < since) continue;
    const n = notes.get(m.sha256);
    if (!n) continue;
    if (n.toReview > 0 && !later.has(`review:${m.sha256}`)) out.push({ kind: "review", meeting: m, count: n.toReview });
    if (!m.projectKey && n.suggestedProject && !later.has(`file:${m.sha256}`)) out.push({ kind: "file", meeting: m, project: n.suggestedProject });
    for (const r of n.reversals)
      if (!later.has(`changed:${m.sha256}:${r.decision}`))
        out.push({ kind: "changed", meeting: m, decision: r.decision, earlier: r.earlier, earlierTitle: r.earlierTitle, earlierDate: r.earlierDate, earlierSha256: r.earlierSha256 });
  }
  return out;
}

/** The key a need is put off by. */
export function needKey(n: Need<MeetingLike>): string {
  return n.kind === "changed" ? `changed:${n.meeting.sha256}:${n.decision}` : `${n.kind}:${n.meeting.sha256}`;
}

/** What a later meeting said about an action item: done, progressed or blocked. */
export type Said = { status: "Done" | "Progressed" | "Blocked"; by: MeetingLike };

export type ActionRow<M extends MeetingLike> = {
  meeting: M;
  /** The speaker label (You, Speaker 2…) as the notes have it. */
  owner: string;
  /** The name you gave that speaker, or the label. */
  who: string;
  task: string;
  done: boolean;
  maybe: boolean;
  at: number | null;
  /** The latest later meeting that talked about it, if any. */
  said: Said | null;
};

/** Every action item across the meetings, newest meeting first, with what later meetings said about it. */
export function actionRows<M extends MeetingLike>(meetings: readonly M[], notes: ReadonlyMap<string, NotesLike>, all: readonly MeetingLike[] = meetings): ActionRow<M>[] {
  // Follow-ups point back at the meeting and task they're about; the latest one wins.
  const said = new Map<string, Said>();
  for (const later of [...all].sort((a, b) => at(a) - at(b)))
    for (const f of notes.get(later.sha256)?.followUps ?? [])
      if (f.status === "Done" || f.status === "Progressed" || f.status === "Blocked")
        said.set(`${f.fromSha256}\n${f.task.trim().toLowerCase()}`, { status: f.status, by: later });
  const rows: ActionRow<M>[] = [];
  for (const m of newestFirst(meetings))
    for (const a of notes.get(m.sha256)?.actionItems ?? [])
      rows.push({
        meeting: m,
        owner: a.owner,
        who: a.owner === "You" ? "You" : (m.speakerNames.find((s) => s.label === a.owner)?.name.trim() || a.owner),
        task: a.task,
        done: a.done,
        maybe: a.maybe,
        at: a.at,
        said: said.get(`${m.sha256}\n${a.task.trim().toLowerCase()}`) ?? null,
      });
  return rows;
}

export type ActionFilter = "mine" | "everyone" | "done";

/** Mine: your open items. Everyone: every open item. Done: the ones ticked. */
export function filterActions<M extends MeetingLike>(rows: readonly ActionRow<M>[], filter: ActionFilter): ActionRow<M>[] {
  if (filter === "done") return rows.filter((r) => r.done);
  return rows.filter((r) => !r.done && (filter === "everyone" || r.owner === "You"));
}

export type DecisionRow<M extends MeetingLike> = {
  meeting: M;
  text: string;
  maybe: boolean;
  at: number | null;
  /** A later meeting that changed it, and what it decided instead. */
  changedBy: { meeting: MeetingLike; decision: string } | null;
};

/** Every decision across the meetings, newest meeting first, each with the later meeting that reversed it, if one did. */
export function decisionRows<M extends MeetingLike>(meetings: readonly M[], notes: ReadonlyMap<string, NotesLike>, all: readonly MeetingLike[] = meetings): DecisionRow<M>[] {
  const reversed: { sha: string | null; earlier: string; by: MeetingLike; decision: string }[] = [];
  for (const later of all) for (const r of notes.get(later.sha256)?.reversals ?? []) reversed.push({ sha: r.earlierSha256, earlier: r.earlier, by: later, decision: r.decision });
  const rows: DecisionRow<M>[] = [];
  for (const m of newestFirst(meetings)) {
    const n = notes.get(m.sha256);
    if (!n) continue;
    const list = n.decisionNotes.length === n.decisions.length ? n.decisionNotes : n.decisions.map((text) => ({ text, at: null, maybe: false }));
    for (const d of list) {
      const r = reversed.find((x) => x.sha === m.sha256 && same(x.earlier, d.text) && x.by.sha256 !== m.sha256);
      rows.push({ meeting: m, text: d.text, maybe: d.maybe, at: d.at, changedBy: r ? { meeting: r.by, decision: r.decision } : null });
    }
  }
  return rows;
}

/** "in 4 minutes", "now", "in 2 hours"; for the next calendar event. */
export function startsIn(start: Date, now: Date): string {
  const minutes = Math.round((start.getTime() - now.getTime()) / 60000);
  if (minutes <= 0) return minutes > -60 ? "now" : "started";
  if (minutes === 1) return "in a minute";
  if (minutes < 60) return `in ${minutes} minutes`;
  const hours = Math.round(minutes / 60);
  return hours === 1 ? "in an hour" : `in ${hours} hours`;
}
