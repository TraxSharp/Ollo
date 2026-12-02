import { useEffect, useState } from "react";
import { meetingTypes as readTypes, saveMeetingTypes } from "./trax/index.g";
import { problemText } from "./format";
import { draftOf, toInput, TYPES_EVENT, type TypeDraft, type TypeOption } from "./meetingTypes";

/** Every meeting type, built-in and yours, read again whenever yours change. Empty until read. */
export function useMeetingTypes(): TypeOption[] {
  const [types, setTypes] = useState<TypeOption[]>([]);
  useEffect(() => {
    let live = true;
    const read = () =>
      void readTypes()
        .then((r) => live && setTypes(r?.types ?? []))
        .catch(() => undefined);
    read();
    window.addEventListener(TYPES_EVENT, read);
    return () => {
      live = false;
      window.removeEventListener(TYPES_EVENT, read);
    };
  }, []);
  return types;
}

/**
 * A choice of meeting type. The first option, value "", is "not set" and says what that means here (the project's
 * type, or General).
 */
export function TypeSelect({
  value,
  types,
  unset,
  onChange,
  disabled,
  label = "Meeting type",
}: {
  value: string;
  types: TypeOption[];
  unset: string;
  onChange: (key: string) => void;
  disabled?: boolean;
  label?: string;
}) {
  return (
    <select value={value} disabled={disabled} onChange={(e) => onChange(e.target.value)} onClick={(e) => e.stopPropagation()} aria-label={label}>
      <option value="">{unset}</option>
      {types.map((t) => (
        <option key={t.key} value={t.key}>
          {t.name}
        </option>
      ))}
    </select>
  );
}

const same = (a: TypeDraft[], b: TypeDraft[]) => JSON.stringify(a) === JSON.stringify(b);

/** Settings: the built-in types to read (and copy), and yours to add, change and delete. */
export function MeetingTypesEditor() {
  const [types, setTypes] = useState<TypeOption[] | null>(null);
  const [saved, setSaved] = useState<TypeDraft[]>([]);
  const [drafts, setDrafts] = useState<TypeDraft[]>([]);
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const read = () =>
    readTypes()
      .then((r) => {
        const all = r?.types ?? [];
        const mine = all.filter((t) => !t.builtIn).map((t) => draftOf(t));
        setTypes(all);
        setSaved(mine);
        setDrafts(mine);
      })
      .catch((e: unknown) => setProblem(e instanceof Error ? e.message : String(e)));
  useEffect(() => {
    void read();
  }, []);

  const save = async () => {
    setBusy(true);
    setProblem(null);
    try {
      const p = (await saveMeetingTypes({ types: toInput(drafts) }))?.output?.problem;
      if (p) setProblem(problemText(p));
      else {
        window.dispatchEvent(new Event(TYPES_EVENT));
        await read();
      }
    } catch (e) {
      setProblem(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };
  const change = (i: number, next: TypeDraft) => setDrafts(drafts.map((d, k) => (k === i ? next : d)));
  const blank = (): TypeDraft => ({ key: null, name: "", sections: [{ name: "", instruction: "" }] });

  return (
    <div className="meeting-types">
      <p className="muted small">
        A meeting's type adds sections to its summary, such as Blockers for a standup. Decisions, action items and open
        questions are always there. Pick a type for a project (its ⋯ menu in the sidebar), or for one meeting in its panel
        or the brief while recording. The sections are the model's summary, like the summary's text: they aren't checked
        against the transcript.
      </p>
      {types && (
        <ul className="type-list">
          {types
            .filter((t) => t.builtIn)
            .map((t) => (
              <li key={t.key}>
                <strong>{t.name}</strong>{" "}
                <span className="muted small">{t.sections.length ? t.sections.map((s) => s.name).join(" · ") : "the summary as it always was"}</span>
                {t.sections.length > 0 && (
                  <button className="link small" disabled={busy} onClick={() => setDrafts([...drafts, draftOf(t, true)])}>
                    Copy as mine
                  </button>
                )}
              </li>
            ))}
        </ul>
      )}
      {drafts.map((d, i) => (
        <fieldset key={i} className="type-draft" aria-label={`Your type ${d.name || "(new)"}`}>
          <div className="type-head">
            <input value={d.name} maxLength={40} placeholder="Type name (Board review)" aria-label="Type name" onChange={(e) => change(i, { ...d, name: e.target.value })} />
            <button className="icon" aria-label={`Delete the type ${d.name}`} onClick={() => setDrafts(drafts.filter((_, k) => k !== i))}>
              ×
            </button>
          </div>
          {d.sections.map((s, j) => (
            <div key={j} className="type-section">
              <input
                value={s.name}
                maxLength={40}
                placeholder="Section (Votes)"
                aria-label="Section"
                onChange={(e) => change(i, { ...d, sections: d.sections.map((x, k) => (k === j ? { ...x, name: e.target.value } : x)) })}
              />
              <input
                value={s.instruction}
                maxLength={300}
                placeholder="What goes there (how each member voted)"
                aria-label="What goes there"
                onChange={(e) => change(i, { ...d, sections: d.sections.map((x, k) => (k === j ? { ...x, instruction: e.target.value } : x)) })}
              />
              <button className="icon" aria-label={`Remove the section ${s.name}`} onClick={() => change(i, { ...d, sections: d.sections.filter((_, k) => k !== j) })}>
                ×
              </button>
            </div>
          ))}
          {d.sections.length < 8 && (
            <button className="link small" onClick={() => change(i, { ...d, sections: [...d.sections, { name: "", instruction: "" }] })}>
              Add a section
            </button>
          )}
        </fieldset>
      ))}
      <div className="form-actions">
        <button className="link" disabled={!types || busy} onClick={() => setDrafts([...drafts, blank()])}>
          New type
        </button>
        <button className="primary" disabled={busy || same(drafts, saved)} onClick={() => void save()}>
          Save types
        </button>
        {!same(drafts, saved) && (
          <button className="link" disabled={busy} onClick={() => setDrafts(saved)}>
            Undo changes
          </button>
        )}
        {problem && <span className="problem">{problem}</span>}
      </div>
    </div>
  );
}

/** The meeting types as a page of their own (from the sidebar in the Mac app, whose Settings window has no page). */
export function MeetingTypesView() {
  return (
    <div className="settings">
      <section>
        <MeetingTypesEditor />
      </section>
    </div>
  );
}
