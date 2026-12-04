import { useEffect, useRef, useState } from "react";
import { brief, type BriefResult, type TimelineResult } from "../trax/index.g";
import { useCalendarNow, useKeptMeetings } from "../calendar/hooks";
import { attendeeNames, invitedNames, MAX_TITLE, suggestProject } from "../calendar/event";
import type { Meeting } from "../format";
import type { LiveFlag, LiveLink } from "./live";
import { RecordingControls } from "./RecorderBar";
import type { Recorder } from "./useRecorder";
import { TypeSelect, useMeetingTypes } from "../MeetingTypes";
import { GENERAL, typeName } from "../meetingTypes";
import { AgendaTools, AgendaView } from "./AgendaView";
import { setAgenda } from "./agendaApi";
import { LOCAL_ONLY_WAITING, waitsForLocal, type ModelRow } from "../cloud";
import { context } from "./machine";
import { clock, MAX_EVENT_ATTENDEES } from "./agenda";

const flagLabel: Record<LiveFlag["kind"], string> = { decision: "Decision", action: "Action item", question: "Open question" };

interface Props {
  link: LiveLink;
  recording: boolean;
  onDismiss: () => void;
  /** The recording: its controls sit in the header, and flags are noted on it. */
  recorder: Recorder;
  projects: TimelineResult["projects"];
  /** Every meeting, for the project the calendar's event suggests. */
  meetings: Meeting[];
  /** The project being looked at when Record was pressed, for the Brief. */
  project: string | null;
  /** The models in use: with a cloud model on, a Keep-local recording's live checks wait for a local one. */
  models?: readonly ModelRow[];
}

/**
 * While recording, the main area: the live agenda first (what's happening now, and what's left from last time), with
 * the title, the clock and when the event ends, the Brief's project and type, Catch me up and Wrap up in the header;
 * the words of the call, a second or two behind, in a rail on the right with its own scroll. The moments the decision
 * model flagged are noted on the recording at once when it is sure, and offered otherwise.
 */
