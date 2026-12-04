import { reviewEntries, useReviewedVersion, withoutDismissed } from "./Review";
import { Working, WorkingLine } from "./Working";
import { Fragment, useEffect, useId, useMemo, useRef, useState, type ReactNode, type RefObject } from "react";
import {
  archiveMeeting,
  createProject,
  discardMeeting,
  editMeeting,
  nameSpeakers,
  saveMarks,
  retryMeeting,
  setActionDone,
  setMeetingType,
  summarizeMeeting,
  summary as readSummary,
  transcript as readTranscript,
  type SummaryResult,
  type TranscriptResult,
} from "./trax/index.g";
import { Linkify, Markdown } from "./markdown";
import { useMeetingAudio } from "./audio";
import { FixWordForm, useCorrectionsVersion } from "./Corrections";
import { keyHint } from "./shortcuts";
import { askApp, inApp } from "./key";
import { actionsHtml, actionsMarkdown, copyRich, meetingWhen, summaryHtml, summaryMarkdown } from "./copy";
import { ExportMenu, FollowUpButton, SendTasks, taskOf } from "./Export";
import { FileWork } from "./FilePicker";
import { filedFor, filingProblem, type FiledItem, type WorkKind } from "./filing";
import { fileFromMeeting, meetingFiled, meetingFilingOptions } from "./filingApi";
import { useKeptMeetings, useMeetingEvent } from "./calendar/hooks";
import { forgetMeetingEvent } from "./calendar/app";
import { attendeeNames, meetingTitle, suggestProject, type Kept } from "./calendar/event";
import { pickSpeakerNames, speakerVotes } from "./speakers";
import { TypeSelect, useMeetingTypes } from "./MeetingTypes";
import { effectiveType, GENERAL, typeChanged, typeName, type TypeOption } from "./meetingTypes";
import {
  clock,
  duration,
  fromLocalInput,
  hasTranscript,
  hue,
  problemText,
  speakerName,
  speechToolsHelp,
  stateLabel,
  title,
  toLocalInput,
  when,
  type Meeting,
  type Project,
} from "./format";
import { LOCAL_ONLY_WAITING, waitsForLocal, writtenWhere, type ModelRow } from "./cloud";
import { BackIcon, BlockedIcon, BoxDoneIcon, BoxHalfIcon, BoxIcon, ChevronLeft, ChevronRight, DecisionIcon, FlagIcon } from "./icons";

type Props = {
  meeting: Meeting;
  /** Every meeting, for the project a calendar event suggests. */
  meetings: Meeting[];
  projects: Project[];
  /** Back to where it was opened from (the list, Home…), named on the back link. */
  onClose: () => void;
  backTo: string;
  onChanged: () => Promise<void>;
  /** Seconds into the meeting to show in the transcript (a search hit); null for none. */
  focusAt: number | null;
  /** Whether the app keeps recordings, so this one may be played. */
  keepAudio: boolean;
  /** Opens the previous (-1) or next (1) meeting in the list it was opened from. */
  onStep: (by: 1 | -1) => void;
  canStep: { prev: boolean; next: boolean };
  /** Opens the review of its questions, decisions and action items. */
  onReview: () => void;
  /** The models in use (timeline.models): whether a cloud model is on, and a local one connected. */
  models?: readonly ModelRow[];
};

type Tab = "notes" | "transcript" | "audio";
type Form = { title: string; at: string; project: string; tags: string[]; notes: string };

function formOf(m: Meeting): Form {
  return {
    title: m.title ?? "",
    at: toLocalInput(m.recordedAt ?? m.announcedAt),
    project: m.projectKey ?? "",
    tags: m.tags,
    notes: m.notes ?? "",
  };
}

const same = (a: Form, b: Form) =>
  a.title === b.title && a.at === b.at && a.project === b.project && a.notes === b.notes && a.tags.join("\n") === b.tags.join("\n");

/** The summary, read again whenever the meeting moves (a new summary replaces the old one), corrections or a review. */
function useSummary(meeting: Meeting): { data: SummaryResult | null; error: string | null } {
  const [data, setData] = useState<SummaryResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const corrected = useCorrectionsVersion();
  const reviewed = useReviewedVersion();
  const ready = meeting.state === "Summarized";
  useEffect(() => {
    let live = true;
    setError(null);
    if (!ready) return;
    readSummary({ sha256: meeting.sha256 })
      .then((s) => live && setData(s))
      .catch((e: unknown) => live && setError(e instanceof Error ? e.message : String(e)));
    return () => {
      live = false;
    };
  }, [meeting.sha256, meeting.updatedAt, ready, corrected, reviewed]);
  return { data, error };
}

/**
 * One meeting, to read: its header (type, date, length, speakers; the title; Draft email, Export and ⋯), the Notes,
 * Transcript and Audio tabs, and a Details rail (project, type, when, tags, your notes, people, what wrote it). The body
 * and the rail each scroll on their own.
 */
