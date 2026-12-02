import { WorkingLine } from "./Working";
import { SummariesOffNote } from "./Setup";
import { useState } from "react";
import { ask, TraxOperationError, type AskResult } from "./trax/index.g";
import { Markdown } from "./markdown";
import { problemText, type Project } from "./format";

type Asked = { question: string; result: AskResult | null; error: string | null };

const EXAMPLES = ["What did we decide about the budget?", "What do I still owe people?", "What are the open questions on the roadmap?"];

/** A question about your meetings, answered by your own model server from the meetings that match it best. */
export function AskView({
  project,
  model,
  onSelect,
}: {
  /** The project picked in the sidebar: only its meetings are asked. */
  project: Project | null;
  model: string;
  onSelect: (sha: string) => void;
}) {
  const [question, setQuestion] = useState("");
  const [busy, setBusy] = useState(false);
  const [history, setHistory] = useState<Asked[]>([]);

  const send = async (q: string) => {
    const text = q.trim();
    if (text.length < 3 || busy) return;
    setBusy(true);
    setHistory((h) => [{ question: text, result: null, error: null }, ...h]);
    let answer: Asked;
    try {
      answer = { question: text, result: await ask({ question: text, projectKey: project?.key ?? null }), error: null };
    } catch (e) {
      const msg = e instanceof TraxOperationError && e.code ? problemText(e.code) : e instanceof Error ? e.message : String(e);
      answer = { question: text, result: null, error: msg };
    }
    setHistory((h) => [answer, ...h.slice(1)]);
    setQuestion("");
    setBusy(false);
  };

  const offline = model !== "Available" && model !== "Busy";
  return (
    <div className="ask">
      <form
        className="ask-form"
        onSubmit={(e) => {
          e.preventDefault();
          void send(question);
        }}
      >
        <input
          autoFocus
          value={question}
          maxLength={500}
          placeholder={project ? `Ask about ${project.name}…` : "Ask anything about your meetings…"}
          onChange={(e) => setQuestion(e.target.value)}
          aria-label="Your question"
        />
        <button type="submit" className="primary" disabled={busy || question.trim().length < 3 || (offline && model !== "Unknown")}>
          {busy ? "Thinking…" : "Ask"}
        </button>
      </form>
      {offline && model !== "Unknown" ? (
        <SummariesOffNote />
      ) : (
        <p className="muted small">
          Answered by your own AI app from the meetings that match best{project ? ` in ${project.name}` : ""}. Nothing leaves
          this Mac or your own network.
        </p>
      )}
      {history.length === 0 && (
        <div className="ask-examples">
          {EXAMPLES.map((x) => (
            <button key={x} className="tag" onClick={() => void send(x)} disabled={busy}>
              {x}
            </button>
          ))}
        </div>
      )}
      {history.map((h, i) => (
        <article key={history.length - i} className="ask-answer">
          <h3>{h.question}</h3>
          {!h.result && !h.error && <WorkingLine>Reading your meetings…</WorkingLine>}
          {h.error && <p className="problem">{h.error}</p>}
          {h.result?.problem && <p className="problem">{problemText(h.result.problem)}</p>}
          {h.result?.answer && <Markdown text={h.result.answer} />}
          {h.result && h.result.sources.length > 0 && (
            <p className="ask-sources">
              <span className="muted small">From </span>
              {h.result.sources.map((s) => (
                <button key={s.sha256} className="tag small" onClick={() => onSelect(s.sha256)}>
                  {s.title}
                </button>
              ))}
            </p>
          )}
        </article>
      ))}
    </div>
  );
}
