import { useEffect, useMemo, useState } from "react";
import {
  archiveMeeting,
  createProject,
  discardMeeting,
  editMeeting,
  retryMeeting,
  summarizeMeeting,
  summary as readSummary,
  transcript as readTranscript,
  type SummaryResult,
  type TranscriptResult,
} from "./trax/index.g";
import { Markdown } from "./markdown";
import { PanelResizer } from "./PanelResizer";
import {
  clock,
  duration,
  fromLocalInput,
  hasTranscript,
  hue,
  problemText,
  stateLabel,
  title,
  toLocalInput,
  when,
  type Meeting,
  type Project,
} from "./format";

type Props = {
  meeting: Meeting;
  projects: Project[];
  onClose: () => void;
  onChanged: () => Promise<void>;
  onResize: (px: number) => void;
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

export function MeetingPanel({ meeting, projects, onClose, onChanged, onResize }: Props) {
  const saved = useMemo(() => formOf(meeting), [meeting]);
  const [form, setForm] = useState<Form>(saved);
  const [base, setBase] = useState<Form>(saved);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const [note, setNote] = useState<string | null>(null);
  const dirty = !same(form, base);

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

  return (
    <aside className="panel" aria-label={title(meeting)}>
      <PanelResizer onResize={onResize} />
      <div className="panel-head">
        <span className={`chip ${state.tone}`}>{state.text}</span>
        <span className="muted small">
          {[duration(meeting.audioSeconds), meeting.speakers ? `${meeting.speakers} speakers` : null, meeting.fileName]
            .filter(Boolean)
            .join(" · ")}
        </span>
        <button className="icon close" aria-label="Close" onClick={onClose}>
          ×
        </button>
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
                void run(() => discardMeeting({ sha256: meeting.sha256 })).then((ok) => ok && onClose());
            }}
          >
            Discard
          </button>
        )}
      </div>

      <Summary meeting={meeting} />
      <Transcript meeting={meeting} />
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

function Transcript({ meeting }: { meeting: Meeting }) {
  const [data, setData] = useState<TranscriptResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const ready = hasTranscript(meeting.state);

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
  }, [meeting.sha256, ready]);

  // Consecutive lines from one speaker read as one paragraph.
  const paragraphs = useMemo(() => {
    const out: { speaker: string; start: number; text: string }[] = [];
    for (const l of data?.lines ?? []) {
      if (!l.text.trim()) continue;
      const last = out[out.length - 1];
      if (last && last.speaker === l.speaker) last.text += " " + l.text.trim();
      else out.push({ speaker: l.speaker, start: l.start, text: l.text.trim() });
    }
    return out;
  }, [data]);

  return (
    <section className="transcript" aria-label="Transcript">
      <h2>Transcript</h2>
      {!ready && (
        <p className="muted">
          {meeting.state === "Transcribing" || meeting.state === "Announced"
            ? `Transcribing… a 30-minute meeting takes about 3–4 minutes. Recorded ${when(meeting).toLocaleString()}.`
            : "No transcript. Retry the transcription above."}
        </p>
      )}
      {error && <p className="problem">{error}</p>}
      {ready && data && paragraphs.length === 0 && <p className="muted">No speech was found in this recording.</p>}
      {paragraphs.map((p, i) => (
        <p key={i} className="line">
          <span className="speaker" style={{ color: `hsl(${hue(p.speaker)} 60% var(--speaker-l))` }}>
            {p.speaker}
          </span>
          <span className="at">{clock(p.start)}</span>
          <span className="text">{p.text}</span>
        </p>
      ))}
    </section>
  );
}

function Summary({ meeting }: { meeting: Meeting }) {
  const [data, setData] = useState<SummaryResult | null>(null);
  const [error, setError] = useState<string | null>(null);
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
  }, [meeting.sha256, meeting.updatedAt, ready]);

  if (!hasTranscript(meeting.state)) return null;
  return (
    <section className="summary" aria-label="Summary">
      <h2>Summary</h2>
      {meeting.state === "Summarizing" && <p className="muted">Summarizing with the local model… usually under a minute.</p>}
      {meeting.state === "Transcribed" && (
        <p className="muted">Waiting for the model. It starts on its own once the model server answers.</p>
      )}
      {meeting.state === "SummarizeFailed" && <p className="problem">The summary failed. Try Summarize now above.</p>}
      {error && <p className="problem">{error}</p>}
      {ready && data?.ready && (
        <>
          {data.gist && <p className="gist">{data.gist}</p>}
          {data.summary && <Markdown text={data.summary} />}
          <List title="Decisions" items={data.decisions} />
          {data.actionItems.length > 0 && (
            <>
              <h3>Action items</h3>
              <ul className="actions">
                {data.actionItems.map((a, i) => (
                  <li key={i}>
                    <span className="owner" style={{ color: `hsl(${hue(a.owner)} 60% var(--speaker-l))` }}>
                      {a.owner}
                    </span>{" "}
                    {a.task}
                  </li>
                ))}
              </ul>
            </>
          )}
          <List title="Open questions" items={data.questions} />
          <p className="muted small">
            {data.model}
            {data.madeAt && ` · ${new Date(data.madeAt).toLocaleString()}`}
          </p>
        </>
      )}
    </section>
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