export function MeetingPanel({ meeting, meetings, projects, onClose, backTo, onChanged, focusAt, keepAudio, onStep, canStep, onReview, models = [] }: Props) {
  const player = useRef<HTMLAudioElement | null>(null);
  const [playingAt, setPlayingAt] = useState<number | null>(null);
  const [tab, setTab] = useState<Tab>(focusAt != null ? "transcript" : "notes");
  // A citation in the summary that was clicked: the transcript shows and scrolls there. Nudged by a hair each click, so
  // clicking the same one again scrolls again.
  const [cited, setCited] = useState<number | null>(null);
  const [naming, setNaming] = useState(false);
  const seek = (t: number) => {
    const audio = player.current;
    if (!audio) return false;
    audio.currentTime = t;
    void audio.play();
    return true;
  };
  useEffect(() => {
    if (focusAt != null) setTab("transcript");
  }, [focusAt]);
  const saved = useMemo(() => formOf(meeting), [meeting]);
  const [form, setForm] = useState<Form>(saved);
  const [base, setBase] = useState<Form>(saved);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const [note, setNote] = useState<string | null>(null);
  /** What an export, email draft or task app did, shown under the header for a few seconds. */
  const [said, setSaid] = useState<string | null>(null);
  const say = (text: string) => {
    setSaid(text);
    window.setTimeout(() => setSaid((s) => (s === text ? null : s)), 6000);
  };
  const dirty = !same(form, base);
  const kept = useMeetingEvent(meeting.sha256);
  const formId = `meeting-form-${useId().replace(/:/g, "")}`;
  const { data: summary, error: summaryError } = useSummary(meeting);

  // The timeline refreshes every few seconds. Take the server's values when nothing here is being edited.
  useEffect(() => {
    if (!same(saved, base)) {
      setBase(saved);
      setForm((f) => (same(f, base) ? saved : f));
    }
  }, [saved, base]);

  const run = async (what: () => Promise<{ output: { problem: string | null } | null } | null>, done?: string) => {
    setBusy(true);
    setProblem(null);
    setNote(null);
    try {
      const p = (await what())?.output?.problem;
      if (p) setProblem(problemText(p));
      else if (done) setNote(done);
      await onChanged();
      return !p;
    } catch (e) {
      setProblem(e instanceof Error ? e.message : String(e));
      return false;
    } finally {
      setBusy(false);
    }
  };

  const save = async () => {
    // Keep a recorded time only if the user changed it, so the timeline still falls back to the announce time.
    const atChanged = form.at !== toLocalInput(meeting.recordedAt ?? meeting.announcedAt);
    const ok = await run(
      () =>
        editMeeting({
          sha256: meeting.sha256,
          title: form.title.trim() || null,
          recordedAt: atChanged ? fromLocalInput(form.at) : meeting.recordedAt,
          projectKey: form.project || null,
          tags: form.tags,
          notes: form.notes.trim() ? form.notes : null,
        }),
      "Saved",
    );
    if (ok) setBase(form);
  };

  const state = stateLabel(meeting.state);
  const canRetry = meeting.state === "TranscribeFailed" || meeting.state === "Cancelled";
  const canDiscard = !["Transcribing", "Summarizing", "Discarded"].includes(meeting.state);
  const canSummarize = hasTranscript(meeting.state) && meeting.state !== "Summarizing";
  const active = projects.filter((p) => !p.archived || p.key === form.project);
  const types = useMeetingTypes();
  const projectType = projects.find((p) => p.key === meeting.projectKey)?.meetingType ?? null;
  const effective = effectiveType(meeting.meetingType, projectType, types);
  const project = projects.find((p) => p.key === meeting.projectKey);
  const entries = summary?.ready ? reviewEntries(summary) : [];
  const toReview = entries.filter((e) => e.keep === null).length;
  const onFiling = (t: string | null, p: string | null) => setForm((f) => ({ ...f, title: t ?? f.title, project: p ?? f.project }));
  const summarize = () => void run(() => summarizeMeeting({ sha256: meeting.sha256 }), "Summarizing");

  const meta = [
    summary?.ready ? (summary.typeName ?? typeName(summary.type, types)) : typeName(effective, types),
    when(meeting).toLocaleString(undefined, { weekday: "short", month: "short", day: "numeric", hour: "numeric", minute: "2-digit" }),
    duration(meeting.audioSeconds),
    meeting.speakers ? `${meeting.speakers} speaker${meeting.speakers === 1 ? "" : "s"}` : null,
    project?.name,
  ].filter(Boolean);

  const more: [string, () => void, boolean?][] = [];
  if (entries.length > 0) more.push([toReview > 0 ? `Review ${toReview}…` : "Review…", onReview]);
  if (canSummarize) more.push([meeting.state === "Summarized" ? "Summarize again" : "Summarize now", summarize]);
  if (canRetry) more.push(["Retry transcription", () => void run(() => retryMeeting({ sha256: meeting.sha256 }), "Transcribing again")]);
  more.push([
    meeting.archived ? "Restore" : "Archive",
    () => void run(() => archiveMeeting({ sha256: meeting.sha256, archived: !meeting.archived }), meeting.archived ? "Restored" : "Archived"),
  ]);
  if (canDiscard)
    more.push([
      "Discard…",
      () => {
        if (window.confirm(`Discard “${title(meeting)}”? It leaves the timeline for good.`))
          void run(() => discardMeeting({ sha256: meeting.sha256 })).then((ok) => {
            if (!ok) return;
            forgetMeetingEvent(meeting.sha256);
            onClose();
          });
      },
      true,
    ]);

  return (
    <article className="meeting" aria-label={title(meeting)}>
      {/* Printed instead of the header and the rail (styles.css, @media print). */}
      <header className="print-head">
        <h1>{title(meeting)}</h1>
        <p>{[meetingWhen(meeting), project?.name, duration(meeting.audioSeconds)].filter(Boolean).join(" · ")}</p>
        {meeting.tags.length > 0 && <p>{meeting.tags.map((t) => `#${t}`).join(" ")}</p>}
        {meeting.notes?.trim() && (
          <>
            <h2>My notes</h2>
            <p className="print-notes">{meeting.notes.trim()}</p>
          </>
        )}
      </header>
      <div className="meeting-main">
        <header className="meeting-head">
          <div className="meeting-crumbs">
            <button className="link back" title={`Back${keyHint("escape")}`} onClick={onClose}>
              <ChevronLeft size={14} /> {backTo}
            </button>
            <span className="panel-nav">
              <button className="icon" aria-label="Previous meeting" title="Previous meeting (K)" disabled={!canStep.prev} onClick={() => onStep(-1)}>
                <ChevronLeft size={16} />
              </button>
              <button className="icon" aria-label="Next meeting" title="Next meeting (J)" disabled={!canStep.next} onClick={() => onStep(1)}>
                <ChevronRight size={16} />
              </button>
            </span>
          </div>
          <p className="meeting-meta">
            {state.tone !== "done" && (
              <span className={`chip ${state.tone}`}>
                {state.tone === "busy" && <Working size={11} />}
                {state.text}
              </span>
            )}
            <span>{meta.join(" · ")}</span>
          </p>
          <div className="meeting-title-row">
            <input
              className="title-input"
              form={formId}
              value={form.title}
              maxLength={120}
              placeholder={title(meeting)}
              onChange={(e) => setForm({ ...form, title: e.target.value })}
              aria-label="Title"
            />
            <span className="meeting-actions">
              <FollowUpButton meeting={meeting} onStatus={say} />
              <ExportMenu meeting={meeting} onStatus={say} />
              <MoreMenu items={more} disabled={busy} />
            </span>
          </div>
          {said && (
            <p className="muted small panel-said" role="status">
              {said}
            </p>
          )}
          <div className="tabs meeting-tabs" role="tablist" aria-label="Meeting">
            {(
              [
                ["notes", "Notes"],
                ["transcript", "Transcript"],
                ["audio", "Audio"],
              ] as [Tab, string][]
            ).map(([k, label]) => (
              <button key={k} role="tab" aria-selected={tab === k} className={`tab${tab === k ? " on" : ""}`} onClick={() => setTab(k)}>
                {label}
              </button>
            ))}
          </div>
        </header>
        <div className="meeting-body">
          <div className="tab-notes" hidden={tab !== "notes"}>
            {!hasTranscript(meeting.state) ? (
              <NotReady meeting={meeting} />
            ) : (
              <Summary
                meeting={meeting}
                data={summary}
                error={summaryError}
                waitsForLocal={waitsForLocal(project?.keepLocal ?? false, models)}
                onStatus={say}
                types={types}
                effective={effective}
                busy={busy}
                onSummarize={summarize}
                onReview={onReview}
                onChanged={onChanged}
                onCite={(t) => {
                  setTab("transcript");
                  setCited((c) => (c === t ? t + 1e-6 : t));
                }}
                onFiling={onFiling}
              />
            )}
          </div>
          {keepAudio && hasTranscript(meeting.state) && (
            <div className="tab-player" hidden={tab === "notes"}>
              <Player meeting={meeting} player={player} onTime={setPlayingAt} />
            </div>
          )}
          <div className="tab-audio" hidden={tab !== "audio"}>
            {!keepAudio ? (
              <p className="muted">Ollo doesn't keep recordings once they're transcribed (KeepAudio is off), so there's nothing to play.</p>
            ) : !hasTranscript(meeting.state) ? (
              <p className="muted">The recording can be played once it's transcribed.</p>
            ) : (
              <p className="muted small">Then click any time in the transcript to hear it from there.</p>
            )}
          </div>
          <div className="tab-transcript" hidden={tab !== "transcript"}>
            <Transcript
              meeting={meeting}
              focusAt={cited ?? focusAt}
              playingAt={playingAt}
              onSeek={seek}
              onChanged={onChanged}
              attendees={attendeeNames(kept?.event ?? null)}
              naming={naming}
              onNaming={setNaming}
              visible={tab === "transcript"}
            />
          </div>
        </div>
      </div>

      <aside className="meeting-rail" aria-label="Details">
        <p className="lab">Details</p>
        <form
          id={formId}
          className="meeting-form"
          onSubmit={(e) => {
            e.preventDefault();
            if (dirty && !busy) void save();
          }}
        >
          <label className="block">
            <span>Project</span>
            <ProjectSelect
              value={form.project}
              projects={active}
              onChange={(project) => setForm({ ...form, project })}
              onCreate={async (name) => {
                setProblem(null);
                try {
                  const answer = await createProject({ name });
                  const key = answer?.output?.key;
                  if (answer?.output?.problem || !key) setProblem(problemText(answer?.output?.problem ?? "BAD_NAME"));
                  else {
                    await onChanged();
                    setForm((f) => ({ ...f, project: key }));
                  }
                } catch (e) {
                  setProblem(e instanceof Error ? e.message : String(e));
                }
              }}
            />
          </label>
          <label className="block">
            <span>Type</span>
            <TypeSelect
              value={meeting.meetingType ?? ""}
              disabled={busy}
              types={projectType || meeting.meetingType === GENERAL ? types : types.filter((t) => t.key !== GENERAL)}
              unset={projectType ? `As its project: ${typeName(projectType, types)}` : "General"}
              onChange={(type) => void run(() => setMeetingType({ sha256: meeting.sha256, type: type || null }), "Type saved")}
            />
          </label>
          <label className="block">
            <span>When</span>
            <input type="datetime-local" value={form.at} onChange={(e) => setForm({ ...form, at: e.target.value })} />
          </label>
          <label className="block">
            <span>Tags</span>
            <TagInput tags={form.tags} onChange={(tags) => setForm({ ...form, tags })} />
          </label>
          <label className="block">
            <span>Your notes</span>
            <textarea rows={4} value={form.notes} maxLength={20000} placeholder="Your own notes" onChange={(e) => setForm({ ...form, notes: e.target.value })} />
          </label>
          <div className="form-actions">
            <button type="submit" className="primary" disabled={!dirty || busy}>
              Save
            </button>
            {dirty && (
              <button type="button" className="link" onClick={() => setForm(base)}>
                Undo changes
              </button>
            )}
            <span className="status">
              {problem && <span className="problem">{problem}</span>}
              {!problem && note && !dirty && <span className="muted">{note}</span>}
            </span>
          </div>
        </form>
        {kept && <CalendarFiling meeting={meeting} kept={kept} form={form} meetings={meetings} projects={active} onFiling={onFiling} />}

        <p className="lab">People</p>
        <People meeting={meeting} />
        {hasTranscript(meeting.state) && (
          <button
            className="link small rail-link"
            onClick={() => {
              setTab("transcript");
              setNaming(true);
            }}
          >
            Name speakers
          </button>
        )}

        {summary?.ready && summary.model && (
          <>
            <p className="lab">Written by</p>
            <p className="small written-by">
              {writtenWhere(summary.model, summary.where, summary.provider)}
              {summary.madeAt && <span className="muted"> · {new Date(summary.madeAt).toLocaleString()}</span>}
            </p>
          </>
        )}
        {meeting.fileName && <p className="muted small file-name">{meeting.fileName}</p>}
      </aside>
    </article>
  );
}

