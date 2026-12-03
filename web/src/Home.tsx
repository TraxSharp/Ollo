// Home: the next calendar event (in the Mac app), what needs you, the latest meetings and your open action items.
import { useMemo, useState } from "react";
import { duration, hue, title, when, type Meeting, type Project } from "./format";
import { actionRows, filterActions, needKey, needs, newestFirst, startsIn, type Need } from "./overview";
import { useTick, type Notes } from "./Views";
import { useCalendarNext } from "./calendar/hooks";
import { attendeeNames } from "./calendar/event";
import { inApp } from "./key";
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

  return (
    <div className="home">
      <div className="home-main">
        {inApp() && <NextEvent recording={recording} onRecord={onRecord} />}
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

/** The next event on the Mac's calendars, with Record; nothing without one (or with the calendar off). */
function NextEvent({ recording, onRecord }: { recording: boolean; onRecord: () => void }) {
  const event = useCalendarNext(true);
  if (!event) return null;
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
