import { ReviewDialog, ReviewPrompt, useReviewedVersion } from "./Review";
import { Working } from "./Working";
import { Calendar, CalendarModePicker, readCalendarMode, saveCalendarMode, type CalendarMode } from "./Calendar";
import { useCallback, useEffect, useMemo, useRef, useState, type CSSProperties, type DragEvent } from "react";
import { editMeeting, notes as readNotes, setAutoSync, settings as readSettings, timeline, TraxOperationError, type NotesResult, type TimelineResult } from "./trax/index.g";
import { Sidebar, type Filter } from "./Sidebar";
import { Timeline } from "./Timeline";
import { MeetingPanel } from "./MeetingPanel";
import { problemText, title, type Meeting } from "./format";
import { ActionsView, DecisionsView, NotesView, SearchView, TagsView, VIEWS, type View } from "./Views";
import { ImportButton, NOTE_EVENT, RecordButton, UploadList } from "./recorder/RecorderBar";
import { useRecorder } from "./recorder/useRecorder";
import { LivePanel } from "./recorder/LivePanel";
import { SyncControl } from "./VaultPanel";
import { SidebarResizer, usePanelWidth, useSidebarWidth } from "./PanelResizer";
import { AskView } from "./Ask";
import { SettingsView } from "./Settings";
import { Cheatsheet } from "./Cheatsheet";
import { SetupChecklist, SummariesOffBanner, setupDismissed, showSetupAgain } from "./Setup";
import { keyHint, useShortcuts } from "./shortcuts";
import { notifyChanges, notifyOn } from "./notify";
import { askApp, inApp, tellApp, tellAppVault } from "./key";
import { CorrectionsView } from "./Corrections";
import { useCalendarRecordings } from "./calendar/hooks";
import { MeetingTypesView } from "./MeetingTypes";

const REFRESH_MS = 4000;
const AUTH_CODES = new Set(["TRAX_AUTHORIZATION", "AUTH_NOT_AUTHENTICATED", "AUTH_NOT_AUTHORIZED", "UNAUTHENTICATED", "FORBIDDEN"]);

