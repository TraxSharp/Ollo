import { useState, type FormEvent, type ReactNode } from "react";
import {
  clock,
  contextAddProblem,
  contextAnswerProblem,
  contextKindLabel,
  contextNeedsRefresh,
  contextNotesShown,
  contextStateTone,
  facetProblemText,
  type AgendaItem,
  type ContextFacet,
  type ContextQuestion,
  isWebLink,
  pastSaid,
  answersReady,
  toggleOption,
  suggestionFor,
  type ContextAnswer,
  type ContextQuestionPart,
  type ContextSuggestion,
  type PastMeeting,
} from "./agenda";
import { addContext, answerContext, answerContextParts, confirmContext, refreshContext, type ContextResult } from "./contextApi";
import type { LiveAnswer } from "./live";
import { CheckIcon, CloseIcon } from "../icons";
import { Working } from "../Working";

interface Props {
  /** The recording's id, for the routes. */
  id: string;
  /** The agenda's context items, latest first. */
  items: AgendaItem[];
  onAnswer: (answer: LiveAnswer) => void;
  /** Keeps (`y`) or dismisses (`n`) an item, as the rest of the agenda does. */
  onJudge: (item: string, keep: boolean) => void;
}

/** A link out: in the Mac app, target="_blank" opens the default browser. */
function Out({ href, children, className }: { href: string | null | undefined; children: ReactNode; className?: string }) {
  if (!isWebLink(href)) return <span className={className}>{children}</span>;
  return (
    <a className={className} href={href} target="_blank" rel="noreferrer noopener">
      {children}
    </a>
  );
}

function StatePill({ state }: { state: string | null | undefined }) {
  if (!state) return null;
  return <span className={`pill ctx-state ${contextStateTone(state)}`}>{state}</span>;
}

/**
 * Issues and pull requests named in the meeting, latest first: what each source knows of it, side by side (GitHub's
 * state and checks, a context server's state, notes and what it waits on). A source's question can be answered from here. Only the
 * reference (owner/repo#number) is ever looked up, never what was said.
 */
export function ContextCards({ id, items, onAnswer, onJudge }: Props) {
  return (
    <section className="agenda-group ctx" aria-label="Issues and pull requests">
      <div className="ctx-top">
        <h3>Issues and pull requests</h3>
        <AddContext id={id} onAnswer={onAnswer} />
      </div>
      {items.length > 0 && (
        <ul>
          {items.map((item) => (
            <ContextCardView key={item.id} id={id} item={item} onAnswer={onAnswer} onJudge={onJudge} />
          ))}
        </ul>
      )}
    </section>
  );
}

function AddContext({ id, onAnswer }: { id: string; onAnswer: (a: LiveAnswer) => void }) {
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const submit = (e: FormEvent) => {
    e.preventDefault();
    const ref = text.trim();
    if (!ref || busy) return;
    setBusy(true);
    setProblem(null);
    void addContext(id, ref)
      .then((r) => {
        if ("answer" in r) {
          onAnswer(r.answer);
          setText("");
        } else setProblem(contextAddProblem(r.problem));
      })
      .finally(() => setBusy(false));
  };
  return (
    <form className="ctx-add" onSubmit={submit}>
      <input
        className="small"
        value={text}
        onChange={(e) => {
          setText(e.target.value);
          setProblem(null);
        }}
        placeholder="Add issue or PR (repo#123)"
        aria-label="Add issue or PR"
        aria-invalid={problem ? true : undefined}
        disabled={busy}
      />
      {problem && (
        <span className="problem small" role="alert">
          {problem}
        </span>
      )}
    </form>
  );
}