export function LiveView({ link, recording, onDismiss, recorder, projects, meetings, project, models = [] }: Props) {
  const list = useRef<HTMLOListElement>(null);
  const pinned = useRef(true);
  const noted = useRef(new Set<number>());
  const [dismissed, setDismissed] = useState(new Set<number>());
  const event = useCalendarNow(recording);
  const kept = useKeptMeetings();

  // The Brief: a project (the one being looked at, or the calendar's), and a meeting type (the project's unless picked).
  const [key, setKey] = useState<string | null>(project);
  const projectPicked = useRef(project !== null);
  const suggested = event ? suggestProject(event, "", meetings, kept, new Set(projects.map((p) => p.key))) : null;
  useEffect(() => {
    if (suggested && !projectPicked.current) {
      projectPicked.current = true;
      setKey(suggested);
    }
  }, [suggested]);
  const [picked, setPicked] = useState("");
  const types = useMeetingTypes();
  const projectType = projects.find((p) => p.key === key)?.meetingType ?? null;
  const chosen = picked || projectType || null;
  const onType = recording ? recorder.setType : null;
  useEffect(() => {
    onType?.(chosen);
  }, [chosen, onType]);

  // The live agenda follows the Brief: its project's open items tick off, and its type's sections collect.
  const streaming = recording && link.state === "Streaming";
  const tell = (settings: Parameters<typeof setAgenda>[1]) =>
    void setAgenda(link.id, settings)
      .then((a) => a && link.takeAgenda(a))
      .catch(() => undefined);
  useEffect(() => {
    if (streaming) tell({ projectKey: key, meetingType: chosen });
  }, [key, chosen, streaming]);
  const endsAt = event?.end ?? null;
  useEffect(() => {
    if (streaming && endsAt) tell({ endsAt: new Date(endsAt).toISOString() });
  }, [endsAt, streaming]);
  // The event's title and who was invited (names only) go into the meeting so far the live checks read.
  const eventTitle = event?.title ?? null;
  const invited = invitedNames(event ?? null).slice(0, MAX_EVENT_ATTENDEES).join("\n");
  useEffect(() => {
    if (streaming) tell({ event: eventTitle == null ? null : { title: eventTitle.slice(0, MAX_TITLE), attendees: invited ? invited.split("\n") : [] } });
  }, [eventTitle, invited, streaming]);

  const [briefData, setBrief] = useState<BriefResult | null>(null);
  useEffect(() => {
    let live = true;
    setBrief(null);
    if (key)
      void brief({ projectKey: key })
        .then((b) => live && setBrief(b))
        .catch(() => live && setBrief(null));
    return () => {
      live = false;
    };
  }, [key]);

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

  // The transcript follows the newest line unless you have scrolled up to read.
  useEffect(() => {
    const el = list.current;
    if (el && pinned.current) el.scrollTop = el.scrollHeight;
  }, [link.lines.length]);

  // The clock, for the status line.
  const startedAt = recorder.live ? new Date(context(recorder.live).startedAt).getTime() : null;
  const [now, setNow] = useState(Date.now());
  useEffect(() => {
    if (!recording) return;
    const t = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(t);
  }, [recording]);

  const status =
    link.state === "Opening"
      ? "Connecting…"
      : link.state === "Streaming"
        ? null
        : link.state === "Closing"
          ? "Finishing the last words…"
          : link.state === "Lost"
            ? (link.reason ?? "Live text stopped.")
            : "Ended. The full transcript, with each speaker, comes once it's uploaded.";
  const projectName = projects.find((p) => p.key === key)?.name;
  const line = [
    recording && startedAt ? `${recorder.muted ? "Muted" : "Recording"} ${clock((now - startedAt) / 1000)}` : null,
    endsAt ? `ends ${new Date(endsAt).toLocaleTimeString(undefined, { hour: "numeric", minute: "2-digit" })}` : null,
    projectName ? `Brief from ${projectName}` : null,
    status,
  ].filter(Boolean);
  const people = attendeeNames(event);
  const heading = event?.title || (recording ? "Recording" : "Last recording");
  const agendaOn = link.agenda?.on ?? false;

  const recent = briefData && briefData.decisions.length > 0 && (
    <section className="agenda-group brief-decisions" aria-label="Recent decisions">
      <h3>Decided before</h3>
      <ul>
        {briefData.decisions.map((d, n) => (
          <li key={n} className="agenda-item">
            <span className="agenda-body">
              {d.text}{" "}
              <span className="muted small">
                · {d.title}, {new Date(d.date).toLocaleDateString()}
              </span>
            </span>
          </li>
        ))}
      </ul>
    </section>
  );

  return (
    <section className="live" aria-label="Live">
      <div className="live-main">
        <header className="live-head">
          <div className="live-title">
            <p className="live-status-line muted small">
              {link.state === "Streaming" && <span className="live-dot" aria-hidden />}
              <span className={`live-status${link.state === "Lost" ? " bad" : ""}`}>{line.join(" · ")}</span>
            </p>
            <h1>{heading}</h1>
            {event && (
              <p className="live-calendar muted small">
                <span>From your calendar: </span>
                <strong>{event.title || "an event"}</strong>
                {people.length > 0 && (
                  <>
                    {" "}
                    · with {people.slice(0, 6).join(", ")}
                    {people.length > 6 ? ` and ${people.length - 6} more` : ""}
                  </>
                )}
              </p>
            )}
          </div>
          <span className="live-actions">
            {recording && <AgendaTools id={link.id} agenda={link.agenda} lastEnd={link.lines.at(-1)?.end ?? 0} onAnswer={(a) => link.takeAgenda(a)} />}
            {!recording && (
              <button className="icon" aria-label="Close the live view" title="Close" onClick={onDismiss}>
                ×
              </button>
            )}
          </span>
        </header>
        {(projects.length > 0 || types.length > 0) && (
          <div className="live-brief">
            {projects.length > 0 && (
              <label>
                <span className="muted small">Brief for</span>
                <select
                  value={key ?? ""}
                  onChange={(e) => {
                    projectPicked.current = true;
                    setKey(e.target.value || null);
                  }}
                  aria-label="Project"
                >
                  <option value="">no project</option>
                  {projects.map((p) => (
                    <option key={p.key} value={p.key}>
                      {p.name}
                    </option>
                  ))}
                </select>
              </label>
            )}
            {types.length > 0 && (
              <label>
                <span className="muted small">{projects.length > 0 ? "as" : "Meeting type"}</span>
                <TypeSelect
                  value={picked}
                  types={projectType ? types : types.filter((t) => t.key !== GENERAL)}
                  unset={projectType ? `its type: ${typeName(projectType, types)}` : "General"}
                  disabled={!onType}
                  onChange={setPicked}
                />
              </label>
            )}
          </div>
        )}
        {recording && recorder.live && <RecordingControls recorder={recorder} live={recorder.live} />}
        {waitsForLocal(projects.find((p) => p.key === key)?.keepLocal ?? false, models) && (
          <p className="local-only-waiting small" role="status">
            {LOCAL_ONLY_WAITING}: this project keeps its meetings off the cloud model, so the live agenda waits for your own model server.
          </p>
        )}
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
        {agendaOn ? (
          <AgendaView id={link.id} agenda={link.agenda} onAnswer={(a) => link.takeAgenda(a)} earlier={recent} meeting={event?.title || null} />
        ) : (
          <div className="agenda-cards">
            <div className="card agenda-card">
              <p className="muted small">
                {link.agenda ? "The live agenda is off (Settings → Live agenda)." : "The live agenda starts once the live text does."}
              </p>
            </div>
            <div className="card agenda-card earlier">
              {briefData && briefData.openItems.length > 0 && (
                <section className="agenda-group" aria-label="Open action items">
                  <h3>From last time</h3>
                  <ul>
                    {briefData.openItems.map((i, n) => (
                      <li key={n} className="agenda-item">
                        <span className="agenda-body">
                          <strong>{i.owner}</strong>: {i.text}{" "}
                          <span className="muted small">
                            · {i.title}, {new Date(i.date).toLocaleDateString()}
                          </span>
                        </span>
                      </li>
                    ))}
                  </ul>
                </section>
              )}
              {recent}
              {key && briefData && briefData.openItems.length === 0 && briefData.decisions.length === 0 && <p className="muted small">Nothing open from its last meetings.</p>}
              {!key && <p className="muted small">Pick a project for its Brief: its open action items and recent decisions.</p>}
            </div>
          </div>
        )}
      </div>
      <aside className="live-rail" aria-label="Live transcript">
        <p className="lab">Transcript</p>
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
      </aside>
    </section>
  );
}
