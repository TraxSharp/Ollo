// Filing a meeting's action items and decisions out to the context sources that take work (GitHub, the context servers): the
// TypeScript twin of src/Ollo/Context's FilingOptions, FilingChoice and FiledWork, and Machines/FiledItem.cs, which the
// routes in filingApi.ts answer. Nothing is filed but when you press Send in the picker (FilePicker.tsx).
//
// Only types and pure helpers here (no fetch, no window), so `node --test` can read it.

export type WorkKind = "action" | "decision";

/** Where an item went: its link, what it's called there, and the source. */
export interface FiledWork {
  url: string;
  title: string;
  /** `github`, `server:tracker.example.org`. */
  source: string;
  sourceName: string;
  /** GitHub's `issue` or `comment`, or a context server's own (opaque) value. */
  how: string;
  /** `owner/repo#12` or `owner/repo`. */
  target: string;
  /** ISO 8601. */
  at: string;
}

/** A saved meeting's filed item (its entry's `filed`): FiledWork with the item's kind and text. */
export interface FiledItem extends FiledWork {
  kind: WorkKind;
  text: string;
}

/** One way a source takes it, and the exact text it would send (the title aside). */
export interface FilingChoice {
  source: string;
  sourceName: string;
  how: string;
  /** "New issue", "Comment", or a context server's own name ("New item"). */
  name: string;
  /** It goes on an issue or pull request; otherwise in a repository. */
  onRef: boolean;
  /** It is sent with a title, which you may change. */
  titled: boolean;
  body: string;
}

/** What POST …/filing answers. */
export interface FilingOptions {
  kind: WorkKind;
  text: string;
  title: string;
  meeting: string;
  /** `2026-12-03`. */
  date: string;
  filed: FiledWork[];
  options: FilingChoice[];
  /** The issues and pull requests named in the meeting, latest first. */
  refs: string[];
  /** The meeting's repositories first, then every one the sources know. */
  repositories: string[];
}

/** One line of the picker: an option on a reference, or an option in a repository (picked beside it). */
export interface FilingPick {
  /** Unique within the picker. */
  key: string;
  label: string;
  choice: FilingChoice;
  /** The reference it goes on; null for an option in a repository. */
  ref: string | null;
}

/**
 * The picker's lines: every option on each issue or pull request named in the meeting first ("Comment on
 * acme/web#12 · GitHub"), then the options that go in a repository ("New issue · GitHub"), the repository picked beside.
 * An option on a reference is left out when the meeting named none.
 */
export function filingPicks(options: Pick<FilingOptions, "options" | "refs">): FilingPick[] {
  const picks: FilingPick[] = [];
  for (const ref of options.refs)
    for (const choice of options.options.filter((o) => o.onRef))
      picks.push({ key: `${choice.source}:${choice.how}:${ref}`, label: `${choice.name} on ${ref} · ${choice.sourceName}`, choice, ref });
  for (const choice of options.options.filter((o) => !o.onRef))
    picks.push({ key: `${choice.source}:${choice.how}`, label: `${choice.name} · ${choice.sourceName}`, choice, ref: null });
  return picks;
}

/** Where a pick goes: its reference, or the repository picked for it; null when it still needs one. */
export function filingTarget(pick: FilingPick, repository: string): string | null {
  if (pick.ref) return pick.ref;
  return /^[^/\s#]+\/[^/\s#]+$/.test(repository.trim()) ? repository.trim() : null;
}

/** The longest title the server takes. */
export const MOST_TITLE = 200;

/** Whether Send may go: a target, and a title for an option that has one. */
export function canSend(pick: FilingPick | null, repository: string, title: string): boolean {
  if (!pick || !filingTarget(pick, repository)) return false;
  const t = title.trim();
  return !pick.choice.titled || (t.length > 0 && t.length <= MOST_TITLE);
}

/** A saved meeting's items filed so far, for one item (same kind, same text in any case). */
export function filedFor(all: readonly FiledItem[], kind: WorkKind, text: string): FiledItem[] {
  const same = text.trim().toLowerCase();
  return all.filter((f) => f.kind === kind && f.text.trim().toLowerCase() === same);
}

const problems: Record<string, string> = {
  KEEPS_LOCAL: "This project is kept local: nothing of its meetings is filed out.",
  ALREADY_FILED: "It's been filed there already.",
  NO_OPTION: "That source isn't set up for it any more (Settings → Connections).",
  BAD_TARGET: "Pick where it goes.",
  BAD_TITLE: `Give it a title (${MOST_TITLE} characters at most).`,
  NO_ITEM: "That item isn't in the meeting any more.",
  NO_SESSION: "The recording has ended.",
  NO_MEETING: "That meeting isn't here any more.",
  TOO_MANY_FILED: "This meeting has filed as much as it can keep track of.",
  UNREACHABLE: "Ollo didn't answer. Try again.",
};

/** What the picker says when the server refuses, or the source does (FAILED, with its message). */
export function filingProblem(problem: string | null | undefined, message?: string | null): string {
  if (problem === "FAILED") return `It didn't go through${message ? `: ${message}` : "."}`;
  return problems[problem ?? ""] ?? "It didn't go through. Try again.";
}

/** "Issue in acme/web", "Comment on acme/web#12": what a filed link is, beside its title. */
export function filedLabel(f: Pick<FiledWork, "how" | "target" | "sourceName">): string {
  const where = f.target.includes("#") ? `on ${f.target}` : `in ${f.target}`;
  const what: Record<string, string> = { issue: "Issue", comment: "Comment" };
  return `${what[f.how] ?? f.sourceName} ${where}`;
}
