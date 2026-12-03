import { useState, type ReactNode } from "react";
import { archiveProject, createProject, renameProject, setKeepLocal, setProjectType, type TimelineResult } from "./trax/index.g";
import { modelKey, modelStatusLabel } from "./cloud";
import { TypeSelect, useMeetingTypes } from "./MeetingTypes";
import { typeName } from "./meetingTypes";
import { dropTarget } from "./drag";
import { Logo } from "./Logo";
import { askApp, inApp } from "./key";
import { hue, problemText, type Meeting, type Project, modelLabel, speechToolsHelp } from "./format";
import { ActionsIcon, AskIcon, DecisionsIcon, HomeIcon, MeetingsIcon, SettingsIcon } from "./icons";
import { keyHint } from "./shortcuts";

/** The views the sidebar goes to; the live view while recording, and Settings at its foot. */
export type View = "home" | "meetings" | "actions" | "decisions" | "ask" | "settings" | "live";

/** The views in the sidebar's order, which the keys 1 to 5 follow. */
export const VIEWS: [View, string][] = [
  ["home", "Home"],
  ["meetings", "Meetings"],
  ["actions", "Action items"],
  ["decisions", "Decisions"],
  ["ask", "Ask"],
];

const ICONS: Record<string, () => ReactNode> = {
  home: () => <HomeIcon />,
  meetings: () => <MeetingsIcon />,
  actions: () => <ActionsIcon />,
  decisions: () => <DecisionsIcon />,
  ask: () => <AskIcon />,
};

export type Filter = { project: "all" | "unfiled" | string; tag: string | null; archived: boolean };

type Props = {
  view: View;
  onView: (v: View) => void;
  /** Record (or, while recording, the clock and Stop) and Import, at the top, where they stay put. */
  record: ReactNode;
  /** Sync: the notes' sync button, beside Record. */
  sync?: ReactNode;
  /** A meeting dropped on a project (or on Not in a project: null). */
  onFile: (sha256: string, projectKey: string | null) => void;
  /** The model link's state, for the summaries line. */
  model: string;
  /** Each model the app uses, and whether the model server lists it. */
  models: TimelineResult["models"];
  /** Whether the server has the speech tools; without them (a Mac that hasn't downloaded them) recordings wait. */
  speechToolsReady: boolean;
  meetings: Meeting[];
  projects: Project[];
  filter: Filter;
  /** A project picked: the Meetings view, filtered to it. */
  onProject: (project: Filter["project"]) => void;
  /** Open action items, for the count beside Action items. */
  openActions: number;
  onChanged: () => Promise<void>;
  onSignOut: () => void;
  onShortcuts: () => void;
};

