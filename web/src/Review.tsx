import { useEffect, useMemo, useRef, useState } from "react";
import { reviewItem, summary as readSummary, type SummaryResult } from "./trax/index.g";
import { clock, problemText, title, type Meeting } from "./format";
import { Working } from "./Working";

/**
 * After a meeting: its open questions, decisions and action items, to keep or dismiss. The summarizer writes plenty
 * that isn't worth keeping; a dismissed item leaves the notes, the Obsidian note, the brief before the project's next
 * meeting and the follow-ups (the summary itself keeps it, so it can be brought back here).
 */

export type ReviewKind = "question" | "decision" | "action";

export type ReviewEntry = {
  kind: ReviewKind;
  text: string;
  owner: string | null;
  at: number | null;
  maybe: boolean;
  /** true kept, false dismissed, null not looked at yet. */
  keep: boolean | null;
};

type Data = NonNullable<SummaryResult>;

/** Fired after a choice is saved, so an open summary reads again. */
export const REVIEWED_EVENT = "ollo:reviewed";

/** A number that goes up whenever a choice is saved: put it in an effect's dependencies to read again. */
export function useReviewedVersion(): number {
  const [version, setVersion] = useState(0);
  useEffect(() => {
    const bump = () => setVersion((v) => v + 1);
    window.addEventListener(REVIEWED_EVENT, bump);
    return () => window.removeEventListener(REVIEWED_EVENT, bump);
  }, []);
  return version;
}

const same = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase();

/** What you chose for one item, or null. */
export function verdict(data: Data, kind: ReviewKind, text: string): boolean | null {
  return data.reviewed.find((r) => r.kind === kind && same(r.text, text))?.keep ?? null;
}

/** Every item of the summary, questions first (the ones most often worth a decision), each with what you chose. */
export function reviewEntries(data: Data): ReviewEntry[] {
  const decisions =
    data.decisionNotes.length === data.decisions.length
      ? data.decisionNotes.map((d) => ({ text: d.text, at: d.at ?? null, maybe: d.maybe }))
      : data.decisions.map((text) => ({ text, at: null, maybe: false }));
  return [
    ...data.questions.map((text) => ({ kind: "question" as const, text, owner: null, at: null, maybe: false })),
    ...decisions.map((d) => ({ kind: "decision" as const, owner: null, ...d })),
    ...data.actionItems.map((a) => ({ kind: "action" as const, text: a.task, owner: a.owner, at: a.at ?? null, maybe: a.maybe })),
  ].map((e) => ({ ...e, keep: verdict(data, e.kind, e.text) }));
}

/** The summary as you left it: without what you dismissed. */
export function withoutDismissed(data: Data): Data {
  const gone = (kind: ReviewKind, text: string) => verdict(data, kind, text) === false;
  const keep = data.decisions.map((d) => !gone("decision", d));
  const aligned = data.decisionNotes.length === data.decisions.length;
  return {
    ...data,
    decisions: data.decisions.filter((_, i) => keep[i]),
    decisionNotes: aligned ? data.decisionNotes.filter((_, i) => keep[i]) : data.decisionNotes.filter((d) => !gone("decision", d.text)),
    actionItems: data.actionItems.filter((a) => !gone("action", a.task)),
    questions: data.questions.filter((q) => !gone("question", q)),
  };
}

const GROUPS: [ReviewKind, string][] = [
  ["question", "Open questions"],
  ["decision", "Decisions"],
  ["action", "Action items"],
];

