import { ReviewDialog, useReviewedVersion } from "./Review";
import { Working } from "./Working";
import { Calendar, CalendarModePicker, readCalendarMode, saveCalendarMode, type CalendarMode } from "./Calendar";
import { useCallback, useEffect, useMemo, useRef, useState, type CSSProperties, type DragEvent, type ReactNode } from "react";
import { editMeeting, notes as readNotes, setAutoSync, settings as readSettings, timeline, TraxOperationError, type TimelineResult } from "./trax/index.g";
import { Sidebar, VIEWS, type Filter, type View } from "./Sidebar";
import { Timeline } from "./Timeline";
import { MeetingPanel } from "./MeetingPanel";
import { problemText, title, type Meeting } from "./format";
import { NotesView, SearchView, TagsView, type Notes } from "./Views";
import { ActionsView, DecisionsView } from "./Lists";
import { HomeView } from "./Home";
import { ImportButton, NOTE_EVENT, RecordButton, UploadList } from "./recorder/RecorderBar";
import { useRecorder } from "./recorder/useRecorder";
import { LiveView } from "./recorder/LiveView";
import { SyncControl } from "./VaultPanel";
import { SidebarResizer, useSidebarWidth } from "./PanelResizer";
import { AskView } from "./Ask";
import { SettingsView, type SettingsSection } from "./Settings";
import { Cheatsheet } from "./Cheatsheet";
import { SetupChecklist, SummariesOffBanner, setupDismissed, showSetupAgain } from "./Setup";
import { keyHint, useShortcuts } from "./shortcuts";
import { notifyChanges, notifyOn } from "./notify";
import { inApp, tellApp, tellAppVault } from "./key";
import { useCalendarRecordings } from "./calendar/hooks";
import { actionRows, filterActions, greeting, newestFirst } from "./overview";
import { SearchIcon } from "./icons";

const REFRESH_MS = 4000;
const AUTH_CODES = new Set(["TRAX_AUTHORIZATION", "AUTH_NOT_AUTHENTICATED", "AUTH_NOT_AUTHORIZED", "UNAUTHENTICATED", "FORBIDDEN"]);

/** What the Meetings view shows: the timeline (as a list, week or month), the notes' cards, or the tags. */
type MeetingsTab = "timeline" | "notes" | "tags";

const VIEW_NAMES: Record<View, string> = {
  home: "Home",
  meetings: "Meetings",
  actions: "Action items",
  decisions: "Decisions",
  ask: "Ask",
  settings: "Settings",
  live: "Live",
};

/** The view a page opens on: the last one, with the old views (Timeline, Notes, Tags…) found under their new place. */
function savedView(): View {
  try {
    const v = window.localStorage.getItem("ollo.view");
    if (v === "timeline" || v === "notes" || v === "tags") return "meetings";
    if (v === "corrections" || v === "types") return "settings";
    return v && (VIEWS.some(([k]) => k === v) || v === "settings") ? (v as View) : "home";
  } catch {
    return "home";
  }
}

function savedTab(): MeetingsTab {
  try {
    const v = window.localStorage.getItem("ollo.meetingsTab") ?? window.localStorage.getItem("ollo.view");
    return v === "notes" || v === "tags" ? v : "timeline";
  } catch {
    return "timeline";
  }
}

function remember(key: string, value: string) {
  try {
    window.localStorage.setItem(key, value);
  } catch {
    // Not remembered.
  }
}