function ContextCardView({ id, item, onAnswer, onJudge }: { id: string; item: AgendaItem; onAnswer: (a: LiveAnswer) => void; onJudge: (item: string, keep: boolean) => void }) {
  const [expanded, setExpanded] = useState(false);
  const [refreshing, setRefreshing] = useState(false);
  const card = item.card ?? null;
  const ref = card?.ref ?? item.text;
  const kind = contextKindLabel(card?.kind);
  const facets = card?.facets ?? [];
  const { counts, more } = contextNotesShown(facets, expanded);
  const refresh = () => {
    setRefreshing(true);
    void refreshContext(id, item.id)
      .then((r) => "answer" in r && onAnswer(r.answer))
      .finally(() => setRefreshing(false));
  };
  const looking = item.status === "Looking" || refreshing;
  const suggested = item.status === "Suggested";
  const confirm = () => {
    setRefreshing(true);
    void confirmContext(id, item.id)
      .then((r) => "answer" in r && onAnswer(r.answer))
      .finally(() => setRefreshing(false));
  };

  return (
    <li data-item={item.id} tabIndex={0} className={`agenda-item context ctx-card ${item.status.toLowerCase()}${item.kept ? " kept" : ""}`}>
      <div className="ctx-body">
        <div className="ctx-head">
          {kind && <span className="pill ctx-kind">{kind}</span>}
          <Out className="ctx-ref" href={card?.found ? card.url : null}>
            {ref}
          </Out>
          {card?.title && (
            <Out className="ctx-title" href={card.url}>
              {card.title}
            </Out>
          )}
          <StatePill state={card?.state} />
          <span className="agenda-end">
            {item.at != null && <span className="live-time">{clock(item.at)}</span>}
            <span className="agenda-judge">
              <button className="mini" title="Keep (y)" aria-label="Keep" tabIndex={-1} onClick={() => onJudge(item.id, true)}>
                <CheckIcon />
              </button>
              <button className="mini" title="Dismiss (n)" aria-label="Dismiss" tabIndex={-1} onClick={() => onJudge(item.id, false)}>
                <CloseIcon />
              </button>
            </span>
          </span>
        </div>
        {looking && (
          <p className="ctx-looking muted small" role="status">
            <Working size={14} /> Looking it up…
          </p>
        )}
        {!looking && item.status === "Missing" && <p className="muted small ctx-missing">No source knows {ref}.</p>}
        {item.status === "Local" && <p className="muted small ctx-local">Not looked up: this project keeps its meetings on this Mac.</p>}
        {suggested && !refreshing && (
          <p className="small ctx-suggested">
            <span className="muted">Did you mean this? It sounded like “{item.now}”.</span>{" "}
            <button className="link small" onClick={confirm}>
              Yes, look it up
            </button>
          </p>
        )}
        {item.reply && (
          <p className="small ctx-reply" aria-label="Answered from its sources">
            <span className="muted">
              Asked {clock(item.reply.at)}: “{item.reply.asked.length > 120 ? `${item.reply.asked.slice(0, 119)}…` : item.reply.asked}”
            </span>{" "}
            {item.reply.text}
          </p>
        )}
        <Past past={item.past ?? []} />
        {facets.map((f, n) => (
          <Facet key={f.source} id={id} item={item.id} facet={f} notes={counts[n]} expanded={expanded} onAnswer={onAnswer} suggestion={suggestionFor(item, f)} />
        ))}
        {(more > 0 || expanded) && (
          <button className="link small ctx-more" aria-expanded={expanded} onClick={() => setExpanded(!expanded)}>
            {expanded ? "Show less" : `Show all (${more} more)`}
          </button>
        )}
        {!looking && contextNeedsRefresh(item) && (
          <button className="link small ctx-refresh" onClick={refresh}>
            Refresh
          </button>
        )}
      </div>
    </li>
  );
}

/** What earlier meetings said about it, newest first, each linked to its meeting. Read on this Mac. */
function Past({ past }: { past: PastMeeting[] }) {
  if (past.length === 0) return null;
  return (
    <ul className="ctx-past" aria-label="Earlier meetings">
      {past.map((p, n) => {
        const said = pastSaid(p);
        return (
          <li key={p.from.sha256} className="small">
            <span className="muted">{n === 0 ? "Last discussed" : "Before that"}</span>{" "}
            <a href={`/?meeting=${p.from.sha256}`} target="_blank" rel="noreferrer">
              {p.from.title}, {new Date(p.from.date).toLocaleDateString()}
            </a>
            {said && <>: {said}</>}
          </li>
        );
      })}
    </ul>
  );
}

function Facet({ id, item, facet, notes, expanded, onAnswer, suggestion }: { id: string; item: string; facet: ContextFacet; notes: number; expanded: boolean; onAnswer: (a: LiveAnswer) => void; suggestion: ContextSuggestion | null }) {
  const problem = facetProblemText(facet);
  // Collapsed, a source with nothing to show beyond the card's head is left out (a question or a problem always shows).
  if (!expanded && notes === 0 && !facet.question && !problem) return null;
  return (
    <div className={`ctx-facet ${facet.source}`} aria-label={facet.sourceName}>
      <p className="ctx-source">
        <span className="lab">{facet.sourceName}</span>
        {facet.state && facet.problem == null && <StatePill state={facet.state} />}
      </p>
      {problem && <p className={`small ${facet.problem === "NOT_FOUND" ? "muted" : "problem"}`}>{problem}</p>}
      {notes > 0 && (
        <ul className="ctx-notes">
          {facet.notes.slice(0, notes).map((note, n) => (
            <li key={n} className="small">
              <span className="muted">{note.label}:</span> <Out href={note.url}>{note.text}</Out>
            </li>
          ))}
        </ul>
      )}
      {facet.question &&
        (facet.question.parts?.length ? (
          <Parts id={id} item={item} facet={facet} question={facet.question} parts={facet.question.parts} onAnswer={onAnswer} />
        ) : (
          <Question id={id} item={item} facet={facet} question={facet.question} onAnswer={onAnswer} suggestion={suggestion} />
        ))}
    </div>
  );
}