export function Sidebar({ view, onView, record, sync, meetings, projects, filter, model, models, speechToolsReady, openActions, onFile, onProject, onChanged, onSignOut, onShortcuts }: Props) {
  const [adding, setAdding] = useState(false);
  const [renaming, setRenaming] = useState<string | null>(null);
  /** The project whose meeting type is being chosen. */
  const [typing, setTyping] = useState<string | null>(null);
  const types = useMeetingTypes();
  const [problem, setProblem] = useState<string | null>(null);

  const live = meetings.filter((m) => !m.archived);
  const count = (pred: (m: Meeting) => boolean) => live.filter(pred).length;

  const act = async (run: () => Promise<{ output: { problem: string | null } | null } | null>) => {
    setProblem(null);
    try {
      const problem = (await run())?.output?.problem;
      if (problem) setProblem(problemText(problem));
      await onChanged();
      return !problem;
    } catch (e) {
      setProblem(e instanceof Error ? e.message : String(e));
      return false;
    }
  };

  const active = projects.filter((p) => !p.archived);
  const archived = projects.filter((p) => p.archived);
  const unfiled = count((m) => !m.projectKey);
  const inMeetings = view === "meetings";

  return (
    <nav className="sidebar" aria-label="Views">
      <div className="brand">
        <Logo />
      </div>
      <div className="toolbar">
        {record}
        {sync}
      </div>

      <ul className="nav-list views">
        {VIEWS.map(([key, label], i) => (
          <li key={key} className={`nav-item${view === key ? " on" : ""}`}>
            <button className="nav-main" onClick={() => onView(key)} aria-current={view === key ? "page" : undefined} title={`${label} (${i + 1})`}>
              {ICONS[key]()}
              <span className="nav-label">{label}</span>
              {key === "meetings" && <span className="n">{live.length}</span>}
              {key === "actions" && openActions > 0 && <span className="n">{openActions}</span>}
            </button>
          </li>
        ))}
      </ul>

      <div className="nav-head">
        <span>Projects</span>
        <button className="icon" title="New project" aria-label="New project" onClick={() => setAdding(true)}>
          +
        </button>
      </div>
      <ul className="nav-list projects">
        {active.map((p) =>
          renaming === p.key ? (
            <li key={p.key}>
              <NameInput
                initial={p.name}
                onDone={async (name) => {
                  if (name && name !== p.name) await act(() => renameProject({ key: p.key, name }));
                  setRenaming(null);
                }}
              />
            </li>
          ) : typing === p.key ? (
            <li key={p.key} className="nav-type">
              <span className="nav-label">{p.name}</span>
              <TypeSelect
                value={p.meetingType ?? ""}
                types={types.filter((t) => t.key !== "general")}
                unset="General"
                label={`Meeting type for ${p.name}`}
                onChange={(type) => {
                  setTyping(null);
                  void act(() => setProjectType({ key: p.key, type: type || null }));
                }}
              />
              <button className="icon" aria-label="Close" onClick={() => setTyping(null)}>
                ×
              </button>
            </li>
          ) : (
            <NavItem
              key={p.key}
              label={p.name}
              title={projectTitle(p, typeName(p.meetingType, types))}
              badge={p.keepLocal ? "local" : undefined}
              dot={hue(p.key)}
              n={count((m) => m.projectKey === p.key)}
              on={inMeetings && filter.project === p.key}
              onClick={() => onProject(p.key)}
              onDropMeeting={(sha) => onFile(sha, p.key)}
              menu={[
                ["Rename", () => setRenaming(p.key)],
                [`Meeting type: ${typeName(p.meetingType, types)}…`, () => setTyping(p.key)],
                [
                  p.keepLocal ? "Keep local: on (turn off)" : "Keep local: off (turn on)",
                  () => void act(() => setKeepLocal({ key: p.key, keepLocal: !p.keepLocal })),
                ],
                ["Archive", () => void act(() => archiveProject({ key: p.key, archived: true }))],
              ]}
            />
          ),
        )}
        {adding && (
          <li>
            <NameInput
              initial=""
              placeholder="Project name"
              onDone={async (name) => {
                if (name) await act(() => createProject({ name }));
                setAdding(false);
              }}
            />
          </li>
        )}
        {active.length === 0 && !adding && <li className="nav-hint">No projects yet</li>}
        {(unfiled > 0 || active.length > 0) && (
          <NavItem
            label="Not in a project"
            n={unfiled}
            quiet
            on={inMeetings && filter.project === "unfiled"}
            onClick={() => onProject("unfiled")}
            onDropMeeting={(sha) => onFile(sha, null)}
          />
        )}
      </ul>
      {archived.length > 0 && (
        <details className="archived-projects">
          <summary>Archived projects ({archived.length})</summary>
          <ul className="nav-list">
            {archived.map((p) => (
              <NavItem
                key={p.key}
                label={p.name}
                dot={hue(p.key)}
                n={meetings.filter((m) => m.projectKey === p.key).length}
                on={inMeetings && filter.project === p.key}
                onClick={() => onProject(p.key)}
                menu={[["Restore", () => void act(() => archiveProject({ key: p.key, archived: false }))]]}
              />
            ))}
          </ul>
        </details>
      )}

      {problem && <p className="problem">{problem}</p>}

      <div className="sidebar-foot">
        <div className="status" aria-label="Status">
          <ModelsStatus link={model} models={models} onOpen={() => onView("settings")} />
          <SpeechToolsStatus ready={speechToolsReady} />
        </div>
        <ul className="nav-list">
          <li className={`nav-item${view === "settings" ? " on" : ""}`}>
            <button className="nav-main" onClick={() => onView("settings")} aria-current={view === "settings" ? "page" : undefined}>
              <SettingsIcon />
              <span className="nav-label">Settings</span>
            </button>
          </li>
        </ul>
        <div className="foot-links">
          <button className="link small" onClick={onShortcuts} title={`Keyboard shortcuts${keyHint("help")}`}>
            Shortcuts <kbd>?</kbd>
          </button>
          {!inApp() && (
            <button
              className="link small"
              onClick={() => {
                if (window.confirm("Sign out of Ollo in this browser? You'll need your Ollo user key to sign in again.")) onSignOut();
              }}
            >
              Sign out
            </button>
          )}
        </div>
      </div>
    </nav>
  );
}