export function App({ onSignOut }: { onSignOut: (why?: string) => void }) {
  const [data, setData] = useState<TimelineResult | null>(null);
  const [offline, setOffline] = useState<string | null>(null);
  const [filter, setFilter] = useState<Filter>({ project: "all", tag: null, archived: false });
  const [search, setSearch] = useState("");
  const [selected, setSelected] = useState<string | null>(takeMeetingLink);
  const [view, setView] = useState<View>(() => {
    try {
      const v = window.localStorage.getItem("ollo.view") as View | null;
      // In the Mac app, Settings is the app's own window, not a page here.
      return v && (VIEWS.some(([k]) => k === v) || v === "corrections" || v === "types" || (v === "settings" && !inApp())) ? v : "timeline";
    } catch {
      return "timeline";
    }
  });
  const [calendarMode, setCalendarMode] = useState<CalendarMode>(readCalendarMode);
  const pickCalendarMode = (m: CalendarMode) => {
    setCalendarMode(m);
    saveCalendarMode(m);
  };
  const [notes, setNotes] = useState<Map<string, NonNullable<NotesResult>["meetings"][number]>>(new Map());
  const [toast, setToast] = useState<string | null>(null);
  /** Where to open the selected meeting's transcript (a search hit's time). */
  const [focusAt, setFocusAt] = useState<number | null>(null);
  const [keepAudio, setKeepAudio] = useState(false);
  const [setupOpen, setSetupOpen] = useState(() => !setupDismissed());
  const [helpOpen, setHelpOpen] = useState(false);
  /** The meeting whose questions, decisions and action items are being kept or dismissed. */
  const [reviewing, setReviewing] = useState<string | null>(null);
  const reviewedVersion = useReviewedVersion();
  const [dropping, setDropping] = useState(false);
  const searchBox = useRef<HTMLInputElement>(null);
  const states = useRef<Map<string, string> | null>(null);

  const say = useCallback((text: string) => {
    setToast(text);
    window.setTimeout(() => setToast((t) => (t === text ? null : t)), 3500);
  }, []);

  const select = useCallback((sha: string | null, at: number | null = null) => {
    setSelected(sha);
    setFocusAt(at);
  }, []);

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
      const next = await timeline();
      // Tell the user (if they asked) about meetings that finished while the tab was in the background.
      if (next) {
        if (states.current) notifyChanges(states.current, next.meetings, (sha) => select(sha));
        states.current = new Map(next.meetings.map((m) => [m.sha256, m.state]));
      }
      setData(next);
      setOffline(null);
    } catch (e) {
      if (e instanceof TraxOperationError && e.code && AUTH_CODES.has(e.code)) {
        onSignOut("That key was refused. Paste the Ollo user key again.");
        return;
      }
      setOffline(e instanceof Error ? e.message : String(e));
    }
  }, [onSignOut, select]);

  useEffect(() => {
    readSettings()
      .then((s) => setKeepAudio(!!s?.keepAudio))
      .catch(() => setKeepAudio(false));
  }, []);

  const recorder = useRecorder(() => void refresh());
  // In the Mac app, its menu bar item shows when a recording is going (and muted), even with the window closed.
  const recording = !!recorder.live;
  useEffect(() => tellApp({ recording, muted: recording && recorder.muted }), [recording, recorder.muted]);
  const [panelWidth, setPanelWidth] = usePanelWidth();
  const [sidebarWidth, setSidebarWidth] = useSidebarWidth();

  useEffect(() => {
    void refresh();
    const timer = window.setInterval(() => {
      // In the background only when notifications are on: that's how they hear a meeting is ready.
      if (document.visibilityState === "visible" || notifyOn()) void refresh();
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

  // The Mac app's Settings → Notes & Sync shows the vault's state, which only the page can read.
  const vault = data?.vault;
  useEffect(() => {
    if (vault) tellAppVault({ state: vault.state, autoSync: vault.autoSync, syncedAt: vault.syncedAt });
  }, [vault?.state, vault?.autoSync, vault?.syncedAt]);

  // In the Mac app with its calendar on: each recording's event, and a new meeting's title from it.
  useCalendarRecordings(recorder, data ? meetings : null, refresh);
  const current: Meeting | undefined = meetings.find((m) => m.sha256 === selected);
  const projects = data?.projects ?? [];

  // The summaries' notes, for the other views and for what's left to review: read again whenever a meeting changes.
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
    void loadNotes();
  }, [view, changes, loadNotes, reviewedVersion]);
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
      say(p ? problemText(p) : name ? `Moved “${title(m)}” to ${name}` : `Took “${title(m)}” out of its project`);
      await refresh();
    } catch (e) {
      say(e instanceof Error ? e.message : String(e));
    }
  };
  const searching = search.trim().length >= 2;

  // The list j and k move through: what the current view shows, newest first.
  const order = view === "timeline" && !searching ? shown : filtered;
  /** Settings and the word corrections aren't about the meetings shown: no meeting count above them. */
  const ownPage = (view === "settings" || view === "corrections" || view === "types") && !searching;
  /** The word corrections and meeting types are reached from the sidebar or the Mac app, not a tab: no tabs, and a way back. */
  const aside = (view === "corrections" || view === "types") && !searching;
  const step = (by: 1 | -1) => {
    if (order.length === 0) return;
    const at = order.findIndex((m) => m.sha256 === selected);
    const next = at < 0 ? 0 : Math.min(order.length - 1, Math.max(0, at + by));
    select(order[next].sha256);
  };
  useShortcuts({
    search: () => searchBox.current?.focus(),
    ask: () => (setSearch(""), pickView("ask")),
    record: () => {
      if (recorder.live) void recorder.stop();
      else document.querySelector<HTMLButtonElement>(".rec-start")?.click();
    },
    mute: () => recorder.live && recorder.toggleMute(),
    note: () => recorder.live && window.dispatchEvent(new Event(NOTE_EVENT)),
    step: (by) => step(by),
    escape: () => {
      if (helpOpen) setHelpOpen(false);
      else if (selected) select(null);
      else if (search) setSearch("");
      else if (aside) pickView("timeline");
    },
    view: (n) => {
      const v = VIEWS[n - 1];
      if (v) (setSearch(""), pickView(v[0]));
    },
    help: () => setHelpOpen((o) => !o),
    autoSync: (on) =>
      void setAutoSync({ enabled: on })
        .then(() => refresh())
        .catch(() => undefined),
    setup: () => {
      showSetupAgain();
      setSetupOpen(true);
      setSearch("");
      select(null);
      pickView("timeline");
    },
    corrections: () => (setSearch(""), pickView("corrections")),
    types: () => (setSearch(""), pickView("types")),
  });

  // An audio or video file dropped anywhere on the page is imported (meetings dragged onto projects are not files).
  const hasFiles = (e: DragEvent) => e.dataTransfer.types.includes("Files");
  const dragEnd = useRef<number | undefined>(undefined);
  const drop = {
    // dragover repeats every few hundred ms while a file is over the page; when it stops, the file has left.
    onDragOver: (e: DragEvent) => {
      if (!hasFiles(e)) return;
      e.preventDefault();
      setDropping(true);
      window.clearTimeout(dragEnd.current);
      dragEnd.current = window.setTimeout(() => setDropping(false), 400);
    },
    onDrop: (e: DragEvent) => {
      if (!hasFiles(e)) return;
      e.preventDefault();
      setDropping(false);
      const files = [...e.dataTransfer.files].filter((f) => /^(audio|video)\//.test(f.type) || /\.(m4a|mp3|wav|ogg|opus|webm|flac|aac|mp4|mov)$/i.test(f.name));
      if (files.length === 0) return say("Drop an audio or video file to transcribe it.");
      for (const f of files) void recorder.importFile(f).then(() => say(`Importing “${f.name}”`), (why: unknown) => say(why instanceof Error ? why.message : String(why)));
    },
  };

  return (
    <div
      className={`shell${current ? " has-panel" : ""}${dropping ? " dropping" : ""}`}
      style={{ "--panel-w": `${panelWidth}px`, "--sidebar-w": `${sidebarWidth}px` } as CSSProperties}
      {...drop}
    >
      <Sidebar
        meetings={meetings}
        projects={projects}
        filter={filter}
        model={data?.model ?? "Unknown"}
        models={data?.models ?? []}
        speechToolsReady={data?.speechToolsReady ?? true}
        toolbar={
          <>
            <RecordButton recorder={recorder} />
            <ImportButton recorder={recorder} onProblem={say} />
            {data && <SyncControl vault={data.vault} onChanged={refresh} />}
          </>
        }
        onFile={(sha, key) => void file(sha, key)}
        onFilter={setFilter}
        onChanged={refresh}
        onSignOut={() => onSignOut()}
        onCorrections={() => (setSearch(""), pickView("corrections"))}
        onTypes={() => (setSearch(""), pickView("types"))}
        onShortcuts={() => setHelpOpen(true)}
      />
      <SidebarResizer width={sidebarWidth} onResize={setSidebarWidth} />
      <main className="main">
        <header className="main-head">
          <div>
            <h1>{ownPage ? (view === "settings" ? "Settings" : view === "types" ? "Meeting types" : "Word corrections") : heading(filter, projects)}</h1>
            <p className="muted">
              {aside ? (
                <button className="link" onClick={() => pickView("timeline")}>
                  ← Back to the meetings
                </button>
              ) : ownPage ? null : (view === "timeline" ? shown : filtered).length === 1 ? (
                "1 meeting"
              ) : (
                `${(view === "timeline" ? shown : filtered).length} meetings`
              )}
              {offline && (
                <span className="offline" title={offline}>
                  {" "}
                  · Ollo isn't responding{inApp() ? ". If this lasts, choose View → Reload (⌘R)" : ". Is it still running?"}
                </span>
              )}
            </p>
          </div>
          <div className="head-actions">
            <span className="search-box">
              <input
                className="search"
                type="search"
                placeholder="Search everything, transcripts too"
                title={`Search${keyHint("search")}`}
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                aria-label="Search meetings"
                ref={searchBox}
              />
              {search && (
                <button className="icon search-clear" aria-label="Clear the search" title={`Clear the search${keyHint("escape")}`} onClick={() => setSearch("")}>
                  ×
                </button>
              )}
            </span>
            <button className="shortcuts-button" title={`Keyboard shortcuts${keyHint("help")}`} onClick={() => setHelpOpen(true)}>
              <span aria-hidden>⌨</span> Shortcuts
            </button>
          </div>
        </header>
        {!aside && (
        <nav className="tabs" aria-label="Views">
          {VIEWS.map(([key, label]) => (
            <button
              key={key}
              className={`tab${view === key && !searching ? " on" : ""}`}
              title={key === "ask" ? `Ask your meetings${keyHint("ask")}` : `Shortcut: ${VIEWS.findIndex(([k]) => k === key) + 1}`}
              onClick={() => (setSearch(""), pickView(key))}
            >
              {label}
            </button>
          ))}
          <button
            className={`tab${view === "settings" && !searching ? " on" : ""}`}
            title={inApp() ? "Ollo's settings, in their own window (⌘,)" : undefined}
            onClick={() => (inApp() ? askApp("settings.general") : (setSearch(""), pickView("settings")))}
          >
            {inApp() ? "Settings…" : "Settings"}
          </button>
          {searching && <span className="tab on">Search</span>}
        </nav>
        )}
        {toast && (
          <div className="toast" role="status">
            {toast}
          </div>
        )}
        {setupOpen && data && !searching && view === "timeline" && (
          <SetupChecklist data={data} onClose={() => setSetupOpen(false)} onRefresh={refresh} />
        )}
        {data && !searching && view === "timeline" && (
          <ReviewPrompt meetings={meetings} toReview={(sha) => notes.get(sha)?.toReview ?? 0} onReview={(m) => setReviewing(m.sha256)} />
        )}
        {!(setupOpen && view === "timeline") && data?.model === "Unavailable" && !aside && (
          <SummariesOffBanner
            onOpen={() => {
              showSetupAgain();
              setSetupOpen(true);
              pickView("timeline");
            }}
          />
        )}
        <UploadList recorder={recorder} />
        {recorder.liveText && (
          <LivePanel
            link={recorder.liveText}
            recording={!!recorder.live}
            onDismiss={recorder.dismissLive}
            recorder={recorder}
            projects={projects.filter((p) => !p.archived)}
            meetings={meetings}
            project={filter.project !== "all" && filter.project !== "unfiled" ? filter.project : null}
            models={data?.models ?? []}
          />
        )}
        {data === null ? (
          <div className="loading-screen muted">
            <Working size={56} tile />
            <span>{offline ? "Waiting for Ollo to answer…" : "Loading your meetings…"}</span>
          </div>
        ) : searching ? (
          <SearchView text={search.trim()} meetings={filtered} onSelect={select} onOpenAt={(sha, at) => select(sha, at)} />
        ) : view === "notes" ? (
          <NotesView meetings={filtered} notes={notes} projects={projects} onSelect={select} onChanged={changed} />
        ) : view === "actions" ? (
          <ActionsView meetings={filtered} notes={notes} projects={projects} onSelect={select} onChanged={changed} />
        ) : view === "tags" ? (
          <TagsView
            meetings={filtered}
            onPick={(tag) => {
              setFilter({ ...filter, tag });
              pickView("notes");
            }}
          />
        ) : view === "ask" ? (
          <AskView
            project={filter.project !== "all" && filter.project !== "unfiled" ? (projects.find((p) => p.key === filter.project) ?? null) : null}
            model={data.model}
            models={data.models}
            onSelect={select}
          />
        ) : view === "settings" ? (
          <SettingsView
            onSetup={() => {
              showSetupAgain();
              setSetupOpen(true);
              pickView("timeline");
            }}
          />
        ) : view === "corrections" ? (
          <CorrectionsView />
        ) : view === "types" ? (
          <MeetingTypesView />
        ) : view === "decisions" ? (
          <DecisionsView meetings={filtered} notes={notes} projects={projects} onSelect={select} onChanged={changed} />
        ) : (
          <>
            <div className="view-bar">
              <CalendarModePicker mode={calendarMode} onMode={pickCalendarMode} />
            </div>
            {calendarMode === "list" || shown.length === 0 ? (
              <Timeline
                meetings={shown}
                projects={projects}
                selected={selected}
                onSelect={select}
                hasAny={meetings.length > 0}
                onShowAll={() => setFilter({ project: "all", tag: null, archived: false })}
                unsynced={data.vault.state === "NotSetUp" || data.vault.state === "Unknown" ? undefined : new Set(data.vault.changed)}
              />
            ) : (
              <Calendar mode={calendarMode} meetings={shown} projects={projects} selected={selected} onSelect={select} />
            )}
          </>
        )}
      </main>
      {current && (
        <MeetingPanel
          key={current.sha256}
          meeting={current}
          meetings={meetings}
          projects={projects}
          onClose={() => select(null)}
          onChanged={refresh}
          onResize={setPanelWidth}
          focusAt={focusAt}
          keepAudio={keepAudio}
          onStep={(by) => step(by)}
          canStep={{ prev: order.findIndex((m) => m.sha256 === selected) > 0, next: order.findIndex((m) => m.sha256 === selected) < order.length - 1 }}
          onReview={() => setReviewing(current.sha256)}
          models={data?.models ?? []}
        />
      )}
      {reviewing && meetings.some((m) => m.sha256 === reviewing) && (
        <ReviewDialog
          meeting={meetings.find((m) => m.sha256 === reviewing)!}
          onClose={() => setReviewing(null)}
          onCite={(at) => {
            select(reviewing, at);
            setReviewing(null);
          }}
          onChanged={() => void refresh()}
        />
      )}
      {helpOpen && (
        <div className="dialog-backdrop" onClick={() => setHelpOpen(false)}>
          <div className="dialog wide" role="dialog" aria-modal="true" aria-label="Keyboard shortcuts" onClick={(e) => e.stopPropagation()}>
            <div className="section-head">
              <h2>Keyboard cheatsheet</h2>
              <button className="icon" aria-label="Close" onClick={() => setHelpOpen(false)}>
                ×
              </button>
            </div>
            <Cheatsheet />
          </div>
        </div>
      )}
      {dropping && (
        <div className="drop-hint" aria-hidden>
          Drop to transcribe
        </div>
      )}
    </div>
  );
}

/**
 * The meeting a link opens (?meeting=<sha256>, as a task sent to a task app carries): taken once, and dropped from the
 * address so a reload doesn't open it again.
 */
function takeMeetingLink(): string | null {
  const params = new URLSearchParams(window.location.search);
  const sha = params.get("meeting");
  if (sha !== null) {
    params.delete("meeting");
    const rest = params.toString();
    window.history.replaceState(null, "", window.location.pathname + (rest ? `?${rest}` : "") + window.location.hash);
    linked = /^[0-9a-fA-F]{64}$/.test(sha) ? sha : null;
  }
  // Kept, since React may build the first state twice.
  return linked;
}
let linked: string | null = null;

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
