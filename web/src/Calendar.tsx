import { useEffect, useMemo, useRef, useState } from "react";
import { draggable } from "./drag";
import { dayKey, duration, hue, stateLabel, timeLabel, title, when, type Meeting, type Project } from "./format";

export type CalendarMode = "list" | "week" | "month";

const MODE_KEY = "ollo.timeline.mode";

export function readCalendarMode(): CalendarMode {
  try {
    const v = window.localStorage.getItem(MODE_KEY);
    return v === "week" || v === "month" ? v : "list";
  } catch {
    return "list";
  }
}

export function saveCalendarMode(mode: CalendarMode) {
  try {
    window.localStorage.setItem(MODE_KEY, mode);
  } catch {
    // Not remembered.
  }
}

/** List, week or month: how the timeline is shown. */
export function CalendarModePicker({ mode, onMode }: { mode: CalendarMode; onMode: (m: CalendarMode) => void }) {
  const modes: [CalendarMode, string][] = [
    ["list", "List"],
    ["week", "Week"],
    ["month", "Month"],
  ];
  return (
    <div className="segmented" role="group" aria-label="Show the timeline as">
      {modes.map(([key, label]) => (
        <button key={key} className={mode === key ? "on" : ""} aria-pressed={mode === key} onClick={() => onMode(key)}>
          {label}
        </button>
      ))}
    </div>
  );
}

type Props = {
  mode: "week" | "month";
  meetings: Meeting[];
  projects: Project[];
  selected: string | null;
  onSelect: (sha: string) => void;
};

const startOfDay = (d: Date) => new Date(d.getFullYear(), d.getMonth(), d.getDate());
const addDays = (d: Date, n: number) => new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);

/** The first day of the week this locale starts on (Monday where the browser says so, otherwise Sunday). */
function weekStartDay(): number {
  try {
    const info = (new Intl.Locale(navigator.language) as unknown as { weekInfo?: { firstDay: number }; getWeekInfo?: () => { firstDay: number } });
    const first = info.getWeekInfo?.().firstDay ?? info.weekInfo?.firstDay;
    if (first) return first % 7;
  } catch {
    // Fall through.
  }
  return 0;
}

function startOfWeek(d: Date): Date {
  const first = weekStartDay();
  const back = (d.getDay() - first + 7) % 7;
  return addDays(startOfDay(d), -back);
}

const weekdayFormat = new Intl.DateTimeFormat(undefined, { weekday: "short" });
const shortDate = new Intl.DateTimeFormat(undefined, { month: "short", day: "numeric" });
const monthTitle = new Intl.DateTimeFormat(undefined, { month: "long", year: "numeric" });
const hourFormat = new Intl.DateTimeFormat(undefined, { hour: "numeric" });

const HOUR_PX = 48;
/** A meeting shorter than this still gets room for its title. */
const MIN_MINUTES = 25;

/** The meetings as a calendar: a week of days by the hour, or a month of days. */
export function Calendar({ mode, meetings, projects, selected, onSelect }: Props) {
  // The week or month shown: this one, to start.
  const [anchor, setAnchor] = useState(() => startOfDay(new Date()));
  const byKey = useMemo(() => {
    const map = new Map<string, Meeting[]>();
    for (const m of meetings) {
      const k = dayKey(when(m));
      map.set(k, [...(map.get(k) ?? []), m]);
    }
    for (const list of map.values()) list.sort((a, b) => when(a).getTime() - when(b).getTime());
    return map;
  }, [meetings]);
  const colors = useMemo(() => new Map(projects.map((p) => [p.key, `hsl(${hue(p.key)} 65% 52%)`])), [projects]);

  const step = (by: number) =>
    setAnchor((a) => (mode === "week" ? addDays(a, 7 * by) : new Date(a.getFullYear(), a.getMonth() + by, 1)));

  const heading =
    mode === "week"
      ? (() => {
          const s = startOfWeek(anchor);
          const e = addDays(s, 6);
          return `${shortDate.format(s)} – ${shortDate.format(e)}, ${e.getFullYear()}`;
        })()
      : monthTitle.format(anchor);

  // The newest meeting before the shown range, for "nothing here" to point at.
  const rangeStart = mode === "week" ? startOfWeek(anchor) : new Date(anchor.getFullYear(), anchor.getMonth(), 1);
  const rangeEnd = mode === "week" ? addDays(rangeStart, 7) : new Date(anchor.getFullYear(), anchor.getMonth() + 1, 1);
  const inRange = meetings.filter((m) => when(m) >= rangeStart && when(m) < rangeEnd);
  const latest = meetings.reduce<Meeting | null>((best, m) => (!best || when(m) > when(best) ? m : best), null);

  return (
    <div className="calendar">
      <div className="calendar-head">
        <div className="calendar-nav">
          <button onClick={() => step(-1)} aria-label={mode === "week" ? "Previous week" : "Previous month"}>
            ‹
          </button>
          <button onClick={() => setAnchor(startOfDay(new Date()))}>Today</button>
          <button onClick={() => step(1)} aria-label={mode === "week" ? "Next week" : "Next month"}>
            ›
          </button>
        </div>
        <h2>{heading}</h2>
        <span className="muted small">
          {inRange.length === 0 ? "No meetings" : inRange.length === 1 ? "1 meeting" : `${inRange.length} meetings`}
          {inRange.length === 0 && latest && (
            <>
              {" · "}
              <button className="link" onClick={() => setAnchor(startOfDay(when(latest)))}>
                go to the latest
              </button>
            </>
          )}
        </span>
      </div>
      {mode === "week" ? (
        <Week start={startOfWeek(anchor)} byKey={byKey} colors={colors} selected={selected} onSelect={onSelect} />
      ) : (
        <Month
          anchor={anchor}
          byKey={byKey}
          colors={colors}
          selected={selected}
          onSelect={onSelect}
        />
      )}
    </div>
  );
}