/** The ⋯ menu: Archive, Discard, Summarize again and the rest. */
function MoreMenu({ items, disabled }: { items: [string, () => void, boolean?][]; disabled: boolean }) {
  const [open, setOpen] = useState(false);
  const box = useRef<HTMLSpanElement>(null);
  useEffect(() => {
    if (!open) return;
    const away = (e: MouseEvent) => !box.current?.contains(e.target as Node) && setOpen(false);
    document.addEventListener("mousedown", away);
    return () => document.removeEventListener("mousedown", away);
  }, [open]);
  return (
    <span className="menu-anchor" ref={box}>
      <button className="more" aria-label="More" title="More" aria-haspopup="menu" aria-expanded={open} disabled={disabled} onClick={() => setOpen((o) => !o)}>
        ⋯
      </button>
      {open && (
        <span className="menu" role="menu" onKeyDown={(e) => e.key === "Escape" && (e.stopPropagation(), setOpen(false))}>
          {items.map(([text, act, danger]) => (
            <button
              key={text}
              role="menuitem"
              className={danger ? "danger" : undefined}
              onClick={() => {
                setOpen(false);
                act();
              }}
            >
              {text}
            </button>
          ))}
        </span>
      )}
    </span>
  );
}

/** Who spoke: the names you gave the speakers, then how many others. */
function People({ meeting }: { meeting: Meeting }) {
  const named = meeting.speakerNames.filter((n) => n.name.trim());
  const others = Math.max(0, (meeting.speakers ?? 0) - named.length);
  if (named.length === 0 && others === 0) return <p className="muted small">Nobody yet: the speakers come with the transcript.</p>;
  return (
    <p className="small people">
      {named.map((n, i) => (
        <Fragment key={n.label}>
          {i > 0 && " · "}
          <span style={{ color: `hsl(${hue(n.label)} 60% var(--speaker-l))` }}>{n.name}</span>
        </Fragment>
      ))}
      {others > 0 && (
        <span className="muted">
          {named.length > 0 ? " · " : ""}
          {others === 1 ? (named.length ? "1 other" : "1 speaker") : `${others} ${named.length ? "others" : "speakers"}`}
        </span>
      )}
    </p>
  );
}

