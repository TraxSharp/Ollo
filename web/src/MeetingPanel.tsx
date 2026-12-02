import { reviewEntries, useReviewedVersion, withoutDismissed } from "./Review";
import { Working, WorkingLine } from "./Working";
import { Fragment, useEffect, useMemo, useRef, useState, type RefObject } from "react";
import {
  archiveMeeting,
  createProject,
  discardMeeting,
  editMeeting,
  nameSpeakers,
  saveMarks,
  retryMeeting,
  setMeetingType,
  summarizeMeeting,
  summary as readSummary,
  transcript as readTranscript,
  type SummaryResult,
  type TranscriptResult,
} from "./trax/index.g";
import { Linkify, Markdown } from "./markdown";
import { PanelResizer } from "./PanelResizer";
import { useMeetingAudio } from "./audio";
import { FixWordForm, useCorrectionsVersion } from "./Corrections";
import { keyHint } from "./shortcuts";
import { askApp, inApp } from "./key";
import { actionsHtml, actionsMarkdown, copyRich, meetingWhen, summaryHtml, summaryMarkdown } from "./copy";
import { ExportMenu, FollowUpButton, SendTasks, taskOf } from "./Export";
import { useKeptMeetings, useMeetingEvent } from "./calendar/hooks";
import { forgetMeetingEvent } from "./calendar/app";
import { attendeeNames, meetingTitle, suggestProject, type Kept } from "./calendar/event";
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
import { LOCAL_ONLY_WAITING, waitsForLocal, writtenBy, type ModelRow } from "./cloud";

type Props = {
  meeting: Meeting;
  /** Every meeting, for the project a calendar event suggests. */
  meetings: Meeting[];
  projects: Project[];
  onClose: () => void;
  onChanged: () => Promise<void>;
  onResize: (px: number) => void;
  /** Seconds into the meeting to show in the transcript (a search hit); null for none. */
  focusAt: number | null;
  /** Whether the app keeps recordings, so this one may be played. */
  keepAudio: boolean;
  /** Opens the previous (-1) or next (1) meeting in the list on the left. */
  onStep: (by: 1 | -1) => void;
  canStep: { prev: boolean; next: boolean };
  /** Opens the review of its questions, decisions and action items. */
  onReview: () => void;
  /** The models in use (timeline.models): whether a cloud model is on, and a local one connected. */
  models?: readonly ModelRow[];
};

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

