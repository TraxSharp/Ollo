import { WorkingLine } from "./Working";
import { SummariesOffNote } from "./Setup";
import { useEffect, useRef, useState } from "react";
import { ask, TraxOperationError, type AskResult } from "./trax/index.g";
import { Markdown } from "./markdown";
import { problemText, type Project } from "./format";
import { askNote, leftOutNote, type ModelRow } from "./cloud";

type Asked = { id: number; question: string; scope: string | null; result: AskResult | null; error: string | null };

const EXAMPLES = ["What did we decide about the budget?", "What do I still owe people?", "What are the open questions on the roadmap?"];

/**
 * A question about your meetings, answered by the model from the meetings that match it best: a conversation, oldest
 * first, each answer with the meetings it came from as chips and where it was answered; the box at the bottom, with
 * the project it asks about.
 */
export function AskView({
  projects,
  project: initial,
  model,
  models,
  onSelect,
}: {
  projects: (Project & { keepLocal?: boolean })[];
  /** The project being looked at: only its meetings are asked, until another is picked. */
  project: string | null;
  model: string;
  /** The models in use: with a cloud model on, the note says where the answer comes from. */
  models: readonly ModelRow[];
  onSelect: (sha: string) => void;
}) {
  const [question, setQuestion] = useState("");
  const [busy, setBusy] = useState(false);
  const [history, setHistory] = useState<Asked[]>([]);
  const [scope, setScope] = useState<string>(initial ?? "");
  const end = useRef<HTMLDivElement>(null);
  const project = projects.find((p) => p.key === scope) ?? null;

  useEffect(() => {
    // Braces: Chromium's scrollIntoView may return a promise, which React would take for a cleanup.
    end.current?.scrollIntoView({ block: "end" });
  }, [history]);

  const send = async (q: string) => {
    const text = q.trim();
    if (text.length < 3 || busy) return;
    const id = Date.now();
    setBusy(true);
    setQuestion("");
    setHistory((h) => [...h, { id, question: text, scope: project?.name ?? null, result: null, error: null }]);
    let answer: Pick<Asked, "result" | "error">;
    try {
      answer = { result: await ask({ question: text, projectKey: project?.key ?? null }), error: null };
    } catch (e) {
      const msg = e instanceof TraxOperationError && e.code ? problemText(e.code) : e instanceof Error ? e.message : String(e);
      answer = { result: null, error: msg };
    }
    setHistory((h) => h.map((x) => (x.id === id ? { ...x, ...answer } : x)));
    setBusy(false);
  };

  const offline = model !== "Available" && model !== "Busy";
  return (
    <div className="ask">
      <div className="ask-thread">
        {history.length === 0 && (
          <div className="ask-empty">
            <p className="muted">Ask anything about your meetings. The answer cites the meetings it came from.</p>
            <div className="ask-examples">
              {EXAMPLES.map((x) => (
                <button key={x} className="tag" onClick={() => void send(x)} disabled={busy || (offline && model !== "Unknown")}>
                  {x}
                </button>
              ))}
            </div>
          </div>
        )}
        {history.map((h) => (
          <article key={h.id} className="ask-turn">
            <p className="ask-question">
              {h.question}
              {h.scope && <span className="muted small"> · in {h.scope}</span>}
            </p>
            <div className="ask-answer">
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
              {h.result && (
                <p className="muted small ask-where">
                  {h.result.where === "cloud" ? `Answered in the cloud (${h.result.provider ?? "cloud model"}).` : "Answered on your own model server."}
                </p>
              )}
              {h.result && leftOutNote(h.result.leftOut) && <p className="muted small">{leftOutNote(h.result.leftOut)}</p>}
            </div>
          </article>
        ))}
        <div ref={end} />
      </div>
      <div className="ask-foot">
        <form
          className="ask-form"
          onSubmit={(e) => {
            e.preventDefault();
            void send(question);
          }}
        >
          <select className="ask-scope" aria-label="Ask about" value={scope} onChange={(e) => setScope(e.target.value)}>
            <option value="">All meetings</option>
            {projects
              .filter((p) => !p.archived)
              .map((p) => (
                <option key={p.key} value={p.key}>
                  {p.name}
                </option>
              ))}
          </select>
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
          <p className="muted small">{askNote(models, project ? { name: project.name, keepLocal: project.keepLocal === true } : null)}</p>
        )}
      </div>
    </div>
  );
}