function ProjectSelect({
  value,
  projects,
  onChange,
  onCreate,
}: {
  value: string;
  projects: Project[];
  onChange: (key: string) => void;
  onCreate: (name: string) => Promise<void>;
}) {
  const [naming, setNaming] = useState(false);
  const [name, setName] = useState("");
  if (naming)
    return (
      <input
        autoFocus
        maxLength={60}
        placeholder="New project name"
        value={name}
        onChange={(e) => setName(e.target.value)}
        onKeyDown={(e) => {
          if (e.key === "Enter") {
            e.preventDefault();
            const n = name.trim();
            setNaming(false);
            setName("");
            if (n) void onCreate(n);
          }
          if (e.key === "Escape") setNaming(false);
        }}
        onBlur={() => setNaming(false)}
      />
    );
  return (
    <select
      value={value}
      onChange={(e) => {
        if (e.target.value === "__new") setNaming(true);
        else onChange(e.target.value);
      }}
    >
      <option value="">None</option>
      {projects.map((p) => (
        <option key={p.key} value={p.key}>
          {p.name}
          {p.archived ? " (archived)" : ""}
        </option>
      ))}
      <option value="__new">New project…</option>
    </select>
  );
}

function TagInput({ tags, onChange }: { tags: string[]; onChange: (tags: string[]) => void }) {
  const [draft, setDraft] = useState("");
  const add = (raw: string) => {
    const parts = raw
      .split(",")
      .map((t) => t.trim().replace(/^#/, ""))
      .filter(Boolean);
    const next = [...tags];
    for (const p of parts) if (!next.some((t) => t.toLowerCase() === p.toLowerCase()) && next.length < 20) next.push(p.slice(0, 30));
    onChange(next);
    setDraft("");
  };
  return (
    <div className="tag-input">
      {tags.map((t) => (
        <span key={t} className="tag">
          #{t}
          <button type="button" aria-label={`Remove ${t}`} onClick={() => onChange(tags.filter((x) => x !== t))}>
            ×
          </button>
        </span>
      ))}
      <input
        value={draft}
        placeholder={tags.length ? "" : "Add a tag"}
        onChange={(e) => {
          if (e.target.value.endsWith(",")) add(e.target.value);
          else setDraft(e.target.value);
        }}
        onKeyDown={(e) => {
          if (e.key === "Enter" && draft.trim()) {
            e.preventDefault();
            add(draft);
          }
          if (e.key === "Backspace" && !draft && tags.length) onChange(tags.slice(0, -1));
        }}
        onBlur={() => draft.trim() && add(draft)}
        aria-label="Add a tag"
      />
    </div>
  );
}

function Player({ meeting, player, onTime }: { meeting: Meeting; player: RefObject<HTMLAudioElement | null>; onTime: (t: number) => void }) {
  const [wanted, setWanted] = useState(false);
  const audio = useMeetingAudio(meeting.sha256, wanted);
  if (!wanted)
    return (
      <div className="player">
        <button onClick={() => setWanted(true)}>▶ Load the recording</button>
        <span className="muted small">Then click any time in the transcript to hear it.</span>
      </div>
    );
  return (
    <div className="player">
      {audio.state === "loading" && (
        <span className="muted small working-line">
          <Working size={14} /> Loading the recording…
        </span>
      )}
      {audio.state === "none" && <span className="muted small">No recording was kept for this meeting.</span>}
      {audio.state === "error" && <span className="problem small">Couldn't load the recording ({audio.error}).</span>}
      {audio.url && <audio ref={player} src={audio.url} controls preload="auto" onTimeUpdate={(e) => onTime(e.currentTarget.currentTime)} />}
    </div>
  );
}

/** Before there's a transcript: waiting for the speech tools, transcribing, or failed. */
function NotReady({ meeting }: { meeting: Meeting }) {
  if (meeting.state === "WaitingForTools") return <WaitingForTools />;
  if (meeting.state === "Transcribing" || meeting.state === "Announced")
    return <WorkingLine>Transcribing… a 30-minute meeting takes about 3–4 minutes. Recorded {when(meeting).toLocaleString()}.</WorkingLine>;
  return <p className="muted">No transcript. Retry the transcription from ⋯ above.</p>;
}

type Paragraph = { speaker: string; start: number; end: number; text: string };

function Transcript({
  meeting,
  focusAt,
  playingAt,
  onSeek,
  onChanged,
  attendees,
  naming,
  onNaming,
  visible,
}: {
  meeting: Meeting;
  focusAt: number | null;
  playingAt: number | null;
  onSeek: (t: number) => boolean;
  onChanged: () => Promise<void>;
  /** The people of the meeting's calendar event, offered as names. */
  attendees: string[];
  naming: boolean;
  onNaming: (on: boolean) => void;
  /** Its tab is shown: a time to scroll to waits until then. */
  visible: boolean;
}) {
  const [data, setData] = useState<TranscriptResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [fixing, setFixing] = useState<string | null>(null);
  const corrected = useCorrectionsVersion();
  const [marked, setMarked] = useState<number | null>(focusAt);
  const ready = hasTranscript(meeting.state);
  const list = useRef<HTMLDivElement>(null);

  useEffect(() => {
    let live = true;
    setError(null);
    if (!ready) {
      setData(null);
      return;
    }
    readTranscript({ sha256: meeting.sha256 })
      .then((t) => live && setData(t))
      .catch((e: unknown) => live && setError(e instanceof Error ? e.message : String(e)));
    return () => {
      live = false;
    };
  }, [meeting.sha256, ready, corrected]);

  // Consecutive lines from one speaker read as one paragraph.
  const paragraphs = useMemo(() => {
    const out: Paragraph[] = [];
    for (const l of data?.lines ?? []) {
      if (!l.text.trim()) continue;
      const last = out[out.length - 1];
      if (last && last.speaker === l.speaker) {
        last.text += " " + l.text.trim();
        last.end = l.end;
      } else out.push({ speaker: l.speaker, start: l.start, end: l.end, text: l.text.trim() });
    }
    return out;
  }, [data]);
  const labels = useMemo(() => [...new Set(paragraphs.map((p) => p.speaker))], [paragraphs]);

  // Each of your notes sits after the paragraph it was made in (before the first one, if made before anyone spoke).
  const marksAfter = useMemo(() => {
    const by = new Map<number, Mark[]>();
    for (const m of meeting.marks) {
      let i = -1;
      for (let k = 0; k < paragraphs.length && paragraphs[k].start <= m.at; k++) i = k;
      by.set(i, [...(by.get(i) ?? []), m]);
    }
    return by;
  }, [meeting.marks, paragraphs]);
  const [adding, setAdding] = useState<number | null>(null);
  const [markProblem, setMarkProblem] = useState<string | null>(null);
  const saveAll = async (marks: Mark[]) => {
    setMarkProblem(null);
    try {
      const p = (await saveMarks({ sha256: meeting.sha256, marks: marks.map(({ at, text }) => ({ at, text })), merge: false }))?.output?.problem;
      if (p) setMarkProblem(problemText(p));
      await onChanged();
      return !p;
    } catch (e) {
      setMarkProblem(e instanceof Error ? e.message : String(e));
      return false;
    }
  };
  const marksAt = (i: number) =>
    (marksAfter.get(i) ?? []).map((m, k) => <MarkNote key={`m${i}-${k}`} mark={m} onRemove={() => void saveAll(meeting.marks.filter((x) => x !== m))} />);

  const at = (t: number | null) => (t == null ? -1 : paragraphs.findIndex((p) => t >= p.start - 0.5 && t < p.end + 0.5));
  const markedIndex = at(marked);
  const playingIndex = at(playingAt);

  // Opened at a time (a search hit, a citation): scroll the paragraph there into view once the tab shows.
  useEffect(() => setMarked(focusAt), [focusAt]);
  useEffect(() => {
    if (markedIndex < 0 || !visible) return;
    list.current?.querySelector(`[data-p="${markedIndex}"]`)?.scrollIntoView({ block: "center", behavior: "smooth" });
  }, [markedIndex, visible]);

  return (
    <section className="transcript" aria-label="Transcript">
      <div className="section-head">
        <h2>Transcript</h2>
        {labels.length > 0 && (
          <span className="copy-actions">
            <button
              className="link small"
              title="Select the wrong words in the transcript first, then fix them in every meeting"
              // Read the selection before the click moves it.
              onMouseDown={(e) => e.preventDefault()}
              onClick={() => setFixing((f) => (f === null ? (window.getSelection()?.toString().trim().slice(0, 100) ?? "") : null))}
            >
              {fixing === null ? "Fix a word" : "Close"}
            </button>
            <button className="link small" onClick={() => onNaming(!naming)}>
              {naming ? "Close" : "Name speakers"}
            </button>
          </span>
        )}
      </div>
      {fixing !== null && <FixWordForm initial={fixing} onDone={() => setFixing(null)} />}
      {naming && labels.length > 0 && (
        <SpeakerNames
          meeting={meeting}
          labels={labels}
          attendees={attendees}
          paragraphs={paragraphs}
          onDone={() => {
            onNaming(false);
            void onChanged();
          }}
        />
      )}
      {!ready && <NotReady meeting={meeting} />}
      {error && <p className="problem">{error}</p>}
      {ready && data && paragraphs.length === 0 && <p className="muted">No speech was found in this recording.</p>}
      {markProblem && <p className="problem">{markProblem}</p>}
      <div ref={list}>
        {marksAt(-1)}
        {paragraphs.map((p, i) => (
          <Fragment key={i}>
            <p data-p={i} className={`line${i === markedIndex ? " marked" : ""}${i === playingIndex ? " playing" : ""}`}>
              <span className="speaker" style={{ color: `hsl(${hue(p.speaker)} 60% var(--speaker-l))` }}>
                {speakerName(meeting, p.speaker)}
              </span>
              <button
                className="at"
                title="Jump here"
                onClick={() => {
                  setMarked(p.start);
                  onSeek(p.start);
                }}
              >
                {clock(p.start)}
              </button>
              <button className="add-mark" title="Write a note here, such as a link" onClick={() => setAdding(adding === i ? null : i)}>
                + note
              </button>
              <span className="text">{p.text}</span>
            </p>
            {marksAt(i)}
            {adding === i && (
              <MarkForm
                at={p.start}
                onCancel={() => setAdding(null)}
                onSave={async (text) => {
                  if (await saveAll([...meeting.marks, { at: p.start, text }])) setAdding(null);
                }}
              />
            )}
          </Fragment>
        ))}
      </div>
    </section>
  );
}

type Mark = Meeting["marks"][number];

/** One of your notes in the transcript, its links clickable. */
function MarkNote({ mark, onRemove }: { mark: Mark; onRemove: () => void }) {
  return (
    <div className="mark-note">
      <span className="mark-at">{clock(mark.at)}</span>
      <span className="mark-text">
        <Linkify text={mark.text} />
      </span>
      <button
        className="icon"
        aria-label="Delete this note"
        onClick={() => {
          if (window.confirm("Delete this note?")) onRemove();
        }}
      >
        ×
      </button>
    </div>
  );
}

function MarkForm({ at, onSave, onCancel }: { at: number; onSave: (text: string) => Promise<void>; onCancel: () => void }) {
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  return (
    <form
      className="mark-form"
      onSubmit={(e) => {
        e.preventDefault();
        if (!text.trim()) return;
        setBusy(true);
        void onSave(text.trim()).finally(() => setBusy(false));
      }}
    >
      <span className="mark-at">{clock(at)}</span>
      <input
        autoFocus
        value={text}
        maxLength={2000}
        placeholder="A note or a link (github.com/…)"
        onChange={(e) => setText(e.target.value)}
        onKeyDown={(e) => {
          if (e.key === "Escape") {
            e.stopPropagation();
            onCancel();
          }
        }}
        aria-label="Note"
      />
      <button type="submit" className="primary" disabled={busy || !text.trim()}>
        Add
      </button>
    </form>
  );
}

/** Names for each speaker label in this meeting; the transcript, summary, note and next summary use them. */
function SpeakerNames({ meeting, labels, attendees, paragraphs, onDone }: { meeting: Meeting; labels: string[]; attendees: string[]; paragraphs: Paragraph[]; onDone: () => void }) {
  const choices = `speaker-choices-${meeting.sha256.slice(0, 12)}`;
  const [names, setNames] = useState<Record<string, string>>(() =>
    Object.fromEntries(labels.map((l) => [l, meeting.speakerNames.find((n) => n.label === l)?.name ?? ""])),
  );
  // From what was said, never from anyone's voice: a suggestion, used only if you press it.
  const votes = useMemo(() => speakerVotes(paragraphs, attendees), [paragraphs, attendees]);
  const suggested = useMemo(() => pickSpeakerNames(votes, names), [votes, names]);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const save = async () => {
    setBusy(true);
    setProblem(null);
    try {
      const p = (await nameSpeakers({ sha256: meeting.sha256, names: Object.entries(names).map(([label, name]) => ({ label, name })) }))?.output?.problem;
      if (p) setProblem(problemText(p));
      else onDone();
    } catch (e) {
      setProblem(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };
  return (
    <form
      className="speaker-names"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      {labels.map((l) => (
        <label key={l}>
          <span style={{ color: `hsl(${hue(l)} 60% var(--speaker-l))` }}>{l}</span>
          <input maxLength={60} placeholder={l} list={attendees.length ? choices : undefined} value={names[l] ?? ""} onChange={(e) => setNames({ ...names, [l]: e.target.value })} />
          {suggested[l] && (
            <button type="button" className="link small" title={`Suggested because they ${suggested[l].why}`} onClick={() => setNames({ ...names, [l]: suggested[l].name })}>
              {suggested[l].name}?
            </button>
          )}
        </label>
      ))}
      {attendees.length > 0 && (
        <>
          <datalist id={choices}>
            {attendees.map((a) => (
              <option key={a} value={a} />
            ))}
          </datalist>
          <p className="muted small speaker-choices">
            From your calendar:{" "}
            {attendees.map((a, i) => (
              <Fragment key={a}>
                {i > 0 && ", "}
                <button
                  type="button"
                  className="link small"
                  title="Use this name for the first speaker without one"
                  onClick={() => {
                    const free = labels.find((l) => !(names[l] ?? "").trim());
                    if (free) setNames({ ...names, [free]: a });
                  }}
                >
                  {a}
                </button>
              </Fragment>
            ))}
          </p>
        </>
      )}
      <div className="form-actions">
        <button type="submit" className="primary" disabled={busy}>
          Save names
        </button>
        <span className="muted small">Summarize again for the summary's own wording to use them.</span>
        {problem && <span className="problem">{problem}</span>}
      </div>
    </form>
  );
}

function Summary({
  meeting,
  data: all,
  error,
  waitsForLocal: localOnly,
  types,
  effective,
  busy,
  onSummarize,
  onCite,
  onFiling,
  onReview,
  onStatus,
  onChanged,
}: {
  meeting: Meeting;
  data: SummaryResult | null;
  error: string | null;
  /** Its project keeps it local, a cloud model is on and no local model is connected: it waits, and says so. */
  waitsForLocal: boolean;
  types: TypeOption[];
  /** The type the meeting's next summary would be made as. */
  effective: string;
  busy: boolean;
  onSummarize: () => void;
  onReview: () => void;
  /** Says what sending action items to a task app did. */
  onStatus: (text: string) => void;
  onCite: (t: number) => void;
  /** Fills the Details with a suggested title and project; you save it as any other change. */
  onFiling: (title: string | null, project: string | null) => void;
  onChanged: () => Promise<void>;
}) {
  const [copied, setCopied] = useState<string | null>(null);
  const [showDismissed, setShowDismissed] = useState(false);
  // What you dismissed after the meeting is left out, unless you ask to see it.
  const data = all?.ready && !showDismissed ? withoutDismissed(all) : all;
  const entries = all?.ready ? reviewEntries(all) : [];
  const toReview = entries.filter((e) => e.keep === null).length;
  const dismissed = entries.filter((e) => e.keep === false).length;
  const ready = meeting.state === "Summarized";

  // Rich text for documents and chat apps, with the Markdown as its plain text.
  const copy = async (what: string, html: string, text: string) => {
    setCopied((await copyRich(html, text)) ? `Copied ${what}` : "The browser didn't allow copying");
    window.setTimeout(() => setCopied(null), 2500);
  };
  const done = new Set(meeting.done.map((d) => d.toLowerCase()));
  // Where its action items and decisions were filed (an issue, a comment…), each filed only when you press Send.
  const [filed, setFiled] = useState<FiledItem[]>([]);
  useEffect(() => {
    let live = true;
    setFiled([]);
    if (ready) void meetingFiled(meeting.sha256).then((f) => live && setFiled(f));
    return () => {
      live = false;
    };
  }, [meeting.sha256, ready]);
  const file = (kind: WorkKind, text: string) => (
    <FileWork
      filed={filedFor(filed, kind, text)}
      load={() => meetingFilingOptions(meeting.sha256, kind, text)}
      send={(pick) =>
        fileFromMeeting(meeting.sha256, kind, text, pick).then((a) => {
          if (!("ok" in a)) return filingProblem(a.problem, a.message);
          setFiled(a.ok.all);
          return null;
        })
      }
    />
  );
  const tick = async (task: string, on: boolean) => {
    try {
      const p = (await setActionDone({ sha256: meeting.sha256, task, done: on }))?.output?.problem;
      if (p) onStatus(problemText(p));
      await onChanged();
    } catch (e) {
      onStatus(e instanceof Error ? e.message : String(e));
    }
  };

  return (
    <section className="summary" aria-label="Summary">
      {ready && data?.ready && (
        <div className="copy-actions summary-tools">
          {copied && <span className="muted small">{copied}</span>}
          {entries.length > 0 && (
            <button className={toReview > 0 ? "small" : "link small"} onClick={onReview} title="Keep or dismiss its questions, decisions and action items">
              {toReview > 0 ? `Review ${toReview}` : "Review"}
            </button>
          )}
          <button className="link small" onClick={() => void copy("the summary", summaryHtml(meeting, data), summaryMarkdown(meeting, data))}>
            Copy summary
          </button>
          {data.actionItems.length > 0 && (
            <button className="link small" onClick={() => void copy("the action items", actionsHtml(meeting, data, done), actionsMarkdown(meeting, data, done))}>
              Copy action items
            </button>
          )}
        </div>
      )}
      {meeting.state === "Summarizing" && <WorkingLine>Summarizing… usually under a minute.</WorkingLine>}
      {meeting.state === "Transcribed" &&
        (localOnly ? (
          <p className="local-only-waiting" role="status">
            {LOCAL_ONLY_WAITING}. This project keeps its meetings off the cloud model, so the summary waits for your own model server.
          </p>
        ) : (
          <p className="muted">Waiting for the model. It starts on its own once the model server answers.</p>
        ))}
      {meeting.state === "SummarizeFailed" && <p className="problem">The summary failed. Try Summarize now from ⋯ above.</p>}
      {error && <p className="problem">{error}</p>}
      {ready && data?.ready && (
        <>
          <Filing meeting={meeting} data={data} onFiling={onFiling} />
          {types.length > 0 && typeChanged(data.type, effective) && (
            <p className="type-offer">
              <span className="muted small">Summarized as {data.typeName ?? typeName(data.type, types)}. </span>
              <button className="link small" disabled={busy} onClick={onSummarize}>
                Summarize again as {typeName(effective, types)}
              </button>
            </p>
          )}
          {data.gist && <p className="gist">{data.gist}</p>}
          {data.summary && (
            <div className="summary-text">
              <Markdown text={data.summary} />
            </div>
          )}
          <Decisions items={decisionsOf(data).filter((d) => !d.maybe)} onCite={onCite} file={file} />
          <Actions
            meeting={meeting}
            items={data.actionItems.filter((a) => !a.maybe)}
            done={done}
            file={file}
            onTick={tick}
            onCite={onCite}
            onStatus={onStatus}
            head={
              data.actionItems.some((a) => !a.maybe && !done.has(a.task.toLowerCase())) && (
                <SendTasks
                  tasks={() => data.actionItems.filter((a) => !done.has(a.task.toLowerCase())).map((a) => taskOf(meeting, a.owner, a.task))}
                  label={(app) => `Send open items to ${app}`}
                  onStatus={onStatus}
                  className="small ghost"
                />
              )
            }
          />
          <FollowUps items={data.followUps} />
          <Reversals items={data.reversals} />
          {data.sections.map((s) => (
            <List key={s.name} title={s.name} items={s.items} icon={<FlagIcon />} note={data.typeName ?? undefined} />
          ))}
          <List title="Open questions" items={data.questions} />
          <Maybe meeting={meeting} data={data} onCite={onCite} />
          {dismissed > 0 && (
            <p className="muted small">
              {dismissed} dismissed after the meeting.{" "}
              <button className="link small" onClick={() => setShowDismissed((v) => !v)}>
                {showDismissed ? "Hide them" : "Show them"}
              </button>
            </p>
          )}
          {data.skipped.length > 0 && <p className="muted small">Not checked this time, the decision model didn't answer: {data.skipped.join("; ")}.</p>}
        </>
      )}
    </section>
  );
}

/**
 * From the meeting's calendar event: its title, when the meeting has another one (one without a title took the
 * event's by itself), and the project of earlier meetings of the same series or title, while it has none. Use fills
 * the Details, as Suggested filing does; you save.
 */
function CalendarFiling({
  meeting,
  kept,
  form,
  meetings,
  projects,
  onFiling,
}: {
  meeting: Meeting;
  kept: Kept;
  form: Form;
  meetings: Meeting[];
  projects: Project[];
  onFiling: (title: string | null, project: string | null) => void;
}) {
  const all = useKeptMeetings();
  const event = meetingTitle(kept.event);
  const title = event && !kept.filled && form.title.trim().toLowerCase() !== event.toLowerCase() ? event : null;
  const key =
    meeting.projectKey || form.project ? null : suggestProject(kept.event, meeting.sha256, meetings, all, new Set(projects.filter((p) => !p.archived).map((p) => p.key)));
  const project = key ? (projects.find((p) => p.key === key) ?? null) : null;
  if (!title && !project) return null;
  return (
    <p className="filing calendar-filing">
      <span className="muted small">From your calendar: </span>
      {title && <>“{title}”</>}
      {title && project && <span className="muted"> in </span>}
      {project && <strong>{project.name}</strong>}{" "}
      <button className="link small" onClick={() => onFiling(title, project?.key ?? null)}>
        Use
      </button>
      <span className="muted small"> (then Save)</span>
    </p>
  );
}

/** The summary's title and the project it probably belongs in, offered while the meeting has neither of yours. */
function Filing({ meeting, data, onFiling }: { meeting: Meeting; data: SummaryResult; onFiling: (title: string | null, project: string | null) => void }) {
  const title = !meeting.title && data.suggestedTitle ? data.suggestedTitle : null;
  const project = !meeting.projectKey && data.suggestedProject ? data.suggestedProject : null;
  if (!title && !project) return null;
  return (
    <p className="filing">
      <span className="muted small">Suggested: </span>
      {title && <>“{title}”</>}
      {title && project && <span className="muted"> in </span>}
      {project && <strong>{project.name}</strong>}{" "}
      <button className="link small" onClick={() => onFiling(title, project?.key ?? null)}>
        Use
      </button>
      <span className="muted small"> (then Save)</span>
    </p>
  );
}

type Decision = { text: string; at: number | null; maybe: boolean };

/** The decisions with where they were made; a summary from before citations has only their text. */
function decisionsOf(data: SummaryResult): Decision[] {
  return data.decisionNotes.length === data.decisions.length
    ? data.decisionNotes.map((d) => ({ text: d.text, at: d.at ?? null, maybe: d.maybe }))
    : data.decisions.map((text) => ({ text, at: null, maybe: false }));
}

/** Where in the transcript an item comes from: a time that shows the transcript there. */
function Cite({ at, onCite }: { at: number | null | undefined; onCite: (t: number) => void }) {
  if (at == null) return null;
  return (
    <button className="link cite" title="Show where this was said in the transcript" onClick={() => onCite(at)}>
      {clock(at)}
    </button>
  );
}

/** A heading for one of the notes' lists, with an action beside it. */
function ListHead({ title, note, children }: { title: string; note?: string; children?: ReactNode }) {
  return (
    <div className="list-head">
      <h3>{title}</h3>
      {note && <span className="muted small list-note">· {note}</span>}
      <span className="list-head-end">{children}</span>
    </div>
  );
}

function Decisions({
  items,
  onCite,
  title = "Decisions",
  file,
}: {
  items: Decision[];
  onCite: (t: number) => void;
  title?: string;
  /** With it, each can be filed out (a comment, a decision on an issue). */
  file?: (kind: WorkKind, text: string) => ReactNode;
}) {
  if (items.length === 0) return null;
  return (
    <div className="notes-list">
      <ListHead title={title} />
      <ul className="rows">
        {items.map((d, i) => (
          <li key={i} className="row">
            <span className="row-icon">
              <DecisionIcon />
            </span>
            <span className="row-text">{d.text}</span>
            <span className="row-end">
              {file?.("decision", d.text)}
              <Cite at={d.at} onCite={onCite} />
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

type Action = SummaryResult["actionItems"][number];

function Actions({
  meeting,
  items,
  done,
  onTick,
  onCite,
  onStatus,
  head,
  title = "Action items",
  file,
}: {
  meeting: Meeting;
  items: readonly Action[];
  /** With it, each can be filed out (a new issue, a comment…). */
  file?: (kind: WorkKind, text: string) => ReactNode;
  done?: ReadonlySet<string>;
  /** Ticks an item done (here and in Obsidian). */
  onTick?: (task: string, done: boolean) => Promise<void>;
  onCite: (t: number) => void;
  /** With it, each item can be sent to the chosen task app. */
  onStatus?: (text: string) => void;
  head?: ReactNode;
  title?: string;
}) {
  if (items.length === 0) return null;
  return (
    <div className="notes-list">
      <ListHead title={title}>{head}</ListHead>
      <ul className="rows actions">
        {items.map((a, i) => {
          const isDone = done?.has(a.task.toLowerCase()) ?? false;
          return (
            <li key={i} className={`row${isDone ? " done" : ""}`}>
              {onTick ? (
                <button className="row-icon tick" role="checkbox" aria-checked={isDone} aria-label={isDone ? "Mark not done" : "Mark done"} onClick={() => void onTick(a.task, !isDone)}>
                  {isDone ? <BoxDoneIcon /> : <BoxIcon />}
                </button>
              ) : (
                <span className="row-icon">
                  <BoxIcon />
                </span>
              )}
              <span className="row-text">
                <span className="owner" style={{ color: `hsl(${hue(a.owner)} 60% var(--speaker-l))` }}>
                  {speakerName(meeting, a.owner)}
                </span>
                : {a.task}
              </span>
              <span className="row-end">
                {a.maybe && <MaybeTag />}
                {onStatus && !isDone && <SendTasks tasks={() => [taskOf(meeting, a.owner, a.task)]} onStatus={onStatus} className="link small send-task" />}
                {file?.("action", a.task)}
                <Cite at={a.at} onCite={onCite} />
              </span>
            </li>
          );
        })}
      </ul>
    </div>
  );
}

function MaybeTag() {
  return (
    <span className="pill busy maybe-tag" title="The summary has this, but the transcript it cites doesn't clearly say so">
      maybe
    </span>
  );
}

/** What the decision model could not find in the transcript the summary cited. Kept, because it can miss a paraphrase. */
function Maybe({ meeting, data, onCite }: { meeting: Meeting; data: SummaryResult; onCite: (t: number) => void }) {
  const decisions = decisionsOf(data).filter((d) => d.maybe);
  const actions = data.actionItems.filter((a) => a.maybe);
  if (decisions.length === 0 && actions.length === 0) return null;
  return (
    <div className="maybe">
      <p className="muted small">Maybe: the summary has these, but the transcript it cites doesn't clearly say so.</p>
      <Decisions items={decisions} onCite={onCite} title="Decisions (maybe)" />
      <Actions meeting={meeting} items={actions} onCite={onCite} title="Action items (maybe)" />
    </div>
  );
}

const statusText: Record<string, string> = { Done: "Done", Progressed: "Progressed", Blocked: "Blocked" };
const statusTone: Record<string, string> = { Done: "ok", Progressed: "busy", Blocked: "bad" };

/** Open action items of the project's earlier meetings that this one talked about. */
function FollowUps({ items }: { items: SummaryResult["followUps"] }) {
  if (items.length === 0) return null;
  return (
    <div className="notes-list">
      <ListHead title="Since last time" />
      <ul className="rows follow-ups">
        {items.map((f, i) => (
          <li key={i} className={`row${f.status === "Done" ? " done" : ""}`}>
            <span className="row-icon">{f.status === "Done" ? <BoxDoneIcon /> : f.status === "Blocked" ? <BlockedIcon /> : <BoxHalfIcon />}</span>
            <span className="row-text">
              <strong>{f.owner}</strong>: {f.task}
              <span className="muted small">
                {" "}
                · from {f.fromTitle}, {new Date(f.fromDate).toLocaleDateString()}
                {f.closed && " · ticked there"}
              </span>
            </span>
            <span className="row-end">
              <span className={`pill ${statusTone[f.status] ?? ""} status ${f.status.toLowerCase()}`}>{statusText[f.status] ?? f.status}</span>
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** Decisions here that change ones the project made earlier. */
function Reversals({ items }: { items: SummaryResult["reversals"] }) {
  if (items.length === 0) return null;
  return (
    <div className="notes-list">
      <ListHead title="Changes earlier decisions" />
      <ul className="rows reversals">
        {items.map((r, i) => (
          <li key={i} className="row">
            <span className="row-icon">
              <BackIcon />
            </span>
            <span className="row-text">
              {r.decision}
              <span className="muted small">
                {" "}
                · was “{r.earlier}” ({r.earlierTitle}, {new Date(r.earlierDate).toLocaleDateString()})
              </span>
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

function List({ title, items, icon, note }: { title: string; items: readonly string[]; icon?: ReactNode; note?: string }) {
  if (items.length === 0) return null;
  return (
    <div className="notes-list">
      <ListHead title={title} note={note} />
      <ul className="rows">
        {items.map((d, i) => (
          <li key={i} className="row">
            <span className="row-icon">{icon ?? <span className="bullet" />}</span>
            <span className="row-text">{d}</span>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** A recording made before the speech tools were downloaded: it is transcribed on its own once they are. */
function WaitingForTools() {
  return (
    <p className="muted">
      Waiting for the speech tools: transcription starts on its own once they're downloaded.{" "}
      {inApp() ? (
        <button className="link" onClick={() => askApp("settings.models")}>
          {speechToolsHelp(true)}
        </button>
      ) : (
        speechToolsHelp(false)
      )}
    </p>
  );
}