export function MeetingPanel({ meeting, meetings, projects, onClose, onChanged, onResize, focusAt, keepAudio, onStep, canStep, onReview, models = [] }: Props) {
  const player = useRef<HTMLAudioElement | null>(null);
  const [playingAt, setPlayingAt] = useState<number | null>(null);
  // A citation in the summary that was clicked: the transcript scrolls there. Nudged by a hair each click, so clicking
  // the same one again scrolls again.
  const [cited, setCited] = useState<number | null>(null);
  const seek = (t: number) => {
    const audio = player.current;
    if (!audio) return false;
    audio.currentTime = t;
    void audio.play();
    return true;
  };
  const saved = useMemo(() => formOf(meeting), [meeting]);
  const [form, setForm] = useState<Form>(saved);
  const [base, setBase] = useState<Form>(saved);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const [note, setNote] = useState<string | null>(null);
  /** What an export, email draft or task app did, shown beside the buttons for a few seconds. */
  const [said, setSaid] = useState<string | null>(null);
  const say = (text: string) => {
    setSaid(text);
    window.setTimeout(() => setSaid((s) => (s === text ? null : s)), 6000);
  };
  const dirty = !same(form, base);
  const kept = useMeetingEvent(meeting.sha256);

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

  return (
    <aside className="panel" aria-label={title(meeting)}>
      <PanelResizer onResize={onResize} />
      {/* Printed instead of the form above the summary (styles.css, @media print). */}
      <header className="print-head">
        <h1>{title(meeting)}</h1>
        <p>
          {[meetingWhen(meeting), projects.find((p) => p.key === meeting.projectKey)?.name, duration(meeting.audioSeconds)].filter(Boolean).join(" · ")}
        </p>
        {meeting.tags.length > 0 && <p>{meeting.tags.map((t) => `#${t}`).join(" ")}</p>}
        {meeting.notes?.trim() && (
          <>
            <h2>My notes</h2>
            <p className="print-notes">{meeting.notes.trim()}</p>
          </>
        )}
      </header>
      <div className="panel-head">
        <span className={`chip ${state.tone}`}>
                    {state.tone === "busy" && <Working size={11} />}
                    {state.text}
                  </span>
        <span className="muted small">
          {[duration(meeting.audioSeconds), meeting.speakers ? `${meeting.speakers} speakers` : null, meeting.fileName]
            .filter(Boolean)
            .join(" · ")}
        </span>
        <span className="panel-nav">
          <button className="icon" aria-label="Previous meeting" title={`Previous meeting (K)`} disabled={!canStep.prev} onClick={() => onStep(-1)}>
            ‹
          </button>
          <button className="icon" aria-label="Next meeting" title={`Next meeting (J)`} disabled={!canStep.next} onClick={() => onStep(1)}>
            ›
          </button>
          <button className="icon close" aria-label="Close" title={`Close${keyHint("escape")}`} onClick={onClose}>
            ×
          </button>
        </span>
      </div>

      <form
        className="panel-form"
        onSubmit={(e) => {
          e.preventDefault();
          if (dirty && !busy) void save();
        }}
      >
        <input
          className="title-input"
          value={form.title}
          maxLength={120}
          placeholder={title(meeting)}
          onChange={(e) => setForm({ ...form, title: e.target.value })}
          aria-label="Title"
        />

        <div className="fields">
          <label>
            <span>When</span>
            <input type="datetime-local" value={form.at} onChange={(e) => setForm({ ...form, at: e.target.value })} />
          </label>
          <label>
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
          <label>
            <span>Type</span>
            <TypeSelect
              value={meeting.meetingType ?? ""}
              disabled={busy}
              types={projectType || meeting.meetingType === GENERAL ? types : types.filter((t) => t.key !== GENERAL)}
              unset={projectType ? `As its project: ${typeName(projectType, types)}` : "General"}
              onChange={(type) => void run(() => setMeetingType({ sha256: meeting.sha256, type: type || null }), "Type saved")}
            />
          </label>
        </div>

        <label className="block">
          <span>Tags</span>
          <TagInput tags={form.tags} onChange={(tags) => setForm({ ...form, tags })} />
        </label>

        <label className="block">
          <span>Notes</span>
          <textarea
            rows={4}
            value={form.notes}
            maxLength={20000}
            placeholder="Your own notes"
            onChange={(e) => setForm({ ...form, notes: e.target.value })}
          />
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

      {kept && (
        <CalendarFiling
          meeting={meeting}
          kept={kept}
          form={form}
          meetings={meetings}
          projects={active}
          onFiling={(title, project) => setForm((f) => ({ ...f, title: title ?? f.title, project: project ?? f.project }))}
        />
      )}

      <div className="panel-actions">
        {canRetry && (
          <button disabled={busy} onClick={() => void run(() => retryMeeting({ sha256: meeting.sha256 }), "Transcribing again")}>
            Retry transcription
          </button>
        )}
        {canSummarize && (
          <button disabled={busy} onClick={() => void run(() => summarizeMeeting({ sha256: meeting.sha256 }), "Summarizing")}>
            {meeting.state === "Summarized" ? "Summarize again" : "Summarize now"}
          </button>
        )}
        <button
          disabled={busy}
          onClick={() =>
            void run(
              () => archiveMeeting({ sha256: meeting.sha256, archived: !meeting.archived }),
              meeting.archived ? "Restored" : "Archived",
            )
          }
        >
          {meeting.archived ? "Restore" : "Archive"}
        </button>
        {canDiscard && (
          <button
            className="danger"
            disabled={busy}
            onClick={() => {
              if (window.confirm(`Discard “${title(meeting)}”? It leaves the timeline for good.`))
                void run(() => discardMeeting({ sha256: meeting.sha256 })).then((ok) => {
                  if (!ok) return;
                  forgetMeetingEvent(meeting.sha256);
                  onClose();
                });
            }}
          >
            Discard
          </button>
        )}
        <span className="panel-actions-out">
          <FollowUpButton meeting={meeting} onStatus={say} />
          <ExportMenu meeting={meeting} onStatus={say} />
        </span>
        {said && (
          <p className="muted small panel-said" role="status">
            {said}
          </p>
        )}
      </div>

      <Summary
        meeting={meeting}
        waitsForLocal={waitsForLocal(projects.find((p) => p.key === meeting.projectKey)?.keepLocal ?? false, models)}
        onStatus={say}
        types={types}
        effective={effective}
        busy={busy}
        onSummarize={() => void run(() => summarizeMeeting({ sha256: meeting.sha256 }), "Summarizing")}
        onReview={onReview}
        onCite={(t) => setCited((c) => (c === t ? t + 1e-6 : t))}
        onFiling={(title, project) => setForm((f) => ({ ...f, title: title ?? f.title, project: project ?? f.project }))}
      />
      {keepAudio && hasTranscript(meeting.state) && <Player meeting={meeting} player={player} onTime={setPlayingAt} />}
      <Transcript
        meeting={meeting}
        focusAt={cited ?? focusAt}
        playingAt={playingAt}
        onSeek={seek}
        onChanged={onChanged}
        attendees={attendeeNames(kept?.event ?? null)}
      />
    </aside>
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
        placeholder={tags.length ? "" : "Add tags, Enter or comma between"}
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

type Paragraph = { speaker: string; start: number; end: number; text: string };

function Transcript({
  meeting,
  focusAt,
  playingAt,
  onSeek,
  onChanged,
  attendees,
}: {
  meeting: Meeting;
  focusAt: number | null;
  playingAt: number | null;
  onSeek: (t: number) => boolean;
  onChanged: () => Promise<void>;
  /** The people of the meeting's calendar event, offered as names. */
  attendees: string[];
}) {
  const [data, setData] = useState<TranscriptResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [naming, setNaming] = useState(false);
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
    (marksAfter.get(i) ?? []).map((m, k) => (
      <MarkNote key={`m${i}-${k}`} mark={m} onRemove={() => void saveAll(meeting.marks.filter((x) => x !== m))} />
    ));

  const at = (t: number | null) => (t == null ? -1 : paragraphs.findIndex((p) => t >= p.start - 0.5 && t < p.end + 0.5));
  const markedIndex = at(marked);
  const playingIndex = at(playingAt);

  // Opened at a time (a search hit, a shortcut): scroll the paragraph there into view.
  useEffect(() => setMarked(focusAt), [focusAt]);
  useEffect(() => {
    if (markedIndex < 0) return;
    list.current?.querySelector(`[data-p="${markedIndex}"]`)?.scrollIntoView({ block: "center", behavior: "smooth" });
  }, [markedIndex]);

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
            <button className="link small" onClick={() => setNaming((n) => !n)}>
              {naming ? "Close" : "Name speakers"}
            </button>
          </span>
        )}
      </div>
      {fixing !== null && <FixWordForm initial={fixing} onDone={() => setFixing(null)} />}
      {naming && (
        <SpeakerNames
          meeting={meeting}
          labels={labels}
          attendees={attendees}
          onDone={() => {
            setNaming(false);
            void onChanged();
          }}
        />
      )}
      {!ready &&
        (meeting.state === "WaitingForTools" ? (
          <WaitingForTools />
        ) : meeting.state === "Transcribing" || meeting.state === "Announced" ? (
          <WorkingLine>Transcribing… a 30-minute meeting takes about 3–4 minutes. Recorded {when(meeting).toLocaleString()}.</WorkingLine>
        ) : (
          <p className="muted">No transcript. Retry the transcription above.</p>
        ))}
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
function SpeakerNames({ meeting, labels, attendees, onDone }: { meeting: Meeting; labels: string[]; attendees: string[]; onDone: () => void }) {
  const choices = `speaker-choices-${meeting.sha256.slice(0, 12)}`;
  const [names, setNames] = useState<Record<string, string>>(() =>
    Object.fromEntries(labels.map((l) => [l, meeting.speakerNames.find((n) => n.label === l)?.name ?? ""])),
  );
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const save = async () => {
    setBusy(true);
    setProblem(null);
    try {
      const p = (
        await nameSpeakers({ sha256: meeting.sha256, names: Object.entries(names).map(([label, name]) => ({ label, name })) })
      )?.output?.problem;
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
          <input
            maxLength={60}
            placeholder={l}
            list={attendees.length ? choices : undefined}
            value={names[l] ?? ""}
            onChange={(e) => setNames({ ...names, [l]: e.target.value })}
          />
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
  waitsForLocal: localOnly,
  types,
  effective,
  busy,
  onSummarize,
  onCite,
  onFiling,
  onReview,
  onStatus,
}: {
  meeting: Meeting;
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
  /** Fills the form above with a suggested title and project; you save it as any other change. */
  onFiling: (title: string | null, project: string | null) => void;
}) {
  const [all, setData] = useState<SummaryResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [copied, setCopied] = useState<string | null>(null);
  const [showDismissed, setShowDismissed] = useState(false);
  const corrected = useCorrectionsVersion();
  const reviewed = useReviewedVersion();
  // What you dismissed after the meeting is left out, unless you ask to see it.
  const data = all?.ready && !showDismissed ? withoutDismissed(all) : all;
  const entries = all?.ready ? reviewEntries(all) : [];
  const toReview = entries.filter((e) => e.keep === null).length;
  const dismissed = entries.filter((e) => e.keep === false).length;
  const ready = meeting.state === "Summarized";

  // Read again whenever the meeting moves (a new summary replaces the old one).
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

  // Rich text for documents and chat apps, with the Markdown as its plain text.
  const copy = async (what: string, html: string, text: string) => {
    setCopied((await copyRich(html, text)) ? `Copied ${what}` : "The browser didn't allow copying");
    window.setTimeout(() => setCopied(null), 2500);
  };
  const done = new Set(meeting.done.map((d) => d.toLowerCase()));

  if (!hasTranscript(meeting.state)) return null;
  return (
    <section className="summary" aria-label="Summary">
      <div className="section-head">
        <h2>Summary</h2>
        {ready && data?.ready && (
          <span className="copy-actions">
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
              <button
                className="link small"
                onClick={() => void copy("the action items", actionsHtml(meeting, data, done), actionsMarkdown(meeting, data, done))}
              >
                Copy action items
              </button>
            )}
            {data.actionItems.some((a) => !done.has(a.task.toLowerCase())) && (
              <SendTasks
                tasks={() => data.actionItems.filter((a) => !done.has(a.task.toLowerCase())).map((a) => taskOf(meeting, a.owner, a.task))}
                label={(app) => `Send open items to ${app}`}
                onStatus={onStatus}
              />
            )}
          </span>
        )}
      </div>
      {meeting.state === "Summarizing" && <WorkingLine>Summarizing… usually under a minute.</WorkingLine>}
      {meeting.state === "Transcribed" &&
        (localOnly ? (
          <p className="local-only-waiting" role="status">
            {LOCAL_ONLY_WAITING}. This project keeps its meetings off the cloud model, so the summary waits for your own model server.
          </p>
        ) : (
          <p className="muted">Waiting for the model. It starts on its own once the model server answers.</p>
        ))}
      {meeting.state === "SummarizeFailed" && <p className="problem">The summary failed. Try Summarize now above.</p>}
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
          {data.summary && <Markdown text={data.summary} />}
          {data.sections.map((s) => (
            <List key={s.name} title={s.name} items={s.items} />
          ))}
          <Decisions items={decisionsOf(data).filter((d) => !d.maybe)} onCite={onCite} />
          <Actions meeting={meeting} items={data.actionItems.filter((a) => !a.maybe)} onCite={onCite} onStatus={onStatus} />
          <List title="Open questions" items={data.questions} />
          <FollowUps items={data.followUps} />
          <Reversals items={data.reversals} />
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
          <p className="muted small summary-made">
            {writtenBy(data.model, data.where, data.provider)}
            {data.madeAt && ` · ${new Date(data.madeAt).toLocaleString()}`}
          </p>
        </>
      )}
    </section>
  );
}

