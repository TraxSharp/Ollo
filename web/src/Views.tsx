import { useEffect, useMemo, useState } from "react";
import { search as runSearch, setActionDone, type NotesResult, type SearchResult } from "./trax/index.g";
import { Markdown } from "./markdown";
import { draggable } from "./drag";
import { clock, hue, problemText, speakerName, title, when, type Meeting, type Project } from "./format";
import { SendTasks, TaskAppPicker, taskOf } from "./Export";
import { inApp } from "./key";

export type View = "timeline" | "notes" | "actions" | "tags" | "decisions" | "ask" | "settings" | "corrections" | "types";

export const VIEWS: [View, string][] = [
  ["timeline", "Timeline"],
  ["notes", "Notes"],
  ["actions", "Action items"],
  ["tags", "Tags"],
  ["decisions", "Decisions"],
  ["ask", "Ask"],
];

type Notes = NonNullable<NotesResult>["meetings"][number];
type Shared = {
  meetings: Meeting[];
  notes: Map<string, Notes>;
  projects: Project[];
  onSelect: (sha: string) => void;
  onChanged: () => Promise<void>;
};

const date = (m: Meeting) => when(m).toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" });

function MeetingLink({ m, onSelect }: { m: Meeting; onSelect: (sha: string) => void }) {
  return (
    <button className="link meeting-link" onClick={() => onSelect(m.sha256)}>
      {title(m)} <span className="muted">· {date(m)}</span>
    </button>
  );
}

function ProjectChip({ m, projects }: { m: Meeting; projects: Project[] }) {
  const p = projects.find((x) => x.key === m.projectKey);
  if (!p) return null;
  return (
    <span className="project-chip">
      <span className="dot" style={{ background: `hsl(${hue(p.key)} 65% 52%)` }} />
      {p.name}
    </span>
  );
}

/** A switch remembered in this browser. */
function useRemembered(key: string): [boolean, (on: boolean) => void] {
  const [on, setOn] = useState(() => {
    try {
      return window.localStorage.getItem(key) === "on";
    } catch {
      return false;
    }
  });
  return [
    on,
    (next) => {
      setOn(next);
      try {
        window.localStorage.setItem(key, next ? "on" : "off");
      } catch {
        // Not remembered.
      }
    },
  ];
}

function useTick(onChanged: () => Promise<void>) {
  const [problem, setProblem] = useState<string | null>(null);
  const tick = async (sha256: string, task: string, done: boolean) => {
    setProblem(null);
    try {
      const p = (await setActionDone({ sha256, task, done }))?.output?.problem;
      if (p) setProblem(problemText(p));
      await onChanged();
    } catch (e) {
      setProblem(e instanceof Error ? e.message : String(e));
    }
  };
  return { tick, problem };
}

/** A reading view: each summarized meeting as a card with its gist, summary, decisions and action items. */
export function NotesView({ meetings, notes, projects, onSelect, onChanged }: Shared) {
  const { tick, problem } = useTick(onChanged);
  const shown = meetings.filter((m) => notes.has(m.sha256));
  const waiting = meetings.length - shown.length;
  return (
    <>
      {problem && <p className="problem">{problem}</p>}
      <div className="note-grid">
        {shown.map((m) => (
          <NoteCard key={m.sha256} m={m} n={notes.get(m.sha256)!} projects={projects} onSelect={onSelect} onTick={tick} />
        ))}
      </div>
      {shown.length === 0 && <p className="empty">No summarized meetings here yet.</p>}
      {waiting > 0 && <p className="muted small">{waiting === 1 ? "1 meeting has" : `${waiting} meetings have`} no summary yet: summaries come a few minutes after the transcript.</p>}
    </>
  );
}

