// Home: the next calendar event (in the Mac app) and what waits on you in GitHub and the context servers before it, what needs
// you, the latest meetings and your open action items.
import { useEffect, useMemo, useState } from "react";
import { duration, hue, title, when, type Meeting, type Project } from "./format";
import { actionRows, filterActions, needKey, needs, newestFirst, startsIn, type Need } from "./overview";
import { useTick, type Notes } from "./Views";
import { useCalendarNext } from "./calendar/hooks";
import { attendeeNames, type CalendarEvent } from "./calendar/event";
import { contextBrief } from "./recorder/contextApi";
import { briefGroups, briefProblemText, briefRefText, type ContextBrief } from "./recorder/brief";
import { isWebLink } from "./recorder/agenda";
import { BoxDoneIcon, BoxHalfIcon, BoxIcon, BlockedIcon } from "./icons";

const LATER = "ollo.home.later";

function readLater(): Set<string> {
  try {
    return new Set(JSON.parse(window.localStorage.getItem(LATER) ?? "[]") as string[]);
  } catch {
    return new Set();
  }
}

const dayTime = (m: Meeting) => {
  const d = when(m);
  const today = new Date();
  const y = new Date(today);
  y.setDate(today.getDate() - 1);
  const day = d.toDateString() === today.toDateString() ? "Today" : d.toDateString() === y.toDateString() ? "Yesterday" : d.toLocaleDateString(undefined, { month: "short", day: "numeric" });
  return [day, d.toLocaleTimeString(undefined, { hour: "numeric", minute: "2-digit" })];
};