function NavItem({
  label,
  title,
  badge,
  n,
  on,
  dot,
  quiet,
  onClick,
  menu,
  onDropMeeting,
}: {
  label: string;
  title?: string;
  /** A short word beside the name, such as "local" for a Keep-local project. */
  badge?: string;
  n: number;
  on: boolean;
  dot?: number;
  quiet?: boolean;
  onClick: () => void;
  menu?: [string, () => void][];
  onDropMeeting?: (sha256: string) => void;
}) {
  const [open, setOpen] = useState(false);
  const [over, setOver] = useState(false);
  return (
    <li
      className={`nav-item${on ? " on" : ""}${quiet ? " quiet" : ""}${onDropMeeting ? " droppable" : ""}${over ? " drop-over" : ""}`}
      {...(onDropMeeting ? dropTarget(onDropMeeting, setOver) : {})}
    >
      <button className="nav-main" onClick={onClick} title={title} aria-current={on ? "true" : undefined}>
        {dot !== undefined ? <span className="dot" style={{ background: `hsl(${dot} 65% 52%)` }} /> : <span className="dot hollow" />}
        <span className="nav-label">{label}</span>
        {badge && <span className="nav-badge">{badge}</span>}
        <span className="n">{n}</span>
      </button>
      {menu && (
        <span className="nav-menu">
          <button className="icon" aria-label={`${label} options`} onClick={() => setOpen((o) => !o)}>
            ⋯
          </button>
          {open && (
            <span className="menu" onMouseLeave={() => setOpen(false)}>
              {menu.map(([text, run]) => (
                <button
                  key={text}
                  onClick={() => {
                    setOpen(false);
                    run();
                  }}
                >
                  {text}
                </button>
              ))}
            </span>
          )}
        </span>
      )}
    </li>
  );
}

function NameInput({ initial, placeholder, onDone }: { initial: string; placeholder?: string; onDone: (name: string | null) => void }) {
  const [value, setValue] = useState(initial);
  const finish = (save: boolean) => onDone(save ? value.trim() || null : null);
  return (
    <input
      className="name-input"
      autoFocus
      maxLength={60}
      value={value}
      placeholder={placeholder}
      onChange={(e) => setValue(e.target.value)}
      onKeyDown={(e) => {
        if (e.key === "Enter") finish(true);
        if (e.key === "Escape") finish(false);
      }}
      onBlur={() => finish(true)}
    />
  );
}

/** A project's tooltip: its default meeting type, and whether it keeps its meetings off the cloud model. */
function projectTitle(p: Project, type: string): string | undefined {
  const lines = [p.meetingType ? `Its meetings are ${type} unless one says otherwise` : null, p.keepLocal ? "Keep local: its meetings never go to the cloud model" : null];
  const text = lines.filter(Boolean).join(". ");
  return text || undefined;
}

/**
 * Whether the app can reach each model it uses, as the health check saw it (every 30 s): connected means the model
 * server answered and lists it, so a request for it will be served (loading it first if it is not loaded). A cloud
 * model has a "cloud" pill. Clicking opens Settings → Models.
 */
function ModelsStatus({ link, models, onOpen }: { link: string; models: TimelineResult["models"]; onOpen: () => void }) {
  const checked = models.find((m) => m.checkedAt)?.checkedAt;
  if (models.length === 0) {
    const l = modelLabel(link);
    return (
      <ul className="models">
        <li className="model-row">
          <button className="status-line" onClick={onOpen} title="AI models">
            <span className={`status-dot ${l.tone === "done" ? "ok" : l.tone}`} aria-hidden />
            <span className="status-text">{l.text}</span>
          </button>
        </li>
      </ul>
    );
  }
  return (
    <ul className="models" title={checked ? `Checked ${new Date(checked).toLocaleTimeString()}` : "Not checked yet"}>
      {models.map((m) => {
        const state = !checked
          ? "checking…"
          : !m.connected
            ? "off"
            : m.role === "summaries" && !m.cloud && link === "Busy"
              ? "working"
              : m.status === "sleeping"
                ? "asleep"
                : "ready";
        const tone = !checked ? "quiet" : m.connected ? "ok" : "bad";
        return (
          <li key={modelKey(m)} className="model-row">
            <button
              className="status-line"
              onClick={onOpen}
              title={m.cloud ? `${m.name}: your meetings outside Keep-local projects go to ${m.provider ?? "the cloud model"}` : m.name}
            >
              <span className={`status-dot ${tone}`} aria-hidden />
              <span className="status-text">{modelStatusLabel(m, models)}</span>
              {m.cloud && <span className="pill cloud">cloud</span>}
              <span className={`model-state ${tone}`}>{state}</span>
            </button>
          </li>
        );
      })}
    </ul>
  );
}

/** The speech line: ready, or (while the speech tools are missing) the way to get them. */
function SpeechToolsStatus({ ready }: { ready: boolean }) {
  const app = inApp();
  if (ready)
    return (
      <div className="model-row speech-tools">
        <span className="status-line static">
          <span className="status-dot ok" aria-hidden />
          <span className="status-text">Speech</span>
          <span className="model-state ok">ready</span>
        </span>
      </div>
    );
  return (
    <div className="model-row speech-tools" role="status">
      <span className="status-line static">
        <span className="status-dot bad" aria-hidden />
        <span className="status-text">Speech</span>
        <span className="model-state bad">not downloaded</span>
      </span>
      {app ? (
        <button className="link small" onClick={() => askApp("settings.models")}>
          {speechToolsHelp(true)}
        </button>
      ) : (
        <p className="muted small">{speechToolsHelp(false)}</p>
      )}
    </div>
  );
}