export function App({ onSignOut }: { onSignOut: (why?: string) => void }) {
  const [data, setData] = useState<TimelineResult | null>(null);
  const [offline, setOffline] = useState<string | null>(null);
  const [filter, setFilter] = useState<Filter>({ project: "all", tag: null, archived: false });
  const [search, setSearch] = useState("");
  const [selected, setSelected] = useState<string | null>(takeMeetingLink);
  const [view, setView] = useState<View>(savedView);
  const [tab, setTab] = useState<MeetingsTab>(savedTab);
  const [section, setSection] = useState<SettingsSection>(() => {
    try {
      const v = window.localStorage.getItem("ollo.view");
      return v === "corrections" ? "recording" : v === "types" ? "types" : "general";
    } catch {
      return "general";
    }
  });
  const [calendarMode, setCalendarMode] = useState<CalendarMode>(readCalendarMode);
  const pickCalendarMode = (m: CalendarMode) => {
    setCalendarMode(m);
    saveCalendarMode(m);
  };
  const [notes, setNotes] = useState<Map<string, Notes>>(new Map());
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
  const [focusSearch, setFocusSearch] = useState(0);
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
    setSelected(null);
    setSearch("");
    if (v !== "live") remember("ollo.view", v);
  };
  const pickTab = (t: MeetingsTab) => {
    setTab(t);
    remember("ollo.meetingsTab", t);
  };
  const openSettings = (s: SettingsSection) => {
    setSection(s);
    pickView("settings");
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
  const [sidebarWidth, setSidebarWidth] = useSidebarWidth();

  // A recording that starts shows the live view; once its live text is put away, the view goes back to Home.
  const liveId = recorder.liveText?.id ?? null;
  useEffect(() => {
    if (liveId) {
      setView("live");
      setSelected(null);
    } else setView((v) => (v === "live" ? savedView() : v));
  }, [liveId]);

  useEffect(() => {
    void refresh();
    const timer = window.setInterval(() => {
      // In the background only when notifications are on: that's how they hear a meeting is ready.
      if (document.visibilityState === "visible" || notifyOn()) void refresh();
    }, REFRESH_MS);
    return () => window.clearInterval(timer);
  }, [refresh]);

  const meetings = useMemo(() => (data?.meetings ?? []).filter((m) => m.state !== "Discarded"), [data]);
  const live = useMemo(() => meetings.filter((m) => !m.archived), [meetings]);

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

  // The Meetings view's filters (project, tag, archived); search starts from them.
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
  const searching = search.trim().length >= 2;
  /** The project being looked at, for Ask, the lists and the live view's Brief. */
  const project = filter.project !== "all" && filter.project !== "unfiled" ? filter.project : null;
  const openActions = useMemo(() => filterActions(actionRows(live, notes), "mine").length, [live, notes]);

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

  // The list j and k move through: what the view a meeting was opened from shows, in its order.
  const order = useMemo(() => (view === "home" && !searching ? newestFirst(live) : filtered), [view, searching, live, filtered]);
  const at = order.findIndex((m) => m.sha256 === selected);
  const step = (by: 1 | -1) => {
    if (order.length === 0 || view === "live" || view === "settings") return;
    const next = at < 0 ? 0 : Math.min(order.length - 1, Math.max(0, at + by));
    select(order[next].sha256);
  };
  useEffect(() => {
    if (focusSearch) searchBox.current?.focus();
  }, [focusSearch]);
  const setup = () => {
    showSetupAgain();
    setSetupOpen(true);
    pickView("home");
  };
  useShortcuts({
    search: () => {
      if (view !== "home" && view !== "meetings") pickView("meetings");
      else setSelected(null);
      setFocusSearch((n) => n + 1);
    },
    ask: () => pickView("ask"),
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
    },
    view: (n) => {
      const v = VIEWS[n - 1];
      if (v) pickView(v[0]);
    },
    help: () => setHelpOpen((o) => !o),
    autoSync: (on) =>
      void setAutoSync({ enabled: on })
        .then(() => refresh())
        .catch(() => undefined),
    setup,
    corrections: () => openSettings("recording"),
    types: () => openSettings("types"),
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

  const searchBoxEl = (
    <span className="search-box">
      <SearchIcon />
      <input
        className="search"
        type="search"
        placeholder="Search, transcripts too"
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
  );

  /** One view: its header (a title, a line under it, what it offers on the right) and a body that scrolls on its own. */
  const page = (name: string, head: ReactNode, sub: ReactNode, body: ReactNode, extra?: ReactNode, cls = "") => (
    <div className={`view view-${name}${cls}`}>
      <header className="view-head">
        <div className="view-title">
          <h1>{head}</h1>
          {sub && <p className="muted">{sub}</p>}
        </div>
        {extra && <div className="head-actions">{extra}</div>}
      </header>
      <div className="view-body">{body}</div>
    </div>
  );
  const count = (n: number) => (n === 1 ? "1 meeting" : `${n} meetings`);
  const now = new Date();

  let content: ReactNode;
  if (data === null)
    content = (
      <div className="loading-screen muted">
        <Working size={56} tile />
        <span>{offline ? "Waiting for Ollo to answer…" : "Loading your meetings…"}</span>
      </div>
    );
  else if (current && view !== "live")
    content = (
      <MeetingPanel
        key={current.sha256}
        meeting={current}
        meetings={meetings}
        projects={projects}
        onClose={() => select(null)}
        backTo={searching ? "Search" : VIEW_NAMES[view]}
        onChanged={changed}
        focusAt={focusAt}
        keepAudio={keepAudio}
        onStep={(by) => step(by)}
        canStep={{ prev: at > 0, next: at >= 0 && at < order.length - 1 }}
        onReview={() => setReviewing(current.sha256)}
        models={data.models}
      />
    );
  else if (view === "live" && recorder.liveText)
    content = (
      <LiveView
        link={recorder.liveText}
        recording={recording}
        onDismiss={recorder.dismissLive}
        recorder={recorder}
        projects={projects.filter((p) => !p.archived)}
        meetings={meetings}
        project={project}
        models={data.models}
      />
    );
  else if (searching && (view === "home" || view === "meetings"))
    content = page(
      "search",
      "Search",
      `In ${filter.project === "all" && !filter.tag && !filter.archived ? "every meeting" : heading(filter, projects)}`,
      <SearchView text={search.trim()} meetings={filtered} onSelect={select} onOpenAt={(sha, t) => select(sha, t)} />,
      searchBoxEl,
    );
  else if (view === "actions")
    content = page(
      "actions",
      "Action items",
      "Every action item from every meeting. Tick one off here, in its meeting or in Obsidian.",
      <ActionsView meetings={live} all={meetings} notes={notes} projects={projects} onSelect={select} onChanged={changed} project={filter.project} />,
    );
  else if (view === "decisions")
    content = page(
      "decisions",
      "Decisions",
      "Every decision from every meeting, newest first, and the later meeting that changed it.",
      <DecisionsView meetings={live} all={meetings} notes={notes} projects={projects} onSelect={select} onChanged={changed} project={filter.project} />,
    );
  else if (view === "ask")
    content = page(
      "ask",
      "Ask",
      "Questions about your meetings, answered from the meetings that match best.",
      <AskView projects={projects} project={project} model={data.model} models={data.models} onSelect={select} />,
    );
  else if (view === "settings")
    content = <SettingsView section={section} onSection={setSection} data={data} onSetup={setup} onChanged={refresh} />;
  else if (view === "meetings")
    content = page(
      "meetings",
      heading(filter, projects),
      count(filtered.length),
      <MeetingsBody
        tab={tab}
        filtered={filtered}
        meetings={meetings}
        notes={notes}
        projects={projects}
        selected={selected}
        select={select}
        changed={changed}
        calendarMode={calendarMode}
        pickCalendarMode={pickCalendarMode}
        filter={filter}
        setFilter={setFilter}
        pickTab={pickTab}
        unsynced={data.vault.state === "NotSetUp" || data.vault.state === "Unknown" ? undefined : new Set(data.vault.changed)}
      />,
      <>
        {searchBoxEl}
        <ImportButton recorder={recorder} onProblem={say} />
      </>,
    );
  else
    content = page(
      "home",
      greeting(now),
      now.toLocaleDateString(undefined, { weekday: "long", month: "long", day: "numeric" }),
      <>
        {setupOpen && <SetupChecklist data={data} onClose={() => setSetupOpen(false)} onRefresh={refresh} />}
        <HomeView
          meetings={meetings}
          notes={notes}
          projects={projects}
          recording={recording}
          onSelect={select}
          onReview={setReviewing}
          onRecord={() => document.querySelector<HTMLButtonElement>(".rec-start")?.click()}
          onAllActions={() => pickView("actions")}
          onAllMeetings={() => pickView("meetings")}
          onChanged={changed}
        />
      </>,
      searchBoxEl,
    );

  return (
    <div className={`shell${dropping ? " dropping" : ""}`} style={{ "--sidebar-w": `${sidebarWidth}px` } as CSSProperties} {...drop}>
      <Sidebar
        view={view}
        onView={pickView}
        meetings={meetings}
        projects={projects}
        filter={filter}
        model={data?.model ?? "Unknown"}
        models={data?.models ?? []}
        speechToolsReady={data?.speechToolsReady ?? true}
        openActions={openActions}
        record={<RecordButton recorder={recorder} onOpenLive={recorder.liveText ? () => pickView("live") : undefined} />}
        sync={data && <SyncControl vault={data.vault} onChanged={refresh} line />}
        onFile={(sha, key) => void file(sha, key)}
        onProject={(p) => {
          setFilter({ project: p, tag: null, archived: false });
          pickView("meetings");
        }}
        onChanged={refresh}
        onSignOut={() => onSignOut()}
        onShortcuts={() => setHelpOpen(true)}
      />
      <SidebarResizer width={sidebarWidth} onResize={setSidebarWidth} />
      <main className="main">
        {offline && (
          <p className="banner bad offline" title={offline} role="status">
            Ollo isn't responding{inApp() ? ". If this lasts, choose View → Reload (⌘R)." : ". Is it still running?"}
          </p>
        )}
        {toast && (
          <div className="toast" role="status">
            {toast}
          </div>
        )}
        {!(setupOpen && view === "home") && data?.model === "Unavailable" && view !== "settings" && <SummariesOffBanner onOpen={setup} />}
        <UploadList recorder={recorder} />
        {content}
      </main>
      {reviewing && meetings.some((m) => m.sha256 === reviewing) && (
        <ReviewDialog
          meeting={meetings.find((m) => m.sha256 === reviewing)!}
          onClose={() => setReviewing(null)}
          onCite={(t) => {
            select(reviewing, t);
            setReviewing(null);
          }}
          onChanged={() => void changed()}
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

/** The Meetings view: Timeline (list, week or month), Notes or Tags, filtered by project, tag and archived. */
function MeetingsBody({
  tab,
  filtered,
  meetings,
  notes,
  projects,
  selected,
  select,
  changed,
  calendarMode,
  pickCalendarMode,
  filter,
  setFilter,
  pickTab,
  unsynced,
}: {
  tab: MeetingsTab;
  filtered: Meeting[];
  meetings: Meeting[];
  notes: Map<string, Notes>;
  projects: TimelineResult["projects"];
  selected: string | null;
  select: (sha: string | null, at?: number | null) => void;
  changed: () => Promise<void>;
  calendarMode: CalendarMode;
  pickCalendarMode: (m: CalendarMode) => void;
  filter: Filter;
  setFilter: (f: Filter) => void;
  pickTab: (t: MeetingsTab) => void;
  unsynced: Set<string> | undefined;
}) {
  return (
    <>
      <div className="view-bar meetings-bar">
        <span className="segmented" role="tablist" aria-label="Show meetings as">
          {(
            [
              ["timeline", "Timeline"],
              ["notes", "Notes"],
              ["tags", "Tags"],
            ] as [MeetingsTab, string][]
          ).map(([k, label]) => (
            <button key={k} role="tab" aria-selected={tab === k} className={tab === k ? "on" : undefined} onClick={() => pickTab(k)}>
              {label}
            </button>
          ))}
        </span>
        {tab === "timeline" && <CalendarModePicker mode={calendarMode} onMode={pickCalendarMode} />}
        <span className="grow" />
        {filter.tag && (
          <span className="tag filter-tag">
            #{filter.tag}
            <button aria-label={`Stop filtering by ${filter.tag}`} onClick={() => setFilter({ ...filter, tag: null })}>
              ×
            </button>
          </span>
        )}
        <select
          className="project-filter"
          aria-label="Project"
          value={filter.project}
          onChange={(e) => setFilter({ ...filter, project: e.target.value })}
        >
          <option value="all">All projects</option>
          <option value="unfiled">Not in a project</option>
          {projects
            .filter((p) => !p.archived || p.key === filter.project)
            .map((p) => (
              <option key={p.key} value={p.key}>
                {p.name}
              </option>
            ))}
        </select>
        <label className="toggle small">
          <input
            type="checkbox"
            checked={filter.archived}
            onChange={(e) => setFilter({ ...filter, archived: e.target.checked })}
          />
          Archived
        </label>
      </div>
      {tab === "notes" ? (
        <NotesView meetings={filtered} notes={notes} projects={projects} onSelect={select} onChanged={changed} />
      ) : tab === "tags" ? (
        <TagsView
          meetings={filtered}
          onPick={(tag) => {
            setFilter({ ...filter, tag });
            pickTab("notes");
          }}
        />
      ) : calendarMode === "list" || filtered.length === 0 ? (
        <Timeline
          meetings={filtered}
          projects={projects}
          selected={selected}
          onSelect={select}
          hasAny={meetings.length > 0}
          onShowAll={() => setFilter({ project: "all", tag: null, archived: false })}
          unsynced={unsynced}
        />
      ) : (
        <Calendar mode={calendarMode} meetings={filtered} projects={projects} selected={selected} onSelect={select} />
      )}
    </>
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
