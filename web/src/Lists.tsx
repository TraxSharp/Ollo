// Action items and Decisions: one list across meetings each, in the same table style.
import { useMemo, useState } from "react";
import { clock, hue, title, when, type Meeting, type Project } from "./format";
import { actionRows, decisionRows, filterActions, type ActionFilter, type ActionRow } from "./overview";
import { MaybeTag, useTick, type Notes } from "./Views";
import { SendTasks, taskOf } from "./Export";
import { BoxDoneIcon, BoxIcon } from "./icons";

type Shared = {
  /** The meetings to list (not archived). */
  meetings: Meeting[];
  /** Every meeting, for what later ones said about an item or a decision. */
  all: Meeting[];
  notes: Map<string, Notes>;
  projects: Project[];
  onSelect: (sha: string, at?: number | null) => void;
  onChanged: () => Promise<void>;
};

const short = (m: Meeting) => {
  const d = when(m);
  const today = new Date();
  if (d.toDateString() === today.toDateString()) return "Today";
  const y = new Date(today);
  y.setDate(today.getDate() - 1);
  if (d.toDateString() === y.toDateString()) return "Yesterday";
  return d.toLocaleDateString(undefined, { month: "short", day: "numeric", ...(d.getFullYear() === today.getFullYear() ? {} : { year: "numeric" }) });
};

/** This browser's choice, remembered. */
function useStored<T extends string>(key: string, initial: T, ok: (v: string) => v is T): [T, (v: T) => void] {
  const [value, setValue] = useState<T>(() => {
    try {
      const v = window.localStorage.getItem(key);
      return v !== null && ok(v) ? v : initial;
    } catch {
      return initial;
    }
  });
  return [
    value,
    (v) => {
      setValue(v);
      try {
        window.localStorage.setItem(key, v);
      } catch {
        // Held for this visit.
      }
    },
  ];
}

/** The project picker the lists share: every project, or one. */
function ProjectFilter({ projects, value, onChange }: { projects: Project[]; value: string; onChange: (v: string) => void }) {
  return (
    <select className="project-filter" aria-label="Project" value={value} onChange={(e) => onChange(e.target.value)}>
      <option value="all">All projects</option>
      <option value="unfiled">Not in a project</option>
      {projects
        .filter((p) => !p.archived)
        .map((p) => (
          <option key={p.key} value={p.key}>
            {p.name}
          </option>
        ))}
    </select>
  );
}

const inProject = (m: Meeting, project: string) => (project === "all" ? true : project === "unfiled" ? !m.projectKey : m.projectKey === project);

const SAID: Record<string, [string, string]> = { Done: ["Done", "ok"], Progressed: ["Progressed", "busy"], Blocked: ["Blocked", "bad"] };

/** Every action item across meetings: yours, everyone's, or the done ones; tick one to mark it done here and in Obsidian. */
export function ActionsView({ meetings, all, notes, projects, onSelect, onChanged, project: initialProject }: Shared & { project: string }) {
  const { tick, problem } = useTick(onChanged);
  const [filter, setFilter] = useStored<ActionFilter>("ollo.actions.show", "mine", (v): v is ActionFilter => ["mine", "everyone", "done"].includes(v));
  const [project, setProject] = useState(initialProject);
  const rows = useMemo(() => actionRows(meetings.filter((m) => inProject(m, project)), notes, all), [meetings, notes, all, project]);
  const mine = filterActions(rows, "mine").length;
  const everyone = filterActions(rows, "everyone").length;
  const shown = filterActions(rows, filter);
  const [said, setSaid] = useState<string | null>(null);
  const say = (text: string) => {
    setSaid(text);
    window.setTimeout(() => setSaid((s) => (s === text ? null : s)), 6000);
  };
  const open = shown.filter((r) => !r.done);
  return (
    <>
      <div className="view-bar list-bar">
        <span className="segmented" role="tablist" aria-label="Which action items">
          {(
            [
              ["mine", `Mine · ${mine}`],
              ["everyone", `Everyone · ${everyone}`],
              ["done", "Done"],
            ] as [ActionFilter, string][]
          ).map(([k, label]) => (
            <button key={k} role="tab" aria-selected={filter === k} className={filter === k ? "on" : undefined} onClick={() => setFilter(k)}>
              {label}
            </button>
          ))}
        </span>
        <span className="grow" />
        <ProjectFilter projects={projects} value={project} onChange={setProject} />
        {open.length > 0 && (
          <SendTasks tasks={() => open.map((r) => taskOf(r.meeting, r.owner, r.task))} label={(app) => `Send open to ${app}`} onStatus={say} className="ghost" />
        )}
      </div>
      {said && (
        <p className="muted small" role="status">
          {said}
        </p>
      )}
      {problem && <p className="problem">{problem}</p>}
      {shown.length === 0 ? (
        <p className="empty">
          {rows.length === 0
            ? "No action items yet. They come with each meeting's summary."
            : filter === "done"
              ? "Nothing ticked off yet."
              : filter === "mine"
                ? "Nothing open for you. Everyone shows the rest."
                : "Nothing open."}
        </p>
      ) : (
        <div className="table card" role="table" aria-label="Action items">
          <div className="table-row table-head" role="row">
            <span role="columnheader" aria-label="Done" />
            <span role="columnheader">Item</span>
            <span role="columnheader">Who</span>
            <span role="columnheader">From</span>
            <span role="columnheader">Said</span>
          </div>
          {shown.map((r, i) => (
            <ActionLine key={`${r.meeting.sha256}-${i}-${r.task}`} r={r} onTick={tick} onSelect={onSelect} onStatus={say} />
          ))}
        </div>
      )}
    </>
  );
}