type Shared = {
  byKey: Map<string, Meeting[]>;
  colors: Map<string, string>;
  selected: string | null;
  onSelect: (sha: string) => void;
};

function tooltip(m: Meeting): string {
  return [title(m), timeLabel(when(m)), duration(m.audioSeconds), m.gist].filter(Boolean).join(" · ");
}

function Week({ start, byKey, colors, selected, onSelect }: Shared & { start: Date }) {
  const days = Array.from({ length: 7 }, (_, i) => addDays(start, i));
  const today = dayKey(new Date());
  const scroller = useRef<HTMLDivElement>(null);

  // Hours with meetings in this week, so it opens where they are (8 am when there are none).
  const all = days.flatMap((d) => byKey.get(dayKey(d)) ?? []);
  const firstHour = all.length ? Math.min(...all.map((m) => when(m).getHours())) : 8;
  useEffect(() => {
    if (scroller.current) scroller.current.scrollTop = Math.max(0, firstHour - 1) * HOUR_PX;
  }, [start.getTime(), firstHour]);

  return (
    <div className="week">
      <div className="week-days">
        <span />
        {days.map((d) => (
          <span key={d.getTime()} className={`week-day${dayKey(d) === today ? " today" : ""}`}>
            {weekdayFormat.format(d)} <strong>{d.getDate()}</strong>
          </span>
        ))}
      </div>
      <div className="week-grid" ref={scroller}>
        <div className="week-hours">
          {Array.from({ length: 24 }, (_, h) => (
            <span key={h} style={{ height: HOUR_PX }}>
              {h === 0 ? "" : hourFormat.format(new Date(2000, 0, 1, h))}
            </span>
          ))}
        </div>
        {days.map((d) => (
          <div key={d.getTime()} className={`week-col${dayKey(d) === today ? " today" : ""}`} style={{ height: 24 * HOUR_PX }}>
            {(byKey.get(dayKey(d)) ?? []).map((m) => {
              const at = when(m);
              const minutes = at.getHours() * 60 + at.getMinutes();
              const length = Math.max(MIN_MINUTES, (m.audioSeconds ?? 0) / 60);
              const color = m.projectKey ? colors.get(m.projectKey) : undefined;
              const state = stateLabel(m.state);
              return (
                <button
                  key={m.sha256}
                  {...draggable(m.sha256)}
                  className={`event${selected === m.sha256 ? " on" : ""}`}
                  style={{
                    top: (minutes / 60) * HOUR_PX,
                    height: Math.min((length / 60) * HOUR_PX, 24 * HOUR_PX - (minutes / 60) * HOUR_PX) - 2,
                    borderLeftColor: color,
                  }}
                  title={tooltip(m)}
                  onClick={() => onSelect(m.sha256)}
                >
                  <span className="event-title">{title(m)}</span>
                  <span className="event-time">
                    {timeLabel(at)}
                    {state.tone !== "done" && ` · ${state.text}`}
                  </span>
                </button>
              );
            })}
          </div>
        ))}
      </div>
    </div>
  );
}

function Month({ anchor, byKey, colors, selected, onSelect }: Shared & { anchor: Date }) {
  const first = new Date(anchor.getFullYear(), anchor.getMonth(), 1);
  const start = startOfWeek(first);
  const weeks = Math.ceil(((first.getTime() - start.getTime()) / 86_400_000 + new Date(anchor.getFullYear(), anchor.getMonth() + 1, 0).getDate()) / 7);
  const days = Array.from({ length: weeks * 7 }, (_, i) => addDays(start, i));
  const today = dayKey(new Date());
  const SHOWN = 3;
  const [open, setOpen] = useState<string | null>(null);

  return (
    <div className="month-grid" style={{ gridTemplateRows: `auto repeat(${weeks}, minmax(96px, 1fr))` }}>
      {days.slice(0, 7).map((d) => (
        <span key={`h${d.getDay()}`} className="month-weekday">
          {weekdayFormat.format(d)}
        </span>
      ))}
      {days.map((d) => {
        const k = dayKey(d);
        const list = byKey.get(k) ?? [];
        const expanded = open === k;
        const shown = expanded ? list : list.slice(0, SHOWN);
        return (
          <div key={k} className={`month-day${d.getMonth() !== anchor.getMonth() ? " outside" : ""}${k === today ? " today" : ""}`}>
            <span className="month-date">{d.getDate()}</span>
            {shown.map((m) => {
              const color = m.projectKey ? colors.get(m.projectKey) : undefined;
              return (
                <button
                  key={m.sha256}
                  {...draggable(m.sha256)}
                  className={`month-event${selected === m.sha256 ? " on" : ""}`}
                  title={tooltip(m)}
                  onClick={() => onSelect(m.sha256)}
                >
                  <span className="dot" style={{ background: color ?? "var(--line-strong)" }} />
                  <span className="muted">{timeLabel(when(m))}</span> {title(m)}
                </button>
              );
            })}
            {list.length > SHOWN && (
              <button className="link small" onClick={() => setOpen(expanded ? null : k)}>
                {expanded ? "Show fewer" : `${list.length - SHOWN} more`}
              </button>
            )}
          </div>
        );
      })}
    </div>
  );
}