function Question({ id, item, facet, question, onAnswer, suggestion }: { id: string; item: string; facet: ContextFacet; question: ContextQuestion; onAnswer: (a: LiveAnswer) => void; suggestion: ContextSuggestion | null }) {
  const [own, setOwn] = useState("");
  const [sending, setSending] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const send = (answer: string) => {
    const text = answer.trim();
    if (!text || sending) return;
    setSending(true);
    setProblem(null);
    void answerContext(id, item, facet.source, text)
      .then((r: ContextResult) => {
        if ("answer" in r) {
          setOwn("");
          onAnswer(r.answer);
        } else setProblem(contextAnswerProblem(r.problem, facet.sourceName, r.message));
      })
      .finally(() => setSending(false));
  };
  return (
    <div className="ctx-question">
      <p className="small">
        <span className="muted">{question.asker ? `${question.asker} asks` : "Waiting on an answer"}: </span>
        {question.text}
      </p>
      {suggestion && (
        <div className="ctx-suggestion" role="status">
          <p className="small">
            {suggestion.option ? (
              <>
                The room seems to have settled on <strong>{suggestion.option}</strong>
              </>
            ) : (
              <>What was just said seems to answer it</>
            )}{" "}
            <span className="muted">({Math.round(suggestion.confidence * 100)}% sure)</span>
          </p>
          {suggestion.option ? (
            <button className="small primary" disabled={sending} onClick={() => send(suggestion.option ?? "")}>
              Send “{suggestion.option}”
            </button>
          ) : (
            <button className="small" disabled={sending} onClick={() => setOwn(suggestion.words ?? "")}>
              Use what was said
            </button>
          )}
        </div>
      )}
      {question.options.length > 0 && (
        <div className="ctx-options">
          {question.options.map((o) => (
            <button key={o.label} className={`small${o.recommended ? " primary" : ""}`} title={o.description ?? undefined} disabled={sending} onClick={() => send(o.label)}>
              {o.label}
              {o.recommended && <span className="ctx-recommended"> (recommended)</span>}
            </button>
          ))}
        </div>
      )}
      <form
        className="ctx-own"
        onSubmit={(e) => {
          e.preventDefault();
          send(own);
        }}
      >
        <input className="small" value={own} onChange={(e) => setOwn(e.target.value)} placeholder="Or answer in your own words" aria-label="Your answer" maxLength={4000} disabled={sending} />
        <button className="small" type="submit" disabled={sending || !own.trim()}>
          {sending ? "Sending…" : "Answer"}
        </button>
      </form>
      {problem && (
        <p className="problem small" role="alert">
          {problem}
        </p>
      )}
    </div>
  );
}

/** A question of several parts (a session's picker): choose or say an answer for each, then send them together. */
function Parts({ id, item, facet, question, parts, onAnswer }: { id: string; item: string; facet: ContextFacet; question: ContextQuestion; parts: ContextQuestionPart[]; onAnswer: (a: LiveAnswer) => void }) {
  const [answers, setAnswers] = useState<ContextAnswer[]>(() => parts.map(() => ({ selected: [], other: "" })));
  const [sending, setSending] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const set = (n: number, answer: ContextAnswer) => setAnswers(answers.map((a, i) => (i === n ? answer : a)));
  const send = (e: FormEvent) => {
    e.preventDefault();
    if (sending || !answersReady(answers, parts.length)) return;
    setSending(true);
    setProblem(null);
    const tidy = answers.map((a) => ({ selected: a.selected, other: (a.other ?? "").trim() || null }));
    void answerContextParts(id, item, facet.source, tidy)
      .then((r: ContextResult) => {
        if ("answer" in r) onAnswer(r.answer);
        else setProblem(contextAnswerProblem(r.problem, facet.sourceName, r.message));
      })
      .finally(() => setSending(false));
  };
  return (
    <form className="ctx-question ctx-parts" onSubmit={send}>
      <p className="small">
        <span className="muted">{question.asker ? `${question.asker} asks` : "Waiting on an answer"}: </span>
        {parts.length === 1 ? "" : `${parts.length} questions`}
      </p>
      {parts.map((part, n) => (
        <fieldset key={n} className="ctx-part" disabled={sending}>
          <legend className="small">
            {part.header && <span className="lab">{part.header} </span>}
            {part.text}
            {part.multiSelect && <span className="muted"> (choose any)</span>}
          </legend>
          {part.options.length > 0 && (
            <div className="ctx-options">
              {part.options.map((o) => (
                <button
                  key={o.label}
                  type="button"
                  className={`small${answers[n].selected.includes(o.label) ? " primary" : ""}`}
                  aria-pressed={answers[n].selected.includes(o.label)}
                  title={o.description ?? undefined}
                  onClick={() => set(n, toggleOption(answers[n], o.label, part.multiSelect))}
                >
                  {o.label}
                  {o.recommended && <span className="ctx-recommended"> (recommended)</span>}
                </button>
              ))}
            </div>
          )}
          <input
            className="small"
            value={answers[n].other ?? ""}
            onChange={(e) => set(n, { ...answers[n], other: e.target.value })}
            placeholder={part.options.length > 0 ? "Or in your own words" : "Your answer"}
            aria-label={`Your answer to: ${part.text}`}
            maxLength={2000}
          />
        </fieldset>
      ))}
      <button className="small" type="submit" disabled={sending || !answersReady(answers, parts.length)}>
        {sending ? "Sending…" : "Send answers"}
      </button>
      {problem && (
        <p className="problem small" role="alert">
          {problem}
        </p>
      )}
    </form>
  );
}
