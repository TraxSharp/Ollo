import { useEffect, useMemo, useRef, useState } from "react";
import { canSend, filedLabel, filingPicks, filingProblem, filingTarget, MOST_TITLE, type FiledWork, type FilingOptions, type FilingPick } from "./filing";
import type { Answer, FilingSend } from "./filingApi";
import { isWebLink } from "./recorder/agenda";
import { Working } from "./Working";

interface Props {
  /** Where the item went already, each a link. */
  filed: readonly FiledWork[];
  /** What it can become (asked when the picker opens). */
  load: () => Promise<Answer<FilingOptions>>;
  /** Files it as picked: null once it went, or what to say when it didn't. */
  send: (pick: FilingSend) => Promise<string | null>;
}

/**
 * An action item's or a decision's links to where it was filed, and "File…": a picker of where it can go (a comment or
 * a decision on the issues and pull requests the meeting named, first; then a new issue or item in a repository), the
 * title (yours to change) and the exact text that will be sent. Nothing goes until you press Send.
 */
export function FileWork({ filed, load, send }: Props) {
  const [open, setOpen] = useState(false);
  return (
    <span className="file-work">
      {filed.map((f) => (
        <FiledLink key={`${f.source}:${f.url}`} filed={f} />
      ))}
      <button className="link small file-open" title="File it as an issue, a comment…" onClick={() => setOpen(true)}>
        File…
      </button>
      {open && <FilePicker load={load} send={send} onClose={() => setOpen(false)} />}
    </span>
  );
}

export function FiledLink({ filed }: { filed: FiledWork }) {
  const label = filedLabel(filed);
  return isWebLink(filed.url) ? (
    <a className="pill file-filed small" href={filed.url} target="_blank" rel="noreferrer noopener" title={`${filed.title} (${filed.sourceName})`}>
      {label}
    </a>
  ) : (
    <span className="pill file-filed small">{label}</span>
  );
}

function FilePicker({ load, send, onClose }: { load: Props["load"]; send: Props["send"]; onClose: () => void }) {
  const [options, setOptions] = useState<FilingOptions | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [key, setKey] = useState<string | null>(null);
  const [repository, setRepository] = useState("");
  const [title, setTitle] = useState("");
  const [sending, setSending] = useState(false);
  // Asked once, when it opens: the live agenda re-renders every second, with a new `load` each time.
  const loader = useRef(load);

  useEffect(() => {
    let live = true;
    void loader.current().then((a) => {
      if (!live) return;
      if ("ok" in a) {
        setOptions(a.ok);
        setTitle(a.ok.title);
        setRepository(a.ok.repositories[0] ?? "");
        setKey(filingPicks(a.ok)[0]?.key ?? null);
      } else setProblem(filingProblem(a.problem, a.message));
    });
    return () => {
      live = false;
    };
  }, []);

  const picks = useMemo(() => (options ? filingPicks(options) : []), [options]);
  const pick: FilingPick | null = picks.find((p) => p.key === key) ?? null;
  const target = pick ? filingTarget(pick, repository) : null;
  const go = () => {
    if (!pick || !target || !canSend(pick, repository, title) || sending) return;
    setSending(true);
    setProblem(null);
    void send({ source: pick.choice.source, how: pick.choice.how, target, title: pick.choice.titled ? title.trim() : "" })
      .then((p) => (p ? setProblem(p) : onClose()))
      .finally(() => setSending(false));
  };

  return (
    <div className="dialog-backdrop" onClick={onClose}>
      <div
        className="dialog file-picker"
        role="dialog"
        aria-modal="true"
        aria-label="File it"
        onClick={(e) => e.stopPropagation()}
        onKeyDown={(e) => {
          // The agenda's keys (y, n, j, k) are for its items, not for the picker over them.
          e.stopPropagation();
          if (e.key === "Escape") onClose();
        }}
      >
        <h3>File it</h3>
        {options && (
          <p className="muted small file-item">
            {options.kind === "decision" ? "Decided: " : ""}
            {options.text}
          </p>
        )}
        {!options && !problem && (
          <p className="working-line muted">
            <Working size={14} /> Asking where it can go…
          </p>
        )}
        {options && picks.length === 0 && (
          <p className="muted small">
            {options.filed.length > 0 ? "It's been filed everywhere it can go." : "No connected source takes it: connect GitHub or a context server in Settings → Connections."}
          </p>
        )}
        {picks.length > 0 && (
          <fieldset className="file-picks">
            <legend className="muted small">Where</legend>
            {picks.map((p) => (
              <label key={p.key} className="file-pick">
                <input type="radio" name="file-pick" checked={p.key === key} onChange={() => setKey(p.key)} /> {p.label}
              </label>
            ))}
          </fieldset>
        )}
        {pick && !pick.ref && options && (
          <label>
            Repository
            <input list="file-repositories" value={repository} onChange={(e) => setRepository(e.target.value)} placeholder="owner/repo" aria-invalid={!target || undefined} />
            <datalist id="file-repositories">
              {options.repositories.map((r) => (
                <option key={r} value={r} />
              ))}
            </datalist>
          </label>
        )}
        {pick?.choice.titled && (
          <label>
            Title
            <input value={title} maxLength={MOST_TITLE} onChange={(e) => setTitle(e.target.value)} />
          </label>
        )}
        {pick && (
          <div className="file-preview">
            <p className="muted small">
              What {pick.choice.sourceName} gets{target ? ` (${target})` : ""}:
            </p>
            <pre>{pick.choice.titled ? `${title.trim()}\n\n${pick.choice.body}` : pick.choice.body}</pre>
          </div>
        )}
        {problem && (
          <p className="problem small" role="alert">
            {problem}
          </p>
        )}
        <div className="dialog-actions">
          <button onClick={onClose}>Cancel</button>
          <button className="primary" disabled={!canSend(pick, repository, title) || sending} onClick={go}>
            {sending ? "Sending…" : "Send"}
          </button>
        </div>
      </div>
    </div>
  );
}