export function HomeView({
  meetings,
  notes,
  projects,
  recording,
  onSelect,
  onReview,
  onRecord,
  onAllActions,
  onAllMeetings,
  onChanged,
}: {
  /** Every meeting not discarded. */
  meetings: Meeting[];
  notes: Map<string, Notes>;
  projects: Project[];
  /** A recording is going: the calendar card doesn't offer another. */
  recording: boolean;
  onSelect: (sha: string, at?: number | null) => void;
  onReview: (sha: string) => void;
  onRecord: () => void;
  onAllActions: () => void;
  onAllMeetings: () => void;
  onChanged: () => Promise<void>;
}) {
  const live = useMemo(() => meetings.filter((m) => !m.archived), [meetings]);
  const [later, setLater] = useState(readLater);
  const putOff = (n: Need<Meeting>) => {
    const next = new Set(later).add(needKey(n));
    setLater(next);
    try {
      window.localStorage.setItem(LATER, JSON.stringify([...next].slice(-300)));
    } catch {
      // Shown again next visit.
    }
  };
  const needed = useMemo(() => needs(live, notes, Date.now(), later), [live, notes, later]);
  const recent = useMemo(() => newestFirst(live).slice(0, 5), [live]);
  const mine = useMemo(() => filterActions(actionRows(live, notes), "mine"), [live, notes]);
  const { tick, problem } = useTick(onChanged);
  const byKey = new Map(projects.map((p) => [p.key, p]));
  const next = useCalendarNext(true);

  return (
    <div className="home">
      <div className="home-main">
        {next && <NextEvent event={next} recording={recording} onRecord={onRecord} />}
        <WaitingOnYou beforeMeeting={!!next} />
        <section className="home-section needs" aria-label="Needs you">
          <div className="section-title">
            <h2 className="h2">Needs you</h2>
            {needed.length > 0 && <span className="muted small">{needed.length}</span>}
          </div>
          {needed.length === 0 ? (
            <p className="muted small">Nothing waiting: no summaries to review, meetings to file or changed decisions.</p>
          ) : (
            <ul className="need-list">
              {needed.slice(0, 8).map((n) => (
                <li key={needKey(n)} className={`need ${n.kind}`}>
                  <span className={`pill ${n.kind === "review" ? "ok" : n.kind === "file" ? "busy" : "bad"}`}>{n.kind === "review" ? "Review" : n.kind === "file" ? "File" : "Changed"}</span>
                  <span className="need-text">
                    {n.kind === "review" && (
                      <>
                        <strong>{title(n.meeting)}</strong>: {n.count === 1 ? "1 question, decision or action item" : `${n.count} questions, decisions and action items`} to keep or dismiss
                      </>
                    )}
                    {n.kind === "file" && (
                      <>
                        <strong>{title(n.meeting)}</strong> looks like <strong>{n.project.name}</strong>
                      </>
                    )}
                    {n.kind === "changed" && (
                      <>
                        <strong>{title(n.meeting)}</strong> changed a decision from {n.earlierTitle}, {new Date(n.earlierDate).toLocaleDateString(undefined, { month: "short", day: "numeric" })}: “{n.earlier}” is now “{n.decision}”
                      </>
                    )}
                  </span>
                  <span className="need-actions">
                    {n.kind === "review" && (
                      <button className="primary" onClick={() => onReview(n.meeting.sha256)}>
                        Review
                      </button>
                    )}
                    {n.kind === "file" && <button onClick={() => onSelect(n.meeting.sha256)}>File it</button>}
                    {n.kind === "changed" && (
                      <>
                        {n.earlierSha256 && meetings.some((m) => m.sha256 === n.earlierSha256) && (
                          <button className="ghost" onClick={() => onSelect(n.earlierSha256!)}>
                            Before
                          </button>
                        )}
                        <button className="ghost" onClick={() => onSelect(n.meeting.sha256)}>
                          Now
                        </button>
                      </>
                    )}
                    <button className="link small" title="Hide this here" onClick={() => putOff(n)}>
                      Later
                    </button>
                  </span>
                </li>
              ))}
            </ul>
          )}
        </section>

        <section className="home-section recent" aria-label="Recent meetings">
          <div className="section-title">
            <h2 className="h2">Recent meetings</h2>
            {live.length > recent.length && (
              <button className="link small" onClick={onAllMeetings}>
                All meetings
              </button>
            )}
          </div>
          {recent.length === 0 ? (
            <p className="muted">No meetings yet. Press Record when a meeting starts, or drop an audio or video file anywhere on this window.</p>
          ) : (
            <ul className="recent-list">
              {recent.map((m) => {
                const [day, time] = dayTime(m);
                const n = notes.get(m.sha256);
                const actions = n?.actionItems.length ?? 0;
                const p = m.projectKey ? byKey.get(m.projectKey) : undefined;
                return (
                  <li key={m.sha256}>
                    <button className="recent-meeting" onClick={() => onSelect(m.sha256)}>
                      <span className="recent-when">
                        {day}
                        <br />
                        {time}
                      </span>
                      <span className="recent-body">
                        <span className="recent-title">
                          <strong>{title(m)}</strong>
                          <span className="muted small">
                            {p && (
                              <>
                                {" · "}
                                <span className="dot" style={{ background: `hsl(${hue(p.key)} 65% 52%)` }} /> {p.name}
                              </>
                            )}
                            {duration(m.audioSeconds) && ` · ${duration(m.audioSeconds)}`}
                          </span>
                        </span>
                        {(n?.gist ?? m.gist) && <span className="muted small recent-gist">{n?.gist ?? m.gist}</span>}
                      </span>
                      {actions > 0 && <span className="chip quiet">{actions === 1 ? "1 action" : `${actions} actions`}</span>}
                    </button>
                  </li>
                );
              })}
            </ul>
          )}
        </section>
      </div>

      <aside className="home-side" aria-label="Your action items">
        <div className="section-title">
          <h2 className="h2">Your action items</h2>
          <span className="muted small">{mine.length} open</span>
        </div>
        {problem && <p className="problem">{problem}</p>}
        <div className="card rows-card">
          {mine.length === 0 ? (
            <p className="muted small">Nothing open for you.</p>
          ) : (
            <ul className="rows">
              {mine.slice(0, 12).map((r, i) => (
                <li key={`${r.meeting.sha256}-${i}`} className="row">
                  <button className="row-icon tick" role="checkbox" aria-checked={false} aria-label={`Mark “${r.task}” done`} onClick={() => void tick(r.meeting.sha256, r.task, true)}>
                    {r.said?.status === "Blocked" ? <BlockedIcon /> : r.said?.status === "Progressed" ? <BoxHalfIcon /> : r.said?.status === "Done" ? <BoxDoneIcon /> : <BoxIcon />}
                  </button>
                  <span className="row-text" title={r.task}>
                    {r.task}
                  </span>
                  <span className="row-end">
                    {r.said && <span className={`pill ${r.said.status === "Blocked" ? "bad" : r.said.status === "Done" ? "ok" : "busy"}`}>{r.said.status}</span>}
                    <button className="link small" title={title(r.meeting)} onClick={() => onSelect(r.meeting.sha256, r.at)}>
                      {dayTime(r.meeting)[0]}
                    </button>
                  </span>
                </li>
              ))}
            </ul>
          )}
        </div>
        <button className="link small" onClick={onAllActions}>
          All action items
        </button>
      </aside>
    </div>
  );
}

