import { useCallback, useEffect, useMemo, useState, type CSSProperties } from "react";
import { editMeeting, notes as readNotes, timeline, TraxOperationError, type NotesResult, type TimelineResult } from "./trax/index.g";
import { Sidebar, type Filter } from "./Sidebar";
import { Timeline } from "./Timeline";
import { MeetingPanel } from "./MeetingPanel";
import { problemText, title, type Meeting } from "./format";
import { ActionsView, DecisionsView, NotesView, SearchView, TagsView, VIEWS, type View } from "./Views";
import { RecordButton, UploadList } from "./recorder/RecorderBar";
import { useRecorder } from "./recorder/useRecorder";
import { LivePanel } from "./recorder/LivePanel";
import { SyncControl } from "./VaultPanel";
import { usePanelWidth } from "./PanelResizer";

const REFRESH_MS = 4000;
const AUTH_CODES = new Set(["TRAX_AUTHORIZATION", "AUTH_NOT_AUTHENTICATED", "AUTH_NOT_AUTHORIZED", "UNAUTHENTICATED", "FORBIDDEN"]);

export function App({ onSignOut }: { onSignOut: (why?: string) => void }) {
  const [data, setData] = useState<TimelineResult | null>(null);
  const [offline, setOffline] = useState<string | null>(null);
  const [filter, setFilter] = useState<Filter>({ project: "all", tag: null, archived: false });
  const [search, setSearch] = useState("");
  const [selected, setSelected] = useState<string | null>(null);
  const [view, setView] = useState<View>(() => {
    try {
      const v = window.localStorage.getItem("ollo.view") as View | null;
      return v && VIEWS.some(([k]) => k === v) ? v : "timeline";
    } catch {
      return "timeline";
    }
  });
  const [notes, setNotes] = useState<Map<string, NonNullable<NotesResult>["meetings"][number]>>(new Map());
  const [toast, setToast] = useState<string | null>(null);

  const pickView = (v: View) => {
    setView(v);
    try {
      window.localStorage.setItem("ollo.view", v);
    } catch {
      // Not remembered.
    }
  };

  const refresh = useCallback(async () => {
    try {
      setData(await timeline());
      setOffline(null);
    } catch (e) {
      if (e instanceof TraxOperationError && e.code && AUTH_CODES.has(e.code)) {
        onSignOut("That key was refused. Paste the Ollo user key again.");
        return;
      }
      setOffline(e instanceof Error ? e.message : String(e));
    }
  }, [onSignOut]);

  const recorder = useRecorder(() => void refresh());
  const [panelWidth, setPanelWidth] = usePanelWidth();

  useEffect(() => {
    void refresh();
    const timer = window.setInterval(() => {
      if (document.visibilityState === "visible") void refresh();
    }, REFRESH_MS);
    return () => window.clearInterval(timer);
  }, [refresh]);

  const meetings = useMemo(() => (data?.meetings ?? []).filter((m) => m.state !== "Discarded"), [data]);
  const shown = useMemo(() => {
    const q = search.trim().toLowerCase();
    return meetings.filter((m) => {
      if (m.archived !== filter.archived) return false;
      if (filter.project === "unfiled" && m.projectKey) return false;
      if (filter.project !== "all" && filter.project !== "unfiled" && m.projectKey !== filter.project) return false;
      if (filter.tag && !m.tags.some((t) => t.toLowerCase() === filter.tag!.toLowerCase())) return false;
      if (!q) return true;
      return [title(m), m.fileName, m.notes ?? "", ...m.tags].some((s) => s.toLowerCase().includes(q));
    });
  }, [meetings, filter, search]);

  const current: Meeting | undefined = meetings.find((m) => m.sha256 === selected);
  const projects = data?.projects ?? [];

  // The summaries' notes, for the views other than the timeline: read again whenever a meeting changes.
  const changes = useMemo(() => meetings.map((m) => m.sha256 + m.updatedAt).join(), [meetings]);
  const loadNotes = useCallback(async () => {
    try {
      const r = await readNotes();
      setNotes(new Map((r?.meetings ?? []).map((n) => [n.sha256, n])));
    } catch {
      // Shown as missing notes; the next change tries again.
    }
  }, []);
  useEffect(() => {
    if (view !== "timeline") void loadNotes();
  }, [view, changes, loadNotes]);
  const changed = async () => {
    await refresh();
    await loadNotes();
  };

  // Every filter but the search box: the views other than the timeline, and search itself, start from these.
  const filtered = useMemo(
    () =>
      meetings.filter((m) => {
        if (m.archived !== filter.archived) return false;
        if (filter.project === "unfiled" && m.projectKey) return false;
        if (filter.project !== "all" && filter.project !== "unfiled" && m.projectKey !== filter.project) return false;
        if (filter.tag && !m.tags.some((t) => t.toLowerCase() === filter.tag!.toLowerCase())) return false;
        return true;
      }),
    [meetings, filter],
  );

  // A meeting dropped on a project in the sidebar: filed there, everything else about it kept.
  const file = async (sha256: string, projectKey: string | null) => {
    const m = meetings.find((x) => x.sha256 === sha256);
    if (!m || m.projectKey === projectKey) return;
    try {
      const p = (
        await editMeeting({
          sha256,
          title: m.title,
          recordedAt: m.recordedAt,
          projectKey,
          tags: m.tags,
          notes: m.notes,
        })
      )?.output?.problem;
      const name = projectKey ? projects.find((x) => x.key === projectKey)?.name : null;
      setToast(p ? problemText(p) : name ? `Moved “${title(m)}” to ${name}` : `Took “${title(m)}” out of its project`);
      await refresh();
    } catch (e) {
      setToast(e instanceof Error ? e.message : String(e));
    }
    window.setTimeout(() => setToast(null), 3500);
  };
  const searching = search.trim().length >= 2;

  return (
    <div className={`shell${current ? " has-panel" : ""}`} style={{ "--panel-w": `${panelWidth}px` } as CSSProperties}>
      <Sidebar
        meetings={meetings}
        projects={projects}
        filter={filter}
        model={data?.model ?? "Unknown"}
        toolbar={
          <>
            <RecordButton recorder={recorder} />
            {data && <SyncControl vault={data.vault} onChanged={refresh} />}
          </>
        }
        onFile={(sha, key) => void file(sha, key)}
        onFilter={setFilter}
        onChanged={refresh}
        onSignOut={() => onSignOut()}
      />
      <main className="main">
        <header className="main-head">
          <div>
            <h1>{heading(filter, projects)}</h1>
            <p className="muted">
              {(view === "timeline" ? shown : filtered).length === 1 ? "1 meeting" : `${(view === "timeline" ? shown : filtered).length} meetings`}
              {offline && <span className="offline"> · can't reach the app ({offline})</span>}
            </p>
          </div>
          <div className="head-actions">
            <input
              className="search"
              type="search"
              placeholder="Search everything, transcripts too"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              aria-label="Search meetings"
            />
          </div>
        </header>
        <nav className="tabs" aria-label="Views">
          {VIEWS.map(([key, label]) => (
            <button key={key} className={`tab${view === key && !searching ? " on" : ""}`} onClick={() => (setSearch(""), pickView(key))}>
              {label}
            </button>
          ))}
          {searching && <span className="tab on">Search</span>}
        </nav>
        {toast && (
          <div className="toast" role="status">
            {toast}
          </div>
        )}
        <UploadList recorder={recorder} />
        {recorder.liveText && <LivePanel link={recorder.liveText} recording={!!recorder.live} onDismiss={recorder.dismissLive} />}
        {data === null ? (
          <p className="empty">{offline ? "Waiting for the app…" : "Loading…"}</p>
        ) : searching ? (
          <SearchView text={search.trim()} meetings={filtered} onSelect={setSelected} />
        ) : view === "notes" ? (
          <NotesView meetings={filtered} notes={notes} projects={projects} onSelect={setSelected} onChanged={changed} />
        ) : view === "actions" ? (
          <ActionsView meetings={filtered} notes={notes} projects={projects} onSelect={setSelected} onChanged={changed} />
        ) : view === "tags" ? (
          <TagsView
            meetings={filtered}
            onPick={(tag) => {
              setFilter({ ...filter, tag });
              pickView("notes");
            }}
          />
        ) : view === "decisions" ? (
          <DecisionsView meetings={filtered} notes={notes} projects={projects} onSelect={setSelected} onChanged={changed} />
        ) : (
          <Timeline
            meetings={shown}
            projects={projects}
            selected={selected}
            onSelect={setSelected}
            unsynced={data.vault.state === "NotSetUp" || data.vault.state === "Unknown" ? undefined : new Set(data.vault.changed)}
          />
        )}
      </main>
      {current && (
        <MeetingPanel
          key={current.sha256}
          meeting={current}
          projects={projects}
          onClose={() => setSelected(null)}
          onChanged={refresh}
          onResize={setPanelWidth}
        />
      )}
    </div>
  );
}

function heading(filter: Filter, projects: TimelineResult["projects"]): string {
  const base =
    filter.project === "all"
      ? "All meetings"
      : filter.project === "unfiled"
        ? "Not in a project"
        : (projects.find((p) => p.key === filter.project)?.name ?? "Project");
  const withTag = filter.tag ? `${base} · #${filter.tag}` : base;
  return filter.archived ? `${withTag} (archived)` : withTag;
}