function ActionLine({
  r,
  onTick,
  onSelect,
  onStatus,
}: {
  r: ActionRow<Meeting>;
  onTick: (sha: string, task: string, done: boolean) => Promise<void>;
  onSelect: (sha: string, at?: number | null) => void;
  onStatus: (t: string) => void;
}) {
  const s = r.said ? SAID[r.said.status] : null;
  return (
    <div className={`table-row action-row${r.done ? " done" : ""}`} role="row" data-task={r.task}>
      <span role="cell">
        <button className="row-icon tick" role="checkbox" aria-checked={r.done} aria-label={r.done ? `Mark “${r.task}” not done` : `Mark “${r.task}” done`} onClick={() => void onTick(r.meeting.sha256, r.task, !r.done)}>
          {r.done ? <BoxDoneIcon /> : <BoxIcon />}
        </button>
      </span>
      <span role="cell" className="cell-item">
        <span className="item-text">{r.task}</span>
        {r.maybe && <MaybeTag />}
        {s && !r.done && (
          <span className={`pill ${s[1]}`} title={`${r.said!.status} in ${title(r.said!.by as Meeting)}`}>
            {s[0]}
          </span>
        )}
        {!r.done && <SendTasks tasks={() => [taskOf(r.meeting, r.owner, r.task)]} onStatus={onStatus} className="link small send-task" />}
      </span>
      <span role="cell" className="cell-who" style={r.owner === "You" ? undefined : { color: `hsl(${hue(r.owner)} 60% var(--speaker-l))` }}>
        {r.who}
      </span>
      <span role="cell" className="cell-from">
        <button className="link meeting-link" title={r.at != null ? `Open it where this was said (${clock(r.at)})` : "Open the meeting"} onClick={() => onSelect(r.meeting.sha256, r.at)}>
          {title(r.meeting)}
        </button>
      </span>
      <span role="cell" className="muted small">
        {short(r.meeting)}
      </span>
    </div>
  );
}

/** Every decision across meetings, newest first, with the later meeting that changed it, if one did. */
export function DecisionsView({ meetings, all, notes, projects, onSelect, project: initialProject }: Shared & { project: string }) {
  const [project, setProject] = useState(initialProject);
  const [changedOnly, setChangedOnly] = useState(false);
  const rows = useMemo(() => decisionRows(meetings.filter((m) => inProject(m, project)), notes, all), [meetings, notes, all, project]);
  const shown = changedOnly ? rows.filter((r) => r.changedBy) : rows;
  const changed = rows.filter((r) => r.changedBy).length;
  return (
    <>
      <div className="view-bar list-bar">
        <span className="segmented" role="tablist" aria-label="Which decisions">
          <button role="tab" aria-selected={!changedOnly} className={!changedOnly ? "on" : undefined} onClick={() => setChangedOnly(false)}>
            All · {rows.length}
          </button>
          <button role="tab" aria-selected={changedOnly} className={changedOnly ? "on" : undefined} onClick={() => setChangedOnly(true)}>
            Changed since · {changed}
          </button>
        </span>
        <span className="grow" />
        <ProjectFilter projects={projects} value={project} onChange={setProject} />
      </div>
      {shown.length === 0 ? (
        <p className="empty">{rows.length === 0 ? "No decisions recorded yet." : "No decision here was changed by a later meeting."}</p>
      ) : (
        <div className="table card decisions-table" role="table" aria-label="Decisions">
          <div className="table-row table-head" role="row">
            <span role="columnheader">Decision</span>
            <span role="columnheader">Meeting</span>
            <span role="columnheader">Date</span>
            <span role="columnheader">Changed by</span>
          </div>
          {shown.map((r, i) => (
            <div key={`${r.meeting.sha256}-${i}`} className={`table-row decision-row${r.changedBy ? " changed" : ""}`} role="row">
              <span role="cell" className="cell-item">
                <span className="item-text">{r.text}</span>
                {r.maybe && <MaybeTag />}
              </span>
              <span role="cell" className="cell-from">
                <button className="link meeting-link" onClick={() => onSelect(r.meeting.sha256, r.at)}>
                  {title(r.meeting)}
                </button>
              </span>
              <span role="cell" className="muted small">
                {short(r.meeting)}
              </span>
              <span role="cell" className="cell-changed">
                {r.changedBy ? (
                  <button className="link meeting-link changed-by" title={`Now: ${r.changedBy.decision}`} onClick={() => onSelect(r.changedBy!.meeting.sha256)}>
                    {title(r.changedBy.meeting as Meeting)}
                  </button>
                ) : (
                  <span className="muted small">·</span>
                )}
              </span>
            </div>
          ))}
        </div>
      )}
    </>
  );
}