function NoteCard({
  m,
  n,
  projects,
  onSelect,
  onTick,
}: {
  m: Meeting;
  n: Notes;
  projects: Project[];
  onSelect: (sha: string) => void;
  onTick: (sha: string, task: string, done: boolean) => Promise<void>;
}) {
  const [open, setOpen] = useState(false);
  return (
    <article className="note-card" {...draggable(m.sha256)}>
      <header>
        <button className="note-title" onClick={() => onSelect(m.sha256)}>
          {title(m)}
        </button>
        <span className="muted small">{date(m)}</span>
      </header>
      <div className="note-tags">
        <ProjectChip m={m} projects={projects} />
        {m.tags.map((t) => (
          <span key={t} className="tag small">
            #{t}
          </span>
        ))}
      </div>
      {n.gist && <p className="gist">{n.gist}</p>}
      {n.summary && (
        <div className={`note-summary${open ? " open" : ""}`}>
          <Markdown text={n.summary} />
        </div>
      )}
      {n.summary && n.summary.length > 280 && (
        <button className="link small" onClick={() => setOpen((o) => !o)}>
          {open ? "Less" : "More"}
        </button>
      )}
      {n.decisions.length > 0 && (
        <>
          <h3>Decisions</h3>
          <ul>
            {n.decisions.map((d, i) => (
              <li key={i}>
                {d}
                {n.decisionNotes[i]?.maybe && <MaybeTag />}
              </li>
            ))}
          </ul>
        </>
      )}
      {n.actionItems.length > 0 && (
        <>
          <h3>Action items</h3>
          <ul className="checks">
            {n.actionItems.map((a, i) => (
              <li key={i} className={a.done ? "done" : ""}>
                <label>
                  <input type="checkbox" checked={a.done} onChange={(e) => void onTick(m.sha256, a.task, e.target.checked)} />
                  <span>
                    <strong style={{ color: `hsl(${hue(a.owner)} 60% var(--speaker-l))` }}>{speakerName(m, a.owner)}</strong> {a.task}
                    {a.maybe && <MaybeTag />}
                  </span>
                </label>
              </li>
            ))}
          </ul>
        </>
      )}
    </article>
  );
}

