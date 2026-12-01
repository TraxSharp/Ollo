import { Working } from "./Working";
import { APP_COMMAND } from "./shortcuts";
import { draggable } from "./drag";
import { Fragment } from "react";
import {
  dayKey,
  dayLabel,
  duration,
  hue,
  monthKey,
  monthLabel,
  stateLabel,
  timeLabel,
  title,
  when,
  type Meeting,
  type Project,
} from "./format";

type Props = {
  meetings: Meeting[];
  projects: Project[];
  selected: string | null;
  onSelect: (sha: string) => void;
  /** Meetings whose notes have changes not yet pushed to the vault's GitHub repo (undefined: not set up). */
  unsynced?: ReadonlySet<string>;
  /** Whether there are meetings at all (only hidden by the filters), and how to show them all. */
  hasAny?: boolean;
  onShowAll?: () => void;
};

/** Newest first, in months and days, each meeting a stop on one vertical line. */
export function Timeline({ meetings, projects, selected, onSelect, unsynced, hasAny, onShowAll }: Props) {
  if (meetings.length === 0)
    return hasAny ? (
      <div className="empty">
        <p>Nothing here with these filters.</p>
        {onShowAll && (
          <p>
            <button onClick={onShowAll}>Show all meetings</button>
          </p>
        )}
      </div>
    ) : (
      <div className="empty">
        <p>No meetings yet.</p>
        <p className="muted">Press Record when a meeting starts, or drop an audio or video file anywhere on this window.</p>
        <p>
          <button className="primary" onClick={() => window.dispatchEvent(new CustomEvent(APP_COMMAND, { detail: "record" }))}>
            Record
          </button>
        </p>
      </div>
    );

  const sorted = [...meetings].sort((a, b) => when(b).getTime() - when(a).getTime());
  const byName = new Map(projects.map((p) => [p.key, p]));
  let lastMonth = "";
  let lastDay = "";

  return (
    <ol className="timeline">
      {sorted.map((m) => {
        const at = when(m);
        const month = monthKey(at);
        const day = dayKey(at);
        const showMonth = month !== lastMonth;
        const showDay = day !== lastDay;
        lastMonth = month;
        lastDay = day;
        const project = m.projectKey ? byName.get(m.projectKey) : undefined;
        const state = stateLabel(m.state);
        const meta = [duration(m.audioSeconds), m.speakers ? `${m.speakers} speaker${m.speakers === 1 ? "" : "s"}` : null].filter(Boolean);
        return (
          <Fragment key={m.sha256}>
            {showMonth && <li className="month">{monthLabel(at)}</li>}
            {showDay && <li className="day">{dayLabel(at)}</li>}
            <li className="stop">
              <span className="stop-time">{timeLabel(at)}</span>
              <span className="stop-dot" style={project ? { borderColor: `hsl(${hue(project.key)} 65% 52%)` } : undefined} />
              <button
                {...draggable(m.sha256)}
                className={`card${selected === m.sha256 ? " on" : ""}`}
                onClick={() => onSelect(m.sha256)}
                aria-current={selected === m.sha256 ? "true" : undefined}
              >
                <span className="card-top">
                  <span className={`card-title${m.title ? "" : " untitled"}`}>{title(m)}</span>
                  {state.tone !== "done" && <span className={`chip ${state.tone}`}>
                    {state.tone === "busy" && <Working size={11} />}
                    {state.text}
                  </span>}
                  {unsynced?.has(m.sha256) && (
                    <span className="unsynced" title="This meeting's note has changes not yet synced with GitHub">
                      not synced
                    </span>
                  )}
                </span>
                <span className="card-meta">
                  {project && (
                    <span className="project-chip">
                      <span className="dot" style={{ background: `hsl(${hue(project.key)} 65% 52%)` }} />
                      {project.name}
                    </span>
                  )}
                  {meta.length > 0 && <span className="muted">{meta.join(" · ")}</span>}
                  {m.tags.map((t) => (
                    <span key={t} className="tag small">
                      #{t}
                    </span>
                  ))}
                </span>
                {m.gist && <span className="card-gist">{m.gist}</span>}
                {m.notes && <span className="card-notes">{m.notes}</span>}
              </button>
            </li>
          </Fragment>
        );
      })}
    </ol>
  );
}