/** The next event on the Mac's calendars, with Record (shown only with one: in the Mac app, with the calendar on). */
function NextEvent({ event, recording, onRecord }: { event: CalendarEvent; recording: boolean; onRecord: () => void }) {
  const start = new Date(event.start);
  const end = new Date(event.end);
  const now = new Date();
  const people = attendeeNames(event);
  const t = (d: Date) => d.toLocaleTimeString(undefined, { hour: "numeric", minute: "2-digit" });
  return (
    <section className="card next-event" aria-label="Next on your calendar">
      <div className="next-event-text">
        <span className="muted small">Next on your calendar · {startsIn(start, now)}</span>
        <span className="h2">{event.title || "An event"}</span>
        <span className="muted small">
          {t(start)}–{t(end)}
          {people.length > 0 && ` · ${people.slice(0, 4).join(", ")}${people.length > 4 ? ` and ${people.length - 4} more` : ""}`}
        </span>
      </div>
      {!recording && (
        <button className="primary" onClick={onRecord}>
          Record
        </button>
      )}
    </section>
  );
}

/** How often Home asks again what waits on you (the server keeps it two minutes). */
const BRIEF_EVERY = 5 * 60_000;

/** The most of one kind shown before "and N more". */
const BRIEF_SHOWN = 4;

/**
 * What waits on you in GitHub and the context servers (GET /context/brief): reviews asked of you, your pull requests sent back
 * or failing, your issues, questions waiting on your answer; grouped by kind, each a link. Before your next meeting
 * when one is on the calendar. Nothing when no source is set up.
 */
function WaitingOnYou({ beforeMeeting }: { beforeMeeting: boolean }) {
  const [brief, setBrief] = useState<ContextBrief | null>(null);
  const [open, setOpen] = useState<Set<string>>(new Set());
  useEffect(() => {
    let live = true;
    const read = () => void contextBrief().then((b) => live && b && setBrief(b));
    read();
    const timer = window.setInterval(read, BRIEF_EVERY);
    return () => {
      live = false;
      window.clearInterval(timer);
    };
  }, []);
  if (!brief || brief.sources.length === 0) return null;
  const problem = briefProblemText(brief.problems);
  const several = new Set(brief.items.map((i) => i.source)).size > 1;
  return (
    <section className="home-section waiting" aria-label="Waiting on you">
      <div className="section-title">
        <h2 className="h2">{beforeMeeting ? "Before your next meeting" : "Waiting on you"}</h2>
        {brief.items.length > 0 && <span className="muted small">{brief.items.length}</span>}
      </div>
      {brief.items.length === 0 && !problem && <p className="muted small">Nothing waiting on you in the connected sources.</p>}
      {problem && <p className="muted small">{problem}</p>}
      {briefGroups(brief.items).map((g) => {
        const all = open.has(g.kind);
        const shown = all ? g.items : g.items.slice(0, BRIEF_SHOWN);
        return (
          <div key={g.kind} className="waiting-group">
            <h3 className="small">{g.label}</h3>
            <ul className="waiting-list">
              {shown.map((i, n) => (
                <li key={`${i.source}-${i.ref ? `${i.ref.owner}/${i.ref.repo}#${i.ref.number}` : n}`} className="waiting-item">
                  {isWebLink(i.url) ? (
                    <a href={i.url} target="_blank" rel="noreferrer noopener" className="waiting-title">
                      {i.title}
                    </a>
                  ) : (
                    <span className="waiting-title">{i.title}</span>
                  )}
                  <span className="muted small">
                    {briefRefText(i.ref) && <>{briefRefText(i.ref)} · </>}
                    {i.why}
                    {several && <> · {i.sourceName}</>}
                  </span>
                </li>
              ))}
            </ul>
            {g.items.length > shown.length && (
              <button className="link small" onClick={() => setOpen(new Set(open).add(g.kind))}>
                and {g.items.length - shown.length} more
              </button>
            )}
          </div>
        );
      })}
    </section>
  );
}