/** Every action item, grouped by who owns it (you first); tick one to mark it done here and in Obsidian. */
export function ActionsView({ meetings, notes, onSelect, onChanged }: Shared) {
  const { tick, problem } = useTick(onChanged);
  const [showDone, setShowDone] = useState(false);
  const [mine, setMine] = useRemembered("ollo.actions.mine");
  const groups = useMemo(() => {
    // Grouped by the name you gave the speaker, so one person's items across meetings land together.
    const by = new Map<string, { m: Meeting; owner: string; task: string; done: boolean; maybe: boolean }[]>();
    for (const m of meetings)
      for (const a of notes.get(m.sha256)?.actionItems ?? []) {
        if (mine && a.owner !== "You") continue;
        const owner = a.owner === "You" ? "You" : speakerName(m, a.owner);
        const list = by.get(owner) ?? [];
        list.push({ m, owner: a.owner, task: a.task, done: a.done, maybe: a.maybe });
        by.set(owner, list);
      }
    return [...by.entries()].sort(([a], [b]) => (a === "You" ? -1 : b === "You" ? 1 : a.localeCompare(b)));
  }, [meetings, notes, mine]);
  const open = groups.reduce((n, [, items]) => n + items.filter((i) => !i.done).length, 0);
  const [said, setSaid] = useState<string | null>(null);
  const say = (text: string) => {
    setSaid(text);
    window.setTimeout(() => setSaid((s) => (s === text ? null : s)), 6000);
  };
  const openTasks = () => groups.flatMap(([, items]) => items.filter((i) => !i.done).map((i) => taskOf(i.m, i.owner, i.task)));
  return (
    <>
      <div className="view-bar">
        <span className="muted">{open === 1 ? "1 open" : `${open} open`}</span>
        {open > 0 && <SendTasks tasks={openTasks} label={(app) => `Send all open to ${app}`} onStatus={say} />}
        <label className="toggle">
          <input type="checkbox" checked={mine} onChange={(e) => setMine(e.target.checked)} /> Only mine
        </label>
        <label className="toggle">
          <input type="checkbox" checked={showDone} onChange={(e) => setShowDone(e.target.checked)} /> Show done
        </label>
        {/* The Mac app's Settings is a window of its own, so the task app is chosen here. */}
        {inApp() && <TaskAppPicker />}
      </div>
      {said && (
        <p className="muted small" role="status">
          {said}
        </p>
      )}
      {problem && <p className="problem">{problem}</p>}
      {groups.length === 0 && <p className="empty">No action items yet. They come with each meeting's summary.</p>}
      <div className="action-groups">
        {groups.map(([owner, items]) => {
          const list = items.filter((i) => showDone || !i.done);
          if (list.length === 0) return null;
          return (
            <section key={owner} className="action-group">
              <h2 style={{ color: `hsl(${hue(owner)} 60% var(--speaker-l))` }}>
                {owner} <span className="muted">{items.filter((i) => !i.done).length}</span>
              </h2>
              <ul className="checks">
                {list.map((i, k) => (
                  <li key={k} className={i.done ? "done" : ""}>
                    <label>
                      <input type="checkbox" checked={i.done} onChange={(e) => void tick(i.m.sha256, i.task, e.target.checked)} />
                      <span>
                        {i.task}
                        {i.maybe && <MaybeTag />}
                      </span>
                    </label>
                    <MeetingLink m={i.m} onSelect={onSelect} />
                    {!i.done && <SendTasks tasks={() => [taskOf(i.m, i.owner, i.task)]} onStatus={say} className="link small send-task" />}
                  </li>
                ))}
              </ul>
            </section>
          );
        })}
      </div>
    </>
  );
}

/** Every tag with how many meetings carry it; picking one shows those meetings as notes. */
export function TagsView({ meetings, onPick }: { meetings: Meeting[]; onPick: (tag: string) => void }) {
  const tags = useMemo(() => {
    const by = new Map<string, { tag: string; n: number; last: Date }>();
    for (const m of meetings)
      for (const t of m.tags) {
        const k = t.toLowerCase();
        const at = when(m);
        const e = by.get(k);
        if (e) {
          e.n++;
          if (at > e.last) e.last = at;
        } else by.set(k, { tag: t, n: 1, last: at });
      }
    return [...by.values()].sort((a, b) => b.n - a.n || a.tag.localeCompare(b.tag));
  }, [meetings]);
  const max = Math.max(1, ...tags.map((t) => t.n));
  const untagged = meetings.filter((m) => m.tags.length === 0).length;
  return (
    <>
      <div className="tag-grid">
        {tags.map((t) => (
          <button key={t.tag} className="tag-tile" onClick={() => onPick(t.tag)} style={{ ["--w" as string]: `${(t.n / max) * 100}%` }}>
            <span className="tag-name">#{t.tag}</span>
            <span className="tag-count">{t.n}</span>
            <span className="tag-bar" aria-hidden />
            <span className="muted small">last {t.last.toLocaleDateString(undefined, { month: "short", day: "numeric" })}</span>
          </button>
        ))}
      </div>
      {tags.length === 0 && <p className="empty">No tags yet. Summaries add topic tags on their own.</p>}
      {untagged > 0 && <p className="muted small">{untagged === 1 ? "1 meeting has" : `${untagged} meetings have`} no tags.</p>}
    </>
  );
}

/** Marks an item the transcript it cites doesn't clearly back up. */
function MaybeTag() {
  return (
    <span className="maybe-tag" title="The summary has this, but the transcript it cites doesn't clearly say so">
      maybe
    </span>
  );
}

/** Every decision, newest meeting first, grouped by month. */
export function DecisionsView({ meetings, notes, onSelect }: Shared) {
  const months = useMemo(() => {
    const out: { label: string; items: { m: Meeting; d: string; maybe: boolean }[] }[] = [];
    for (const m of meetings) {
      const n = notes.get(m.sha256);
      const ds = n?.decisions ?? [];
      if (ds.length === 0) continue;
      const label = when(m).toLocaleDateString(undefined, { month: "long", year: "numeric" });
      let month = out[out.length - 1];
      if (!month || month.label !== label) out.push((month = { label, items: [] }));
      ds.forEach((d, i) => month.items.push({ m, d, maybe: n?.decisionNotes[i]?.maybe ?? false }));
    }
    return out;
  }, [meetings, notes]);
  return (
    <>
      {months.length === 0 && <p className="empty">No decisions recorded yet.</p>}
      {months.map((month) => (
        <section key={month.label} className="decision-month">
          <h2>{month.label}</h2>
          <ul className="decisions">
            {month.items.map((i, k) => (
              <li key={k}>
                <span className="decision">
                  {i.d}
                  {i.maybe && <MaybeTag />}
                </span>
                <MeetingLink m={i.m} onSelect={onSelect} />
              </li>
            ))}
          </ul>
        </section>
      ))}
    </>
  );
}

const WHERE: Record<string, string> = {
  title: "Title",
  notes: "Your notes",
  mark: "Your note",
  summary: "Summary",
  decision: "Decision",
  action: "Action item",
  transcript: "Transcript",
};

/** Matches in titles, your notes, summaries, decisions, action items and transcripts, by meeting. */
export function SearchView({
  text,
  meetings,
  onSelect,
  onOpenAt,
}: {
  text: string;
  meetings: Meeting[];
  onSelect: (sha: string) => void;
  onOpenAt: (sha: string, seconds: number) => void;
}) {
  const [result, setResult] = useState<SearchResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    let live = true;
    const t = window.setTimeout(() => {
      runSearch({ text })
        .then((r) => live && (setResult(r), setError(null)))
        .catch((e: unknown) => live && setError(e instanceof Error ? e.message : String(e)));
    }, 250);
    return () => {
      live = false;
      window.clearTimeout(t);
    };
  }, [text]);

  const groups = useMemo(() => {
    const by = new Map<string, NonNullable<SearchResult>["hits"]>();
    for (const h of result?.hits ?? []) by.set(h.sha256, [...(by.get(h.sha256) ?? []), h]);
    return meetings.filter((m) => by.has(m.sha256)).map((m) => ({ m, hits: by.get(m.sha256)! }));
  }, [result, meetings]);

  if (error) return <p className="problem">{error}</p>;
  if (!result) return <p className="muted">Searching…</p>;
  return (
    <>
      <p className="muted small">
        {groups.length === 1 ? "1 meeting" : `${groups.length} meetings`} mention “{text}”{result.more && " (showing the first 200 matches)"}
      </p>
      {groups.map(({ m, hits }) => (
        <section key={m.sha256} className="search-group" {...draggable(m.sha256)}>
          <MeetingLink m={m} onSelect={onSelect} />
          <ul>
            {hits.slice(0, 6).map((h, i) => (
              <li key={i}>
                <span className="where">
                  {WHERE[h.where] ?? h.where}
                  {h.speaker && ` · ${speakerName(m, h.speaker)}`}
                  {h.start != null && (
                    <>
                      {" · "}
                      <button className="link at-link" title="Open the transcript here" onClick={() => onOpenAt(m.sha256, h.start!)}>
                        {clock(h.start)}
                      </button>
                    </>
                  )}
                </span>
                <Highlight text={h.snippet} match={text} />
              </li>
            ))}
            {hits.length > 6 && <li className="muted small">and {hits.length - 6} more</li>}
          </ul>
        </section>
      ))}
    </>
  );
}

function Highlight({ text, match }: { text: string; match: string }) {
  const at = text.toLowerCase().indexOf(match.toLowerCase());
  if (at < 0) return <span>{text}</span>;
  return (
    <span>
      {text.slice(0, at)}
      <mark>{text.slice(at, at + match.length)}</mark>
      {text.slice(at + match.length)}
    </span>
  );
}
