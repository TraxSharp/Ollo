import { useEffect, useRef, useState } from "react";
import { brief, type BriefResult, type TimelineResult } from "../trax/index.g";
import { useCalendarNow, useKeptMeetings } from "../calendar/hooks";
import { attendeeNames, suggestProject } from "../calendar/event";
import type { Meeting } from "../format";
import type { LiveFlag, LiveLink } from "./live";
import { RecordingControls } from "./RecorderBar";
import type { Recorder } from "./useRecorder";
import { TypeSelect, useMeetingTypes } from "../MeetingTypes";
import { GENERAL, typeName } from "../meetingTypes";
import { AgendaView } from "./AgendaView";
import { setAgenda } from "./agendaApi";
import { LOCAL_ONLY_WAITING, waitsForLocal, type ModelRow } from "../cloud";
import type { AgendaSettings } from "./agenda";

const flagLabel: Record<LiveFlag["kind"], string> = { decision: "Decision", action: "Action item", question: "Open question" };

interface Props {
  link: LiveLink;
  recording: boolean;
  onDismiss: () => void;
  /** The recording: its controls sit at the top of this panel, and flags are noted on it. */
  recorder: Recorder;
  projects: TimelineResult["projects"];
  /** Every meeting, for the project the calendar's event suggests. */
  meetings: Meeting[];
  /** The project being looked at when Record was pressed, for the brief. */
  project: string | null;
  /** The models in use: with a cloud model on, a Keep-local recording's live checks wait for a local one. */
  models?: readonly ModelRow[];
}

/**
 * The words of the call as they are said: yours and the call's, a second or two behind. Above them, the project's open
 * items and recent decisions, a short "so far" every few minutes, and the moments the decision model flagged: the ones
 * it is sure of are noted on the recording at once, the rest are offered.
 */
export function LivePanel({ link, recording, onDismiss, recorder, projects, meetings, project, models = [] }: Props) {
  const list = useRef<HTMLOListElement>(null);
  const pinned = useRef(true);
  const noted = useRef(new Set<number>());
  const [dismissed, setDismissed] = useState(new Set<number>());

  const note = (f: LiveFlag) => {
    noted.current.add(f.index);
    recorder.addMark(f.at, `${flagLabel[f.kind]}: ${f.text}`);
  };

  // A strong flag is noted once, while recording (a note after Stop would have nowhere to go).
  useEffect(() => {
    if (!recording) return;
    for (const f of link.flags) if (f.strong && !noted.current.has(f.index)) note(f);
  }, [link.flags.length, recording]);
  const offered = link.flags.filter((f) => !f.strong && !noted.current.has(f.index) && !dismissed.has(f.index));

  // Follows the newest line unless you have scrolled up to read.
  useEffect(() => {
    const el = list.current;
    if (el && pinned.current) el.scrollTop = el.scrollHeight;
  }, [link.lines.length]);

  const status =
    link.state === "Opening"
      ? "Connecting…"
      : link.state === "Streaming"
        ? "Live"
        : link.state === "Closing"
          ? "Finishing the last words…"
          : link.state === "Lost"
            ? (link.reason ?? "Live text stopped.")
            : "Ended. The full transcript, with each speaker, comes once it's uploaded.";

  return (
    <section className="live" aria-label="Live transcript">
      <header className="live-head">
        <h2>
          {link.state === "Streaming" && <span className="live-dot" aria-hidden />}
          Live transcript
        </h2>
        <span className={`live-status${link.state === "Lost" ? " bad" : ""}`}>{status}</span>
        {!recording && (
          <button className="icon" aria-label="Close the live transcript" onClick={onDismiss}>
            ×
          </button>
        )}
      </header>
      {recording && recorder.live && <RecordingControls recorder={recorder} live={recorder.live} />}
      <Brief
        projects={projects}
        meetings={meetings}
        models={models}
        initial={project}
        recording={recording}
        onType={recording ? recorder.setType : null}
        onContext={recording && link.state === "Streaming" ? (settings) => void setAgenda(link.id, settings).then((a) => a && link.takeAgenda(a)).catch(() => undefined) : null}
      />
      {link.gist && (
        <p className="live-gist">
          <span className="muted small">So far: </span>
          {link.gist}
        </p>
      )}
      {(offered.length > 0 || link.flags.some((f) => f.strong)) && (
        <ul className="live-flags">
          {link.flags
            .filter((f) => f.strong)
            .map((f) => (
              <li key={f.index} className="noted">
                <span className="live-time">{clock(f.at)}</span> <strong>{flagLabel[f.kind]}</strong> <span className="muted small">noted</span> {f.text}
              </li>
            ))}
          {offered.map((f) => (
            <li key={f.index}>
              <span className="live-time">{clock(f.at)}</span> <strong>{flagLabel[f.kind]}?</strong> {f.text}{" "}
              {recording && (
                <button className="link small" onClick={() => note(f)}>
                  Note it
                </button>
              )}
              <button className="link small" onClick={() => setDismissed(new Set([...dismissed, f.index]))}>
                No
              </button>
            </li>
          ))}
        </ul>
      )}
      <div className="live-body">
      <ol
        className="live-lines"
        ref={list}
        aria-live="polite"
        onScroll={(e) => {
          const el = e.currentTarget;
          pinned.current = el.scrollHeight - el.scrollTop - el.clientHeight < 40;
        }}
      >
        {link.lines.length === 0 && <li className="muted live-empty">Words show up here a moment after each person finishes a sentence.</li>}
        {link.lines.map((l) => (
          <li key={l.index} className={`live-line${l.speaker === "You" ? " you" : ""}`}>
            <span className="live-time">{clock(l.start)}</span>
            <span className="live-speaker">{l.speaker}</span>
            <span className="live-text">{l.text}</span>
          </li>
        ))}
      </ol>
      {link.agenda?.on && (
        <aside className="live-agenda">
          <AgendaView
            id={link.id}
            agenda={link.agenda}
            lastEnd={link.lines.at(-1)?.end ?? 0}
            onAnswer={(a) => link.takeAgenda(a)}
            ended={!recording}
          />
        </aside>
      )}
      </div>
    </section>
  );
}

