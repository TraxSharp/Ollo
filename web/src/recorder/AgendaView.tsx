import { useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import {
  actionLead,
  agendaOrder,
  catchUpFrom,
  clock,
  moveFocus,
  reversalLead,
  statusWord,
  talkLine,
  type AgendaItem,
  type CatchUpSince,
  type LiveAgendaView,
} from "./agenda";
import { catchUp, judge, setAgenda } from "./agendaApi";
import type { LiveAnswer } from "./live";
import "./agenda.css";

interface Props {
  /** The recording's id, for the agenda's routes. */
  id: string;
  agenda: LiveAgendaView | null;
  /** Seconds into the recording of its newest line, for "Catch me up". */
  lastEnd: number;
  /** An answer from one of the agenda's routes, to show at once. */
  onAnswer: (answer: LiveAnswer) => void;
  /** The recording has stopped: nothing more to ask of it. */
  ended?: boolean;
}

const catchUpProblems: Record<string, string> = {
  WAITING_FOR_MODEL: "Waiting for the model (a summary is using it)…",
  FAILED: "The model didn't make a recap. Try again.",
  NOTHING_SAID: "Nobody spoke in that stretch.",
};

/**
 * The live agenda, as the server keeps it: cards from earlier meetings, open questions (answered ones move down), the
 * Brief's items ticking off, tasks with who took them on, decisions, the meeting type's sections, talk time, "Catch me
 * up", and "Not discussed yet" at the bottom (emphasised near the end). Keyboard: j/k or ↓/↑ move between items, y
 * keeps one, n dismisses it. Nothing here takes focus on its own or makes a sound.
 */
export function AgendaView({ id, agenda, lastEnd, onAnswer, ended }: Props) {
  const box = useRef<HTMLDivElement>(null);
  const [since, setSince] = useState<CatchUpSince>("5");
  const [busy, setBusy] = useState(false);
  if (!agenda) return null;
  if (!agenda.on) return <p className="agenda-off muted small">The live agenda is off (Settings → Recording).</p>;

  const order = agendaOrder(agenda).map((i) => i.id);
  const focusItem = (itemId: string | null) => {
    if (!itemId) return;
    box.current?.querySelector<HTMLElement>(`[data-item="${CSS.escape(itemId)}"]`)?.focus();
  };
  const decide = (itemId: string, keep: boolean) => {
    if (!keep) focusItem(moveFocus(order.filter((x) => x !== itemId), order[order.indexOf(itemId) - 1] ?? null, 1));
    void judge(id, itemId, keep).then((a) => a && onAnswer(a)).catch(() => undefined);
  };
  const onKey = (e: KeyboardEvent<HTMLDivElement>) => {
    const target = e.target as HTMLElement;
    if (e.metaKey || e.ctrlKey || e.altKey || ["INPUT", "SELECT", "TEXTAREA"].includes(target.tagName)) return;
    const itemId = target.closest<HTMLElement>("[data-item]")?.dataset.item ?? null;
    const key = e.key;
    if (key === "j" || key === "ArrowDown" || key === "k" || key === "ArrowUp") focusItem(moveFocus(order, itemId, key === "j" || key === "ArrowDown" ? 1 : -1));
    else if ((key === "y" || key === "n") && itemId) decide(itemId, key === "y");
    else return;
    e.preventDefault();
    e.stopPropagation();
  };
  const row = (item: AgendaItem, body: ReactNode) => (
    <li key={item.id} data-item={item.id} tabIndex={0} className={`agenda-item ${item.kind} ${item.status.toLowerCase()}${item.kept ? " kept" : ""}`}>
      <span className="agenda-body">{body}</span>
      <span className="agenda-judge">
        <button className="link small" title="Keep (y)" aria-label="Keep" tabIndex={-1} onClick={() => decide(item.id, true)}>
          ✓
        </button>
        <button className="link small" title="Dismiss (n)" aria-label="Dismiss" tabIndex={-1} onClick={() => decide(item.id, false)}>
          ×
        </button>
      </span>
    </li>
  );
  const when = (at: number | null | undefined) => (at == null ? null : <span className="live-time">{clock(at)}</span>);
  const word = (item: AgendaItem) => statusWord(item.status) && <span className="agenda-status">{statusWord(item.status)}{item.statusAt != null && <> at {clock(item.statusAt)}</>}</span>;
  const list = (title: string, items: AgendaItem[], body: (i: AgendaItem) => ReactNode, cls = "") =>
    items.length > 0 && (
      <section className={`agenda-group ${cls}`} aria-label={title}>
        <h3>{title}</h3>
        <ul>{items.map((i) => row(i, body(i)))}</ul>
      </section>
    );
  const talk = talkLine(agenda.talk);
  const sections = agenda.sections.filter((s) => s.items.length > 0);
  const recap = agenda.catchUp;

  return (
    <div className={`agenda${agenda.wrapUp ? " wrap-up" : ""}`} ref={box} onKeyDown={onKey} aria-label="Live agenda" role="region">
      <div className="agenda-tools">
        {talk && (
          <span className="agenda-talk" title="Shares of speech so far">
            {talk}
          </span>
        )}
        {!ended && (
          <>
            <button className="small" disabled={busy || recap?.pending} onClick={() => {
              setBusy(true);
              void catchUp(id, catchUpFrom(since, lastEnd)).then((a) => a && onAnswer(a)).catch(() => undefined).finally(() => setBusy(false));
            }}>
              Catch me up
            </button>
            <select className="small" aria-label="Catch up since" value={since} onChange={(e) => setSince(e.target.value as CatchUpSince)}>
              <option value="5">last 5 min</option>
              <option value="10">last 10 min</option>
              <option value="start">since the start</option>
            </select>
            <button className={`small${agenda.wrapUp ? " on" : ""}`} aria-pressed={agenda.wrapUp} onClick={() => {
              void setAgenda(id, { wrapUp: !agenda.wrapUp }).then((a) => a && onAnswer(a)).catch(() => undefined);
            }}>
              Wrap up
            </button>
          </>
        )}
      </div>
      {agenda.talk?.note && <p className="agenda-note muted small">{agenda.talk.note}</p>}
      {recap && (
        <div className="agenda-recap" aria-live="polite">
          <span className="muted small">Catch-up, {clock(recap.from)}–{clock(recap.to)}: </span>
          {recap.pending ? <span className="muted">{catchUpProblems[recap.problem ?? ""] ?? "Writing a recap…"}</span> : recap.recap ? <span className="agenda-recap-text">{recap.recap}</span> : <span className="muted">{catchUpProblems[recap.problem ?? "FAILED"]}</span>}
        </div>
      )}
      {list("From earlier meetings", agenda.recalls, (i) => (
        <>
          <strong>{i.kind === "reversal" && i.from ? reversalLead(i.from.date) : "Earlier"}:</strong> {i.text}{" "}
          {i.from && (
            <a className="muted small" href={`/?meeting=${i.from.sha256}`} target="_blank" rel="noreferrer">
              {i.from.title}, {new Date(i.from.date).toLocaleDateString()}
            </a>
          )}
        </>
      ), "recalls")}
      {list("Questions", agenda.questions, (i) => (
        <>
          {when(i.at)} <span className="agenda-text">{i.text}</span> {word(i)}
        </>
      ), "questions")}
      {list("Brief", agenda.brief, (i) => (
        <>
          <span className="agenda-check" aria-hidden>{i.status === "Done" ? "☑" : "☐"}</span> {i.owner && <strong>{i.owner}: </strong>}
          <span className="agenda-text">{i.text}</span> {word(i)}
        </>
      ), "brief")}
      {list("Taken on", agenda.actions, (i) => (
        <>
          {when(i.at)} <strong>{actionLead(i.status)}:</strong> {i.text}
        </>
      ), "actions")}
      {list("Decided", agenda.decisions, (i) => (
        <>
          {when(i.at)} {i.text}
        </>
      ), "decisions")}
      {sections.map((s) => (
        <div key={s.name}>{list(s.name, s.items, (i) => <>{when(i.at)} {i.text}</>, "section")}</div>
      ))}
      {list("Not discussed yet", agenda.notDiscussed, (i) => (
        <>
          {i.kind === "question" ? <span className="muted small">Question: </span> : i.owner && <strong>{i.owner}: </strong>}
          {i.text}
        </>
      ), "not-discussed")}
    </div>
  );
}
