import { useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import {
  actionLead,
  agendaOrder,
  catchUpFrom,
  clock,
  moveFocus,
  reversalLead,
  statusWord,
  type AgendaItem,
  type CatchUpSince,
  type LiveAgendaView,
  isWebLink,
} from "./agenda";
import { briefGroups, briefRefText, waitingCount, type AgendaWaiting } from "./brief";
import { catchUp, judge, setAgenda } from "./agendaApi";
import type { LiveAnswer } from "./live";
import { BackIcon, BlockedIcon, BoxDoneIcon, BoxHalfIcon, BoxIcon, CheckIcon, CloseIcon, DecisionIcon, FlagIcon, AskIcon } from "../icons";
import { ContextCards } from "./ContextCards";
import { FileWork } from "../FilePicker";
import { filingProblem } from "../filing";
import { fileLive, liveFilingOptions } from "../filingApi";
import "./agenda.css";

interface Props {
  /** The recording's id, for the agenda's routes. */
  id: string;
  agenda: LiveAgendaView | null;
  /** An answer from one of the agenda's routes, to show at once. */
  onAnswer: (answer: LiveAnswer) => void;
  /** More for the "from last time" card, after the agenda's own (the Brief's recent decisions). */
  earlier?: ReactNode;
  /** The meeting's title, when the page knows it (the calendar event's): what filed work says it came from. */
  meeting?: string | null;
}

const catchUpProblems: Record<string, string> = {
  WAITING_FOR_MODEL: "Waiting for the model (a summary is using it)…",
  FAILED: "The model didn't make a recap. Try again.",
  NOTHING_SAID: "Nobody spoke in that stretch.",
};

/** "Catch me up" (since when) and "Wrap up", for the live view's header. */
export function AgendaTools({ id, agenda, lastEnd, onAnswer }: { id: string; agenda: LiveAgendaView | null; lastEnd: number; onAnswer: (a: LiveAnswer) => void }) {
  const [since, setSince] = useState<CatchUpSince>("5");
  const [busy, setBusy] = useState(false);
  if (!agenda?.on) return null;
  const recap = agenda.catchUp;
  return (
    <span className="agenda-tools">
      <span className="split catch-up">
        <button
          className="split-main"
          disabled={busy || recap?.pending}
          onClick={() => {
            setBusy(true);
            void catchUp(id, catchUpFrom(since, lastEnd))
              .then((a) => a && onAnswer(a))
              .catch(() => undefined)
              .finally(() => setBusy(false));
          }}
        >
          Catch me up
        </button>
        <select className="split-more" aria-label="Catch up since" value={since} onChange={(e) => setSince(e.target.value as CatchUpSince)}>
          <option value="5">last 5 min</option>
          <option value="10">last 10 min</option>
          <option value="start">since the start</option>
        </select>
      </span>
      <button
        className={agenda.wrapUp ? "on" : undefined}
        aria-pressed={agenda.wrapUp}
        onClick={() => {
          void setAgenda(id, { wrapUp: !agenda.wrapUp })
            .then((a) => a && onAnswer(a))
            .catch(() => undefined);
        }}
      >
        Wrap up
      </button>
    </span>
  );
}

/**
 * What waits on you in GitHub and the context servers, read as the recording starts: folded away under its count, grouped by
 * kind. One whose issue or pull request has been named is marked Discussed, with a way to its card.
 */
function Waiting({ items, onShow }: { items: AgendaWaiting[]; onShow: (item: string) => void }) {
  if (items.length === 0) return null;
  return (
    <details className="agenda-group waiting">
      <summary>
        <h3>Waiting on you</h3> <span className="muted small">{waitingCount(items)}</span>
      </summary>
      {briefGroups(items).map((g) => (
        <div key={g.kind} className="waiting-kind">
          <span className="muted small">{g.label}</span>
          <ul>
            {g.items.map((i, n) => (
              <li key={`${i.source}-${i.ref ?? n}`} className={`waiting-row${i.discussed ? " discussed" : ""}`}>
                <span className="waiting-text">
                  {isWebLink(i.url) ? (
                    <a href={i.url} target="_blank" rel="noreferrer noopener">
                      {i.title}
                    </a>
                  ) : (
                    i.title
                  )}{" "}
                  <span className="muted small">
                    {briefRefText(i.ref) && <>{briefRefText(i.ref)} · </>}
                    {i.why}
                  </span>
                </span>
                {i.discussed &&
                  (i.item ? (
                    <button className="pill ok" title="Show its card" onClick={() => onShow(i.item ?? "")}>
                      Discussed
                    </button>
                  ) : (
                    <span className="pill ok">Discussed</span>
                  ))}
              </li>
            ))}
          </ul>
        </div>
      ))}
    </details>
  );
}

/**
 * The live agenda, as the server keeps it: issues and pull requests named (what's being discussed right now) on top,
 * then two cards. Now: open questions (answered ones move down), tasks taken on with who took them, decisions, and the
 * meeting type's sections. From last time: what waits on you in GitHub and the context servers (folded), the Brief's items
 * ticking off, cards from earlier meetings, "Not discussed yet" (emphasised near the end), and talk time. A recap from
 * "Catch me up" sits above them. Keyboard: j/k or ↓/↑ move between items, y keeps one, n dismisses it. Nothing here
 * takes focus on its own or makes a sound.
 */
export function AgendaView({ id, agenda, onAnswer, earlier, meeting = null }: Props) {
  const box = useRef<HTMLDivElement>(null);
  if (!agenda) return null;
  if (!agenda.on) return <p className="agenda-off muted small">The live agenda is off (Settings → Live agenda).</p>;

  const order = agendaOrder(agenda).map((i) => i.id);
  const focusItem = (itemId: string | null) => {
    if (!itemId) return;
    box.current?.querySelector<HTMLElement>(`[data-item="${CSS.escape(itemId)}"]`)?.focus();
  };
  const decide = (itemId: string, keep: boolean) => {
    if (!keep) focusItem(moveFocus(order.filter((x) => x !== itemId), order[order.indexOf(itemId) - 1] ?? null, 1));
    void judge(id, itemId, keep)
      .then((a) => a && onAnswer(a))
      .catch(() => undefined);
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
  const when = (at: number | null | undefined) => (at == null ? null : <span className="live-time">{clock(at)}</span>);
  // An action or decision can be filed out (an issue, a comment…), only when you press Send in its picker.
  const file = (item: AgendaItem) => (
    <FileWork
      filed={item.filed ?? []}
      load={() => liveFilingOptions(id, item.id, meeting)}
      send={(pick) =>
        fileLive(id, item.id, pick, meeting).then((a) => {
          if (!("ok" in a)) return filingProblem(a.problem, a.message);
          onAnswer(a.ok);
          return null;
        })
      }
    />
  );
  const word = (item: AgendaItem) =>
    statusWord(item.status) && (
      <span className={`pill agenda-status ${item.status === "Blocked" ? "bad" : item.status === "Progressed" ? "busy" : "ok"}`}>
        {statusWord(item.status)}
        {item.statusAt != null && <> {clock(item.statusAt)}</>}
      </span>
    );
  const row = (item: AgendaItem, icon: ReactNode, body: ReactNode, end?: ReactNode) => (
    <li key={item.id} data-item={item.id} tabIndex={0} className={`agenda-item ${item.kind} ${item.status.toLowerCase()}${item.kept ? " kept" : ""}`}>
      <span className="agenda-icon">{icon}</span>
      <span className="agenda-body">{body}</span>
      <span className="agenda-end">
        {end}
        <span className="agenda-judge">
          <button className="mini" title="Keep (y)" aria-label="Keep" tabIndex={-1} onClick={() => decide(item.id, true)}>
            <CheckIcon />
          </button>
          <button className="mini" title="Dismiss (n)" aria-label="Dismiss" tabIndex={-1} onClick={() => decide(item.id, false)}>
            <CloseIcon />
          </button>
        </span>
      </span>
    </li>
  );
  const list = (label: string, items: AgendaItem[], render: (i: AgendaItem) => ReactNode, cls = "", heading = label) =>
    items.length > 0 && (
      <section className={`agenda-group ${cls}`} aria-label={label}>
        <h3>{heading}</h3>
        <ul>{items.map(render)}</ul>
      </section>
    );
  const sections = agenda.sections.filter((s) => s.items.length > 0);
  const recap = agenda.catchUp;
  const talk = agenda.talk && agenda.talk.you + agenda.talk.call > 0 ? agenda.talk : null;
  const now = agenda.questions.length + agenda.actions.length + agenda.decisions.length + sections.length > 0;
  const waiting = agenda.waiting ?? [];
  const before = agenda.brief.length + agenda.recalls.length + agenda.notDiscussed.length + waiting.length > 0 || !!earlier;

  return (
    <div className={`agenda${agenda.wrapUp ? " wrap-up" : ""}`} ref={box} onKeyDown={onKey} aria-label="Live agenda" role="region">
      {recap && (
        <div className="agenda-recap" aria-live="polite">
          <span className="muted small">
            Catch-up, {clock(recap.from)}–{clock(recap.to)}:{" "}
          </span>
          {recap.pending ? (
            <span className="muted">{catchUpProblems[recap.problem ?? ""] ?? "Writing a recap…"}</span>
          ) : recap.recap ? (
            <span className="agenda-recap-text">{recap.recap}</span>
          ) : (
            <span className="muted">{catchUpProblems[recap.problem ?? "FAILED"]}</span>
          )}
        </div>
      )}
      {agenda.talk?.note && <p className="agenda-note muted small">{agenda.talk.note}</p>}
      <ContextCards id={id} items={agenda.context ?? []} onAnswer={onAnswer} onJudge={decide} />
      <div className="agenda-cards">
        <div className="card agenda-card now">
          {list("Questions", agenda.questions, (i) => row(i, <AskIcon />, <span className="agenda-text">{i.text}</span>, <>{word(i)}{when(i.at)}</>), "questions", "Open questions")}
          {list("Taken on", agenda.actions, (i) => row(i, <BoxDoneIcon />, <><strong>{actionLead(i.status)}:</strong> {i.text}</>, <>{file(i)}{when(i.at)}</>), "actions")}
          {list("Decided", agenda.decisions, (i) => row(i, <DecisionIcon />, i.text, <>{file(i)}{when(i.at)}</>), "decisions")}
          {sections.map((s) => (
            <div key={s.name}>{list(s.name, s.items, (i) => row(i, <FlagIcon />, i.text, when(i.at)), "section")}</div>
          ))}
          {!now && <p className="muted small agenda-empty">Questions, tasks taken on, decisions and the type's sections show here as they're said.</p>}
        </div>
        <div className="card agenda-card earlier">
          <Waiting items={waiting} onShow={focusItem} />
          {list(
            "Brief",
            agenda.brief,
            (i) =>
              row(
                i,
                i.status === "Done" ? <BoxDoneIcon /> : i.status === "Blocked" ? <BlockedIcon /> : i.status === "Progressed" ? <BoxHalfIcon /> : <BoxIcon />,
                <>
                  <span className="agenda-check" aria-hidden>
                    {i.status === "Done" ? "☑" : "☐"}
                  </span>{" "}
                  {i.owner && <strong>{i.owner}: </strong>}
                  <span className="agenda-text">{i.text}</span>
                </>,
                word(i),
              ),
            "brief",
            "From last time",
          )}
          {list(
            "From earlier meetings",
            agenda.recalls,
            (i) =>
              row(
                i,
                <BackIcon />,
                <>
                  <span className="muted small recall-from">
                    {i.kind === "reversal" && i.from ? reversalLead(i.from.date) : "Earlier"}
                    {i.from && (
                      <>
                        {" · "}
                        <a href={`/?meeting=${i.from.sha256}`} target="_blank" rel="noreferrer">
                          {i.from.title}, {new Date(i.from.date).toLocaleDateString()}
                        </a>
                      </>
                    )}
                  </span>
                  <span className="recall-text">{i.text}</span>
                </>,
              ),
            "recalls",
            "Recall",
          )}
          {list(
            "Not discussed yet",
            agenda.notDiscussed,
            (i) => row(i, i.kind === "question" ? <AskIcon /> : <BoxIcon />, <>{i.kind === "question" ? <span className="muted small">Question: </span> : i.owner && <strong>{i.owner}: </strong>}{i.text}</>),
            "not-discussed",
          )}
          {earlier}
          {!before && <p className="muted small agenda-empty">Pick a project for its Brief: its open action items tick off here as they come up.</p>}
          {talk && (
            <div className="talk" title="Shares of speech so far">
              <div className="talk-line small">
                <span>
                  <span className="you">You</span> {Math.round(talk.youShare * 100)}%
                </span>
                <span>
                  <span className="call">Call</span> {Math.round(talk.callShare * 100)}%
                </span>
              </div>
              <div className="talk-bar" aria-hidden>
                <span className="you" style={{ width: `${talk.youShare * 100}%` }} />
                <span className="call" style={{ width: `${talk.callShare * 100}%` }} />
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