/**
 * From the meeting's calendar event: its title, when the meeting has another one (one without a title took the
 * event's by itself), and the project of earlier meetings of the same series or title, while it has none. Use fills
 * the form, as Suggested filing does; you save.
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
    meeting.projectKey || form.project
      ? null
      : suggestProject(kept.event, meeting.sha256, meetings, all, new Set(projects.filter((p) => !p.archived).map((p) => p.key)));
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

/** Where in the transcript an item comes from: a time that scrolls the transcript there. */
function Cite({ at, onCite }: { at: number | null | undefined; onCite: (t: number) => void }) {
  if (at == null) return null;
  return (
    <button className="link cite" title="Show where this was said in the transcript" onClick={() => onCite(at)}>
      {clock(at)}
    </button>
  );
}

function Decisions({ items, onCite, title = "Decisions" }: { items: Decision[]; onCite: (t: number) => void; title?: string }) {
  if (items.length === 0) return null;
  return (
    <>
      <h3>{title}</h3>
      <ul>
        {items.map((d, i) => (
          <li key={i}>
            {d.text} <Cite at={d.at} onCite={onCite} />
          </li>
        ))}
      </ul>
    </>
  );
}

type Action = SummaryResult["actionItems"][number];

function Actions({
  meeting,
  items,
  onCite,
  onStatus,
  title = "Action items",
}: {
  meeting: Meeting;
  items: readonly Action[];
  onCite: (t: number) => void;
  /** With it, each item can be sent to the chosen task app. */
  onStatus?: (text: string) => void;
  title?: string;
}) {
  if (items.length === 0) return null;
  return (
    <>
      <h3>{title}</h3>
      <ul className="actions">
        {items.map((a, i) => (
          <li key={i}>
            <span className="owner" style={{ color: `hsl(${hue(a.owner)} 60% var(--speaker-l))` }}>
              {speakerName(meeting, a.owner)}
            </span>{" "}
            {a.task} <Cite at={a.at} onCite={onCite} />
            {onStatus && <SendTasks tasks={() => [taskOf(meeting, a.owner, a.task)]} onStatus={onStatus} className="link small send-task" />}
          </li>
        ))}
      </ul>
    </>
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

const statusText: Record<string, string> = { Done: "done", Progressed: "in progress", Blocked: "blocked" };

/** Open action items of the project's earlier meetings that this one talked about. */
function FollowUps({ items }: { items: SummaryResult["followUps"] }) {
  if (items.length === 0) return null;
  return (
    <>
      <h3>Since last time</h3>
      <ul className="follow-ups">
        {items.map((f, i) => (
          <li key={i}>
            <span className={`status ${f.status.toLowerCase()}`}>{statusText[f.status] ?? f.status}</span> <strong>{f.owner}</strong>: {f.task}
            <span className="muted small">
              {" "}
              · from {f.fromTitle}, {new Date(f.fromDate).toLocaleDateString()}
              {f.closed && " · ticked there"}
            </span>
          </li>
        ))}
      </ul>
    </>
  );
}

/** Decisions here that change ones the project made earlier. */
function Reversals({ items }: { items: SummaryResult["reversals"] }) {
  if (items.length === 0) return null;
  return (
    <>
      <h3>Changes earlier decisions</h3>
      <ul className="reversals">
        {items.map((r, i) => (
          <li key={i}>
            {r.decision}
            <span className="muted small">
              {" "}
              · was “{r.earlier}” ({r.earlierTitle}, {new Date(r.earlierDate).toLocaleDateString()})
            </span>
          </li>
        ))}
      </ul>
    </>
  );
}

function List({ title, items }: { title: string; items: readonly string[] }) {
  if (items.length === 0) return null;
  return (
    <>
      <h3>{title}</h3>
      <ul>
        {items.map((d, i) => (
          <li key={i}>{d}</li>
        ))}
      </ul>
    </>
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