export function ReviewDialog({
  meeting,
  onClose,
  onCite,
  onChanged,
}: {
  meeting: Meeting;
  onClose: () => void;
  /** Opens the meeting's transcript at a moment. */
  onCite: (at: number) => void;
  onChanged: () => void;
}) {
  const [data, setData] = useState<Data | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [entries, setEntries] = useState<ReviewEntry[]>([]);
  const [focus, setFocus] = useState(0);
  const rows = useRef<(HTMLLIElement | null)[]>([]);

  useEffect(() => {
    readSummary({ sha256: meeting.sha256 })
      .then((s) => {
        if (!s?.ready) return setProblem("This meeting has no summary yet.");
        setData(s);
        setEntries(reviewEntries(s));
      })
      .catch((e: unknown) => setProblem(e instanceof Error ? e.message : String(e)));
  }, [meeting.sha256]);

  const order = useMemo(() => GROUPS.flatMap(([kind]) => entries.filter((e) => e.kind === kind)), [entries]);
  const left = entries.filter((e) => e.keep === null).length;

  const choose = async (entry: ReviewEntry, keep: boolean | null) => {
    setEntries((list) => list.map((e) => (e === entry ? { ...e, keep } : e)));
    try {
      const answer = await reviewItem({ sha256: meeting.sha256, kind: entry.kind, text: entry.text, keep });
      if (answer?.output?.problem) throw new Error(problemText(answer.output.problem));
      window.dispatchEvent(new Event(REVIEWED_EVENT));
      onChanged();
    } catch (e) {
      setEntries((list) => list.map((x) => (x.kind === entry.kind && x.text === entry.text ? { ...x, keep: entry.keep } : x)));
      setProblem(e instanceof Error ? e.message : String(e));
    }
  };
  // Pressing the choice it already has takes it back.
  const toggle = (entry: ReviewEntry, keep: boolean) => void choose(entry, entry.keep === keep ? null : keep);

  const move = (to: number) => {
    const n = Math.max(0, Math.min(order.length - 1, to));
    setFocus(n);
    rows.current[n]?.focus();
  };
  const onKey = (e: React.KeyboardEvent) => {
    const entry = order[focus];
    if (e.key === "Escape") return onClose();
    if (!entry) return;
    const run: Record<string, () => void> = {
      ArrowDown: () => move(focus + 1),
      j: () => move(focus + 1),
      ArrowUp: () => move(focus - 1),
      k: () => move(focus - 1),
      y: () => (void choose(entry, true), move(focus + 1)),
      Enter: () => (void choose(entry, true), move(focus + 1)),
      n: () => (void choose(entry, false), move(focus + 1)),
      Backspace: () => (void choose(entry, false), move(focus + 1)),
      u: () => void choose(entry, null),
    };
    const fn = run[e.key];
    if (!fn) return;
    e.preventDefault();
    fn();
  };

  const keepRest = () => order.filter((e) => e.keep === null).forEach((e) => void choose(e, true));

  return (
    <div className="dialog-backdrop" onClick={onClose}>
      <div className="dialog review" role="dialog" aria-modal="true" aria-label={`Review ${title(meeting)}`} onClick={(e) => e.stopPropagation()} onKeyDown={onKey}>
        <div className="review-head">
          <h3>After the meeting: {title(meeting)}</h3>
          <p className="muted small">
            Keep what's worth keeping and dismiss the rest. Dismissed items leave your notes, the Obsidian note and the brief
            before the next meeting; you can bring them back here. <kbd>Y</kbd> keeps, <kbd>N</kbd> dismisses, <kbd>U</kbd>{" "}
            undoes, <kbd>↑</kbd> <kbd>↓</kbd> move.
          </p>
        </div>
        {problem && <p className="problem">{problem}</p>}
        {!data && !problem && (
          <p className="working-line muted">
            <Working /> Reading the summary…
          </p>
        )}
        {data && entries.length === 0 && <p className="muted">The summary has no questions, decisions or action items.</p>}
        <div className="review-list">
          {GROUPS.map(([kind, label]) => {
            const group = order.filter((e) => e.kind === kind);
            if (group.length === 0) return null;
            return (
              <section key={kind}>
                <h4>
                  {label} <span className="muted">{group.length}</span>
                </h4>
                <ul>
                  {group.map((e) => {
                    const i = order.indexOf(e);
                    return (
                      <li
                        key={`${e.kind}:${e.text}`}
                        ref={(el) => {
                          rows.current[i] = el;
                        }}
                        tabIndex={0}
                        className={`review-item${e.keep === true ? " kept" : e.keep === false ? " dismissed" : ""}${i === focus ? " focused" : ""}`}
                        onFocus={() => setFocus(i)}
                      >
                        <span className="review-text">
                          {e.owner && <strong>{e.owner}: </strong>}
                          {e.text}
                          {e.maybe && <span className="chip quiet"> maybe</span>}
                          {e.at != null && (
                            <button className="link small" onClick={() => onCite(e.at!)} title="Open the transcript here">
                              {clock(e.at)}
                            </button>
                          )}
                        </span>
                        <span className="review-buttons">
                          <button className={e.keep === true ? "primary" : ""} aria-pressed={e.keep === true} onClick={() => toggle(e, true)}>
                            Keep
                          </button>
                          <button className={e.keep === false ? "danger" : ""} aria-pressed={e.keep === false} onClick={() => toggle(e, false)}>
                            Dismiss
                          </button>
                        </span>
                      </li>
                    );
                  })}
                </ul>
              </section>
            );
          })}
        </div>
        <div className="dialog-actions">
          <span className="muted small review-left">{entries.length > 0 && (left === 0 ? "All looked at." : `${left} to look at`)}</span>
          {left > 0 && <button onClick={keepRest}>Keep the rest</button>}
          <button className="primary" onClick={onClose}>
            Done
          </button>
        </div>
      </div>
    </div>
  );
}

const LATER = "ollo.review.later";

function laterSet(): Set<string> {
  try {
    return new Set(JSON.parse(window.localStorage.getItem(LATER) ?? "[]") as string[]);
  } catch {
    return new Set();
  }
}

/**
 * The banner over the timeline once a meeting is summarized: its questions and decisions to look at, while it's
 * recent (two days) and you haven't put it off.
 */
export function ReviewPrompt({
  meetings,
  toReview,
  onReview,
}: {
  meetings: Meeting[];
  toReview: (sha: string) => number;
  onReview: (m: Meeting) => void;
}) {
  const [later, setLater] = useState(laterSet);
  const recent = Date.now() - 2 * 24 * 3600 * 1000;
  const m = meetings.find(
    (x) => x.state === "Summarized" && !x.archived && !later.has(x.sha256) && toReview(x.sha256) > 0 && new Date(x.recordedAt ?? x.announcedAt).getTime() > recent,
  );
  if (!m) return null;
  const n = toReview(m.sha256);
  const putOff = () => {
    const next = new Set(later).add(m.sha256);
    setLater(next);
    try {
      window.localStorage.setItem(LATER, JSON.stringify([...next].slice(-200)));
    } catch {
      // Shown again next visit.
    }
  };
  return (
    <div className="banner review-banner" role="status">
      <span>
        <strong>{title(m)}</strong> is summarized: {n === 1 ? "1 question, decision or action item" : `${n} questions, decisions and action items`} to
        keep or dismiss.
      </span>
      <span className="setup-actions">
        <button className="primary" onClick={() => onReview(m)}>
          Review now
        </button>
        <button onClick={putOff}>Later</button>
      </span>
    </div>
  );
}
