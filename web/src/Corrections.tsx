import { useEffect, useState } from "react";
import { corrections as readCorrections, saveCorrections, type CorrectionsResult } from "./trax/index.g";
import { problemText } from "./format";

type Rule = CorrectionsResult["rules"][number];
type Suggestion = CorrectionsResult["suggestions"][number];

/** Fired after the rules change, so open transcripts and summaries read again. */
export const CORRECTED_EVENT = "ollo:corrected";

/** A number that goes up whenever the rules change: put it in an effect's dependencies to read again. */
export function useCorrectionsVersion(): number {
  const [version, setVersion] = useState(0);
  useEffect(() => {
    const bump = () => setVersion((v) => v + 1);
    window.addEventListener(CORRECTED_EVENT, bump);
    return () => window.removeEventListener(CORRECTED_EVENT, bump);
  }, []);
  return version;
}

async function save(rules: Rule[], dismissed?: string[]): Promise<string | null> {
  const problem = (await saveCorrections({ rules, dismissed }))?.output?.problem;
  if (problem) return problemText(problem);
  window.dispatchEvent(new Event(CORRECTED_EVENT));
  return null;
}

/** Adds one rule (replacing one for the same words) to the ones there are. */
export async function addCorrection(from: string, to: string): Promise<string | null> {
  const rules = (await readCorrections())?.rules ?? [];
  return save([...rules.filter((r) => r.from.toLowerCase() !== from.trim().toLowerCase()), { from: from.trim(), to: to.trim() }]);
}

/** The rules, in Settings: each one's words and what they become, with add and remove. */
export function CorrectionsEditor() {
  const [rules, setRules] = useState<Rule[] | null>(null);
  const [suggestions, setSuggestions] = useState<Suggestion[]>([]);
  const [dismissed, setDismissed] = useState<string[]>([]);
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const read = () =>
    readCorrections()
      .then((r) => {
        setRules(r?.rules ?? []);
        setSuggestions(r?.suggestions ?? []);
        setDismissed(r?.dismissed ?? []);
      })
      .catch((e: unknown) => setProblem(e instanceof Error ? e.message : String(e)));

  useEffect(() => {
    void read();
  }, []);

  const change = async (next: Rule[], nextDismissed?: string[]) => {
    setBusy(true);
    setProblem(null);
    try {
      const p = await save(next, nextDismissed);
      if (p) setProblem(p);
      else await read();
      return !p;
    } catch (e) {
      setProblem(e instanceof Error ? e.message : String(e));
      return false;
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="corrections">
      <p className="muted small">
        Words the transcription gets wrong, and what they should say. They're fixed everywhere you read them (transcripts,
        summaries, search, Ask and the Obsidian notes), in past meetings too, and new summaries are told the right spelling.
        The original transcript is kept, so removing a rule undoes it. Spacing, dots and case don't matter: “K 8 S” also
        catches “K8S” and “k.8.s”.
      </p>
      {rules && suggestions.length > 0 && (
        <>
          <h3>Suggested</h3>
          <p className="muted small">The summaries think these were misheard, and the decision model agreed after reading the line.</p>
          <ul className="rules suggestions">
            {suggestions.map((s) => (
              <li key={s.heard}>
                <span className="rule-from">{s.heard}</span>
                <span aria-hidden>→</span>
                <span className="rule-to">{s.meant}</span>
                <button className="link small" disabled={busy} onClick={() => void change([...rules, { from: s.heard, to: s.meant }])}>
                  Add
                </button>
                <button className="link small" disabled={busy} onClick={() => void change(rules, [...dismissed, s.heard])}>
                  Dismiss
                </button>
                <span className="muted small suggestion-line" title={s.title}>
                  {s.line}
                </span>
              </li>
            ))}
          </ul>
        </>
      )}
      {rules && rules.length > 0 && (
        <ul className="rules">
          {rules.map((r, i) => (
            <li key={`${r.from}-${i}`}>
              <span className="rule-from">{r.from}</span>
              <span aria-hidden>→</span>
              <span className="rule-to">{r.to || <span className="muted">(removed)</span>}</span>
              <button className="icon" aria-label={`Remove the rule for ${r.from}`} disabled={busy} onClick={() => void change(rules.filter((_, k) => k !== i))}>
                ×
              </button>
            </li>
          ))}
        </ul>
      )}
      <form
        className="rule-form"
        onSubmit={(e) => {
          e.preventDefault();
          if (!rules || !from.trim()) return;
          const next = [...rules.filter((r) => r.from.toLowerCase() !== from.trim().toLowerCase()), { from: from.trim(), to: to.trim() }];
          void change(next).then((ok) => ok && (setFrom(""), setTo("")));
        }}
      >
        <input value={from} maxLength={100} placeholder="Heard as (K 8 S)" onChange={(e) => setFrom(e.target.value)} aria-label="Heard as" />
        <span aria-hidden>→</span>
        <input value={to} maxLength={100} placeholder="Should be (Kubernetes)" onChange={(e) => setTo(e.target.value)} aria-label="Should be" />
        <button type="submit" className="primary" disabled={busy || !rules || !from.trim()}>
          Add
        </button>
      </form>
      {problem && <p className="problem">{problem}</p>}
    </div>
  );
}

/** In a transcript: a correction for the words selected (or typed), applied everywhere at once. */
export function FixWordForm({ initial, onDone }: { initial: string; onDone: () => void }) {
  const [from, setFrom] = useState(initial);
  const [to, setTo] = useState(initial);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  return (
    <form
      className="rule-form fix-word"
      onSubmit={(e) => {
        e.preventDefault();
        if (!from.trim()) return;
        setBusy(true);
        setProblem(null);
        void addCorrection(from, to)
          .then((p) => (p ? setProblem(p) : onDone()))
          .catch((e: unknown) => setProblem(e instanceof Error ? e.message : String(e)))
          .finally(() => setBusy(false));
      }}
    >
      <input autoFocus value={from} maxLength={100} placeholder="Heard as" onChange={(e) => setFrom(e.target.value)} aria-label="Heard as" />
      <span aria-hidden>→</span>
      <input value={to} maxLength={100} placeholder="Should be" onChange={(e) => setTo(e.target.value)} aria-label="Should be" />
      <button type="submit" className="primary" disabled={busy || !from.trim()}>
        Fix everywhere
      </button>
      {problem && <span className="problem small">{problem}</span>}
    </form>
  );
}

/** The word corrections as a page of their own (from the sidebar, or the Mac app's Settings). */
export function CorrectionsView() {
  return (
    <div className="settings">
      <section>
        <p className="muted">
          Names and words Ollo keeps hearing wrong. Each one is fixed in every transcript, summary and search, old meetings
          too.
        </p>
        <CorrectionsEditor />
      </section>
    </div>
  );
}