/**
/**
 * The project's open action items and recent decisions, for the start of its meeting, and the meeting's type: the
 * project's unless you pick another. The type goes to the meeting once the app has it. In the Mac app with its
 * calendar on, the meeting happening now is named above them, and its project (from earlier meetings of the same
 * series or title) is picked when none was.
 */
function Brief({
  projects,
  meetings,
  models,
  initial,
  recording,
  onType,
  onContext,
}: {
  projects: TimelineResult["projects"];
  meetings: Meeting[];
  models: readonly ModelRow[];
  initial: string | null;
  recording: boolean;
  /** Sets the recording's meeting type; null once it has stopped. */
  onType: ((type: string | null) => void) | null;
  /** Tells the live agenda the project, the type and the event's end; null once it has stopped. */
  onContext: ((settings: AgendaSettings) => void) | null;
}) {
  const [key, setKey] = useState<string | null>(initial);
  const [data, setData] = useState<BriefResult | null>(null);
  const [open, setOpen] = useState(true);
  const event = useCalendarNow(recording);
  const kept = useKeptMeetings();
  const projectPicked = useRef(initial !== null);
  const suggested = event ? suggestProject(event, "", meetings, kept, new Set(projects.map((p) => p.key))) : null;
  useEffect(() => {
    if (suggested && !projectPicked.current) {
      projectPicked.current = true;
      setKey(suggested);
    }
  }, [suggested]);
  const people = attendeeNames(event);
  const calendarLine = event && (
    <p className="live-calendar muted small">
      <span>From your calendar: </span>
      <strong>{event.title || "an event"}</strong>
      {people.length > 0 && <> · with {people.slice(0, 6).join(", ")}{people.length > 6 ? ` and ${people.length - 6} more` : ""}</>}
    </p>
  );
  const [picked, setPicked] = useState("");
  const types = useMeetingTypes();
  const projectType = projects.find((p) => p.key === key)?.meetingType ?? null;
  const chosen = picked || projectType || null;

  useEffect(() => {
    onType?.(chosen);
  }, [chosen, onType]);

  // The live agenda follows the Brief: its project's open items tick off, and its type's sections collect.
  const live = onContext !== null;
  useEffect(() => {
    if (live) onContext?.({ projectKey: key, meetingType: chosen });
  }, [key, chosen, live]);
  const endsAt = event?.end ?? null;
  useEffect(() => {
    if (live && endsAt) onContext?.({ endsAt: new Date(endsAt).toISOString() });
  }, [endsAt, live]);

  useEffect(() => {
    let live = true;
    setData(null);
    if (key) void brief({ projectKey: key }).then((b) => live && setData(b)).catch(() => live && setData(null));
    return () => {
      live = false;
    };
  }, [key]);

  if (projects.length === 0 && types.length === 0) return calendarLine || null;
  return (
    <>
    {calendarLine}
    <details className="live-brief" open={open} onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary>
        {projects.length > 0 && (
          <>
            Brief for{" "}
            <select value={key ?? ""} onChange={(e) => {
                projectPicked.current = true;
                setKey(e.target.value || null);
              }} onClick={(e) => e.stopPropagation()} aria-label="Project">
              <option value="">no project</option>
              {projects.map((p) => (
                <option key={p.key} value={p.key}>
                  {p.name}
                </option>
              ))}
            </select>
          </>
        )}
        {types.length > 0 && (
          <>
            {projects.length > 0 ? " as " : "Meeting type: "}
            <TypeSelect
              value={picked}
              types={projectType ? types : types.filter((t) => t.key !== GENERAL)}
              unset={projectType ? `its type: ${typeName(projectType, types)}` : "General"}
              disabled={!onType}
              onChange={setPicked}
            />
          </>
        )}
      </summary>
      {waitsForLocal(projects.find((p) => p.key === key)?.keepLocal ?? false, models) && (
        <p className="local-only-waiting small" role="status">
          {LOCAL_ONLY_WAITING}: this project keeps its meetings off the cloud model, so the live agenda waits for your own model server.
        </p>
      )}
      {key && data && data.openItems.length === 0 && data.decisions.length === 0 && <p className="muted small">Nothing open from its last meetings.</p>}
      {data && data.openItems.length > 0 && (
        <>
          <h3>Open action items</h3>
          <ul>
            {data.openItems.map((i, n) => (
              <li key={n}>
                <strong>{i.owner}</strong>: {i.text} <span className="muted small">· {i.title}, {new Date(i.date).toLocaleDateString()}</span>
              </li>
            ))}
          </ul>
        </>
      )}
      {data && data.decisions.length > 0 && (
        <>
          <h3>Recent decisions</h3>
          <ul>
            {data.decisions.map((d, n) => (
              <li key={n}>
                {d.text} <span className="muted small">· {d.title}, {new Date(d.date).toLocaleDateString()}</span>
              </li>
            ))}
          </ul>
        </>
      )}
    </details>
    </>
  );
}

function clock(seconds: number): string {
  const t = Math.floor(seconds);
  const m = Math.floor(t / 60);
  const s = t % 60;
  return `${m}:${String(s).padStart(2, "0")}`;
}
