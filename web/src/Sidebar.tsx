import { useMemo, useState, type ReactNode } from "react";
import { archiveProject, createProject, renameProject, setKeepLocal, setProjectType, type TimelineResult } from "./trax/index.g";
import { cloudOn, modelKey, modelRowLabel } from "./cloud";
import { TypeSelect, useMeetingTypes } from "./MeetingTypes";
import { typeName } from "./meetingTypes";
import { dropTarget } from "./drag";
import { Logo } from "./Logo";
import { askApp, inApp } from "./key";
import { hue, problemText, type Meeting, type Project, modelLabel, speechToolsHelp, speechToolsLine } from "./format";

export type Filter = { project: "all" | "unfiled" | string; tag: string | null; archived: boolean };

type Props = {
  /** Record and Sync, at the top, where they stay put whatever the page shows. */
  toolbar?: ReactNode;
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
  onFilter: (f: Filter) => void;
  onChanged: () => Promise<void>;
  onSignOut: () => void;
  onCorrections: () => void;
  onTypes: () => void;
  onShortcuts: () => void;
};

export function Sidebar({ meetings, projects, filter, model, models, speechToolsReady, toolbar, onFile, onFilter, onChanged, onSignOut, onCorrections, onTypes, onShortcuts }: Props) {
  const [adding, setAdding] = useState(false);
  const [renaming, setRenaming] = useState<string | null>(null);
  /** The project whose meeting type is being chosen. */
  const [typing, setTyping] = useState<string | null>(null);
  const types = useMeetingTypes();
  const [problem, setProblem] = useState<string | null>(null);

  const live = meetings.filter((m) => m.archived === filter.archived);
  const count = (pred: (m: Meeting) => boolean) => live.filter(pred).length;
  const tags = useMemo(() => {
    const seen = new Map<string, { tag: string; n: number }>();
    for (const m of live)
      for (const t of m.tags) {
        const k = t.toLowerCase();
        const e = seen.get(k);
        if (e) e.n++;
        else seen.set(k, { tag: t, n: 1 });
      }
    return [...seen.values()].sort((a, b) => b.n - a.n || a.tag.localeCompare(b.tag));
  }, [live]);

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

  const pick = (project: Filter["project"]) => onFilter({ ...filter, project });
  const active = projects.filter((p) => !p.archived);
  const archived = projects.filter((p) => p.archived);

  return (
    <nav className="sidebar" aria-label="Filters">
      <div className="brand">
        <Logo />
      </div>
      {toolbar && <div className="toolbar">{toolbar}</div>}
      {inApp() ? (
        <button className="models-button" title="AI models: set up or change them" onClick={() => askApp("settings.models")}>
          <ModelsStatus link={model} models={models} />
        </button>
      ) : (
        <ModelsStatus link={model} models={models} />
      )}
      <SpeechToolsStatus ready={speechToolsReady} />

      <ul className="nav-list">
        <NavItem label="All meetings" n={live.length} on={filter.project === "all"} onClick={() => pick("all")} />
        <NavItem
          label="Not in a project"
          n={count((m) => !m.projectKey)}
          on={filter.project === "unfiled"}
          onClick={() => pick("unfiled")}
          onDropMeeting={(sha) => onFile(sha, null)}
        />
      </ul>

      <div className="nav-head">
        <span>Projects</span>
        <button className="icon" title="New project" aria-label="New project" onClick={() => setAdding(true)}>
          +
        </button>
      </div>
      <ul className="nav-list">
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
              on={filter.project === p.key}
              onClick={() => pick(p.key)}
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
                n={count((m) => m.projectKey === p.key)}
                on={filter.project === p.key}
                onClick={() => pick(p.key)}
                menu={[["Restore", () => void act(() => archiveProject({ key: p.key, archived: false }))]]}
              />
            ))}
          </ul>
        </details>
      )}

      {tags.length > 0 && (
        <>
          <div className="nav-head">
            <span>Tags</span>
          </div>
          <div className="tag-cloud">
            {tags.map(({ tag, n }) => {
              const on = filter.tag?.toLowerCase() === tag.toLowerCase();
              return (
                <button
                  key={tag}
                  className={`tag${on ? " on" : ""}`}
                  onClick={() => onFilter({ ...filter, tag: on ? null : tag })}
                  aria-pressed={on}
                >
                  #{tag} <span className="n">{n}</span>
                </button>
              );
            })}
          </div>
        </>
      )}

      {problem && <p className="problem">{problem}</p>}

      <div className="sidebar-foot">
        <label className="toggle">
          <input type="checkbox" checked={filter.archived} onChange={(e) => onFilter({ ...filter, archived: e.target.checked })} />
          Show archived meetings
        </label>
        {inApp() && (
          <button className="link foot-button" onClick={onCorrections}>
            Word corrections
          </button>
        )}
        {inApp() && (
          <button className="link foot-button" onClick={onTypes}>
            Meeting types
          </button>
        )}
        <button className="link foot-button" onClick={onShortcuts}>
          Keyboard cheatsheet <kbd>?</kbd>
        </button>
        {!inApp() && (
          <button
            className="link"
            onClick={() => {
              if (window.confirm("Sign out of Ollo in this browser? You'll need your Ollo user key to sign in again.")) onSignOut();
            }}
          >
            Sign out
          </button>
        )}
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
  onClick: () => void;
  menu?: [string, () => void][];
  onDropMeeting?: (sha256: string) => void;
}) {
  const [open, setOpen] = useState(false);
  const [over, setOver] = useState(false);
  return (
    <li
      className={`nav-item${on ? " on" : ""}${onDropMeeting ? " droppable" : ""}${over ? " drop-over" : ""}`}
      {...(onDropMeeting ? dropTarget(onDropMeeting, setOver) : {})}
    >
      <button className="nav-main" onClick={onClick} title={title} aria-current={on ? "true" : undefined}>
        {dot !== undefined && <span className="dot" style={{ background: `hsl(${dot} 65% 52%)` }} />}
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
 * server answered and lists it, so a request for it will be served (loading it first if it is not loaded).
 */
function ModelsStatus({ link, models }: { link: string; models: TimelineResult["models"] }) {
  const checked = models.find((m) => m.checkedAt)?.checkedAt;
  if (models.length === 0) {
    const l = modelLabel(link);
    return <div className="models">{<span className={`chip ${l.tone}`}>{l.text}</span>}</div>;
  }
  return (
    <ul className={cloudOn(models) ? "models cloud-on" : "models"} title={checked ? `Checked ${new Date(checked).toLocaleTimeString()}` : "Not checked yet"}>
      {models.map((m) => {
        const state = !checked
          ? "checking…"
          : !m.connected
            ? "off"
            : m.role === "summaries" && !m.cloud && link === "Busy"
              ? "working"
              : m.status === "loaded"
                ? "ready"
                : m.status === "sleeping"
                  ? "ready (asleep)"
                  : "ready";
        const tone = !checked ? "quiet" : m.connected ? "ok" : "bad";
        return (
          <li key={modelKey(m)} title={m.cloud ? `${m.name}: your meetings outside Keep-local projects go to ${m.provider ?? "the cloud model"}` : m.name}>
            <span className={`model-dot ${tone}`} aria-hidden />
            <span className="model-role">{modelRowLabel(m, models)}</span>
            <span className={`model-state ${tone}`}>{state}</span>
          </li>
        );
      })}
    </ul>
  );
}

/** The transcription line, beside the models, only while the speech tools are missing, with the way to get them. */
function SpeechToolsStatus({ ready }: { ready: boolean }) {
  const line = speechToolsLine(ready);
  if (!line) return null;
  const app = inApp();
  return (
    <div className="models speech-tools" role="status">
      <div className="speech-tools-line">
        <span className="model-dot bad" aria-hidden />
        <span className="model-role">{line.role}</span>
        <span className="model-state bad">{line.state}</span>
      </div>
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
