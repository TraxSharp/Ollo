// What waits on you in the context sources: the TypeScript twin of src/Ollo/Context's ContextBrief, BriefItem,
// BriefProblem and BriefKinds (GET /context/brief, for Home), and of src/Ollo/Live/Agenda/AgendaWaiting.cs (the live
// agenda's `waiting`). The two change together.
//
// Only types and pure helpers here (no fetch, no window), so `node --test` can read it.

/** In the order the page groups them. */
export const BRIEF_KINDS = ["review", "changes", "failing", "question", "handoff", "assigned", "other"] as const;

export type BriefKind = (typeof BRIEF_KINDS)[number];

/** An issue or pull request, as the server sends a ContextRef. */
export interface BriefRef {
  owner: string;
  repo: string;
  number: number;
}

/** One thing waiting on you in a source. */
export interface BriefItem {
  source: string;
  sourceName: string;
  kind: BriefKind | string;
  /** null when it's on no issue or pull request (a draft not filed yet). */
  ref?: BriefRef | null;
  title: string;
  /** Why it's yours: "sam asked for your review", "checks failing". */
  why: string;
  url?: string | null;
  /** ISO 8601. */
  at?: string | null;
}

/** A source that couldn't say this time. */
export interface BriefProblem {
  source: string;
  sourceName: string;
  problem: string;
}

/** GET /context/brief. */
export interface ContextBrief {
  /** The sources asked: empty when none that gives briefs is set up. */
  sources: string[];
  /** Grouped by kind, newest first within one. */
  items: BriefItem[];
  problems: BriefProblem[];
}

/** One on the live agenda: `ref` as `owner/repo#n`, and whether it was named in the meeting. */
export interface AgendaWaiting extends Omit<BriefItem, "ref"> {
  ref?: string | null;
  discussed: boolean;
  /** The id of its card on the agenda (kind context) while it is shown. */
  item?: string | null;
}

const labels: Record<BriefKind, string> = {
  review: "Reviews asked of you",
  changes: "Changes asked for",
  failing: "Checks failing",
  question: "Waiting on your answer",
  handoff: "Handed to you",
  assigned: "Assigned to you",
  other: "Also waiting on you",
};

/** A kind's heading; an unknown kind is "Also waiting on you". */
export function briefKindLabel(kind: string): string {
  return labels[kind as BriefKind] ?? labels.other;
}

/** Items grouped by kind, in BRIEF_KINDS' order (unknown kinds with "other"), each group in the order given. */
export function briefGroups<T extends { kind: string }>(items: readonly T[]): { kind: BriefKind; label: string; items: T[] }[] {
  const groups = new Map<BriefKind, T[]>();
  for (const item of items) {
    const kind = (BRIEF_KINDS as readonly string[]).includes(item.kind) ? (item.kind as BriefKind) : "other";
    groups.set(kind, [...(groups.get(kind) ?? []), item]);
  }
  return BRIEF_KINDS.filter((k) => groups.has(k)).map((kind) => ({ kind, label: labels[kind], items: groups.get(kind) ?? [] }));
}

/** `owner/repo#238` as the page shows it: `repo#238`. */
export function briefRefText(ref: BriefRef | string | null | undefined): string | null {
  if (!ref) return null;
  if (typeof ref === "string") {
    const slash = ref.indexOf("/");
    return slash >= 0 ? ref.slice(slash + 1) : ref;
  }
  return `${ref.repo}#${ref.number}`;
}

/** The sources that didn't answer, in a sentence; null when all did. */
export function briefProblemText(problems: readonly Pick<BriefProblem, "sourceName">[]): string | null {
  if (problems.length === 0) return null;
  const names = problems.map((p) => p.sourceName);
  const list = names.length === 1 ? names[0] : `${names.slice(0, -1).join(", ")} and ${names[names.length - 1]}`;
  return `${list} didn't answer, so what waits on you there isn't shown.`;
}

/** The live section's count: "3 waiting" or "3 waiting · 1 discussed". */
export function waitingCount(items: readonly Pick<AgendaWaiting, "discussed">[]): string {
  const discussed = items.filter((i) => i.discussed).length;
  return discussed > 0 ? `${items.length} waiting · ${discussed} discussed` : `${items.length} waiting`;
}
