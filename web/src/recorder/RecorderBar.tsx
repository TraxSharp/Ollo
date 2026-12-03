import { useEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import type { Snapshot } from "@traxsharp/state-machine";
import { context, stateOf } from "./machine";
import {
  choiceFromApp,
  isCallDevice,
  listInputs,
  preview,
  savedChoice,
  saveChoice,
  supported,
  SYSTEM_CALL,
  systemAudioAvailable,
  type DeviceChoice,
  type Levels,
  type Preview,
} from "./capture";
import { askApp } from "../key";
import type { Recorder } from "./useRecorder";
import { keyHint } from "../shortcuts";
import { inApp } from "../key";

/** Fired (by the N shortcut) to open the note field while recording. */
export const NOTE_EVENT = "ollo:note";

/** The Record button, and while recording the clock and Stop; the clock opens the live view. */
export function RecordButton({ recorder, onOpenLive }: { recorder: Recorder; onOpenLive?: () => void }) {
  const [choosing, setChoosing] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  /** The ▾: different inputs for this one meeting (in the app, the usual ones are in Settings → Recording). */
  const [oneOff, setOneOff] = useState(false);

  if (!supported())
    return (
      <p className="muted rec-note" title="Recording needs Safari, Chrome or Firefox on an https address, or the Ollo app. Import a file still works.">
        Recording isn't available in this browser.
      </p>
    );

  const begin = async (choice: DeviceChoice) => {
    setBusy(true);
    setError(null);
    try {
      await recorder.start(choice);
      setChoosing(false);
    } catch (e) {
      setError(startError(e));
      setChoosing(true);
    } finally {
      setBusy(false);
    }
  };

  if (recorder.live) return <LivePill recorder={recorder} live={recorder.live} onOpen={onOpenLive} />;

  return (
    <div className="split rec">
      <button
        className="split-main rec-start"
        title={`Start recording${keyHint("record")}`}
        disabled={busy}
        onClick={() => {
          if (inApp()) {
            // The inputs from the app's Settings; if one of them isn't connected, ask for this meeting.
            setBusy(true);
            void choiceFromApp()
              .then((c) => {
                setBusy(false);
                if (c) return void begin(c);
                setError("One of the inputs in Settings → Recording isn't connected. Choose for this meeting, or change them in Settings.");
                setOneOff(true);
                setChoosing(true);
              })
              .catch((e: unknown) => {
                setBusy(false);
                setError(startError(e));
                setChoosing(true);
              });
            return;
          }
          const saved = savedChoice();
          if (saved) void begin(saved);
          else setChoosing(true);
        }}
      >
        <span className="rec-dot" aria-hidden /> {busy ? "Starting…" : "Record"}
        <kbd className="rec-key" aria-hidden>
          R
        </kbd>
      </button>
      <button
        className="split-more"
        aria-label="Choose what to record"
        title={inApp() ? "Other inputs for this meeting" : "Inputs"}
        onClick={() => {
          setOneOff(inApp());
          setChoosing(true);
        }}
      >
        ▾
      </button>
      {choosing && (
        <DeviceDialog
          error={error}
          busy={busy}
          onCancel={() => {
            setChoosing(false);
            setError(null);
          }}
          oneOff={oneOff}
          onStart={(choice) => {
            // In the app, the usual inputs belong to Settings → Recording; the ▾ is for this meeting only.
            if (!inApp()) saveChoice(choice);
            void begin(choice);
          }}
        />
      )}
    </div>
  );
}

/**
 * While recording, in the sidebar: the time and Stop, in the same space the Record button takes, so starting and
 * stopping never moves anything there. The rest of the controls are at the top of the live transcript.
 */
function LivePill({ recorder, live, onOpen }: { recorder: Recorder; live: Snapshot; onOpen?: () => void }) {
  const started = new Date(context(live).startedAt).getTime();
  const [now, setNow] = useState(Date.now());
  const [stopping, setStopping] = useState(false);
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 500);
    return () => window.clearInterval(timer);
  }, []);
  return (
    <div className={`split rec rec-pill${recorder.muted ? " muted" : ""}`} role="status">
      <button className="rec-open" title="Show the live agenda and transcript" onClick={onOpen}>
        <span className="rec-dot on" aria-hidden />
        <span className="rec-clock">
          {recorder.muted ? "Muted" : "Recording"} {clock(Math.max(0, Math.floor((now - started) / 1000)))}
        </span>
      </button>
      <button
        className="rec-stop"
        title={`Stop and send the recording${keyHint("record")}`}
        disabled={stopping}
        onClick={() => {
          setStopping(true);
          void recorder.stop().finally(() => setStopping(false));
        }}
      >
        {stopping ? "Saving…" : "Stop"}
      </button>
    </div>
  );
}

/** While recording, in the live view's header: levels, mute, a note at this moment, and hints. */
export function RecordingControls({ recorder, live }: { recorder: Recorder; live: Snapshot }) {
  const started = new Date(context(live).startedAt).getTime();
  const [now, setNow] = useState(Date.now());
  const [levels, setLevels] = useState({ you: 0, call: 0 });
  const callHeard = useRef(false);

  useEffect(() => {
    const timer = window.setInterval(() => {
      const l = recorder.levels();
      if (l.call > 0.15) callHeard.current = true;
      setLevels(l);
      setNow(Date.now());
    }, 100);
    return () => window.clearInterval(timer);
  }, [recorder]);

  const seconds = Math.max(0, Math.floor((now - started) / 1000));
  const quietCall = !callHeard.current && seconds >= 20;

  // A note at this moment: its time is taken when you start writing it, not when you press Enter.
  const [noteAt, setNoteAt] = useState<number | null>(null);
  const [note, setNote] = useState("");
  const marks = context(live).marks ?? [];
  const openNote = () => setNoteAt((at) => at ?? Math.max(0, (Date.now() - started) / 1000));
  useEffect(() => {
    window.addEventListener(NOTE_EVENT, openNote);
    return () => window.removeEventListener(NOTE_EVENT, openNote);
  });

  return (
    <div className={`rec rec-live${recorder.muted ? " muted" : ""}`}>
      <Meter label={recorder.muted ? "You (muted)" : "You"} value={recorder.muted ? 0 : levels.you} />
      <Meter label="Call" value={levels.call} />
      <span className="rec-controls">
        <button
          className={`rec-mute${recorder.muted ? " on" : ""}`}
          aria-pressed={recorder.muted}
          title={`Leave your voice out of the recording${keyHint("mute")}. The call is still recorded.`}
          onClick={recorder.toggleMute}
        >
          {recorder.muted ? "Unmute" : "Mute me"}
        </button>
        <button className="rec-mark-button" title={`Write a note at this moment, such as a link${keyHint("note")}`} onClick={openNote}>
          Note{marks.length > 0 && ` · ${marks.length}`}
        </button>
      </span>
      {noteAt !== null && (
        <form
          className="rec-mark"
          onSubmit={(e) => {
            e.preventDefault();
            recorder.addMark(noteAt, note);
            setNote("");
            setNoteAt(null);
          }}
        >
          <span className="rec-mark-at">{clock(Math.floor(noteAt))}</span>
          <input
            autoFocus
            value={note}
            maxLength={2000}
            placeholder="A note or a link, then Enter"
            onChange={(e) => setNote(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Escape") {
                e.stopPropagation();
                setNote("");
                setNoteAt(null);
              }
            }}
            aria-label="Note at this moment"
          />
        </form>
      )}
      {recorder.muted && <p className="rec-hint quiet">You're muted here: only the call is being recorded.</p>}
      {quietCall && recorder.callSide !== "none" && (
        <p className="rec-hint">
          {recorder.callSide === "system" ? (
            <>
              Nothing heard from the call yet. If they're talking, macOS may not have let Ollo record this Mac's sound:{" "}
              <button className="link" onClick={() => askApp("privacy.audio")}>
                open System Settings
              </button>{" "}
              and allow Ollo under “System Audio Recording Only”.
            </>
          ) : (
            "Nothing heard from the call yet. Is your call app's output set to your Multi-Output Device?"
          )}
        </p>
      )}
    </div>
  );
}

function Meter({ label, value }: { label: string; value: number }) {
  return (
    <span className="meter" title={`${label} level`}>
      <span className="meter-label">{label}</span>
      <span className="meter-track">
        <span className="meter-fill" style={{ width: `${Math.round(value * 100)}%` }} />
      </span>
    </span>
  );
}

export function DeviceDialog({
  error,
  busy,
  onCancel,
  onStart,
  oneOff = false,
  saveOnly = false,
}: {
  error: string | null;
  busy: boolean;
  onCancel: () => void;
  onStart: (choice: DeviceChoice) => void;
  /** In the app: for this meeting only, with a way to the usual ones in Settings. */
  oneOff?: boolean;
  /** Settings in a browser: Save instead of Start. */
  saveOnly?: boolean;
}) {
  const [inputs, setInputs] = useState<MediaDeviceInfo[] | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const saved = savedChoice();
  const [mic, setMic] = useState(saved?.micId ?? "");
  const [call, setCall] = useState(saved?.callId ?? "");

  useEffect(() => {
    listInputs()
      .then((found) => {
        setInputs(found);
        const has = (id: string) => found.some((d) => d.deviceId === id);
        const byLabel = (label: string | undefined) => found.find((d) => d.label === label)?.deviceId;
        setMic((m) => (has(m) ? m : (byLabel(saved?.micLabel) ?? found.find((d) => !isCallDevice(d))?.deviceId ?? "")));
        // "Just this microphone" last time stays so, and so does "everything this Mac plays"; otherwise the same call
        // input as last time; else, in the app, everything this Mac plays (nothing to install), or BlackHole.
        const system = systemAudioAvailable();
        setCall((c) =>
          saved && !saved.callId
            ? ""
            : c === SYSTEM_CALL && system
              ? c
              : has(c)
                ? c
                : (byLabel(saved?.callLabel || undefined) ?? (system ? SYSTEM_CALL : (found.find(isCallDevice)?.deviceId ?? ""))),
        );
      })
      .catch((e) => setProblem(startError(e)));
    // Once, when the dialog opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const label = (id: string) => (id === SYSTEM_CALL ? "Everything this Mac plays" : (inputs?.find((d) => d.deviceId === id)?.label ?? ""));
  const system = systemAudioAvailable();
  const onSystem = call === SYSTEM_CALL;
  // The call input is optional: without one only the microphone is recorded (an in-person meeting, or no BlackHole yet).
  const ready = !!mic && mic !== call;
  const hasBlackHole = !!inputs?.some(isCallDevice);
  const choice = (): DeviceChoice => ({ micId: mic, micLabel: label(mic), callId: call, callLabel: label(call) });

  // Test: both inputs open, levels only, nothing recorded or sent.
  const [testing, setTesting] = useState<Preview | null>(null);
  const [levels, setLevels] = useState<Levels>({ you: 0, call: 0 });
  const [loudest, setLoudest] = useState<Levels>({ you: 0, call: 0 });
  useEffect(() => {
    if (!testing) return;
    const timer = window.setInterval(() => {
      const l = testing.levels();
      setLevels(l);
      setLoudest((m) => ({ you: Math.max(m.you, l.you), call: Math.max(m.call, l.call) }));
    }, 100);
    return () => {
      window.clearInterval(timer);
      testing.stop();
    };
  }, [testing]);
  const stopTest = () => setTesting(null);

  // At the top of the page: drawn inside the sidebar, its backdrop could cover only the sidebar.
  return createPortal(
    <div
      className="dialog-backdrop"
      onClick={() => {
        stopTest();
        onCancel();
      }}
    >
      <form
        className="dialog"
        onClick={(e) => e.stopPropagation()}
        onSubmit={(e) => {
          e.preventDefault();
          if (!ready) return;
          stopTest();
          onStart(choice());
        }}
      >
        <h3>{oneOff ? "What to record this time" : "What to record"}</h3>
        {oneOff && (
          <p className="muted small">
            For this meeting only. Your usual inputs are in{" "}
            <button type="button" className="link small" onClick={() => askApp("settings.recording")}>
              Settings → Recording
            </button>
            .
          </p>
        )}
        {inputs === null && !problem && <p className="muted">Asking the browser for your microphones…</p>}
        {(problem ?? error) && <p className="problem">{problem ?? error}</p>}
        {inputs && (
          <>
            <label>
              Your microphone <span className="muted">(left channel, labelled “You”)</span>
              <select value={mic} onChange={(e) => setMic(e.target.value)}>
                <option value="">Choose…</option>
                {inputs.filter((d) => !isCallDevice(d)).map((d) => (
                  <option key={d.deviceId} value={d.deviceId}>
                    {d.label || "Unnamed microphone"}
                  </option>
                ))}
              </select>
            </label>
            <label>
              Other people on a call <span className="muted">(right channel)</span>
              <select value={call} onChange={(e) => setCall(e.target.value)}>
                <option value="">Nobody else: just this microphone</option>
                {system && <option value={SYSTEM_CALL}>Everything this Mac plays (the call app, a browser tab)</option>}
                {inputs
                  .filter((d) => d.deviceId !== mic)
                  .map((d) => (
                    <option key={d.deviceId} value={d.deviceId}>
                      {d.label || "Unnamed input"}
                    </option>
                  ))}
              </select>
            </label>
            {!call && (
              <p className="muted small">
                Fine for a meeting in the room: everyone is heard through your microphone. On a video call with headphones on,
                the others aren't, so pick{" "}
                {system ? "“Everything this Mac plays”" : `where the call's sound goes${hasBlackHole ? " (BlackHole 2ch)" : ""}`}.
              </p>
            )}
            {onSystem && (
              <p className="muted small">
                Whatever this Mac plays goes on the call side: the call app, a browser tab with Meet, a video. Ollo's own
                sound isn't recorded. You hear everything as usual; headphones keep the others off your microphone.
              </p>
            )}
            {call && !onSystem && !isCallDevice(inputs.find((d) => d.deviceId === call) ?? ({ label: "" } as MediaDeviceInfo)) && (
              <p className="problem">
                The call is usually <strong>BlackHole 2ch</strong>: that's where your call app's sound arrives. Anything else
                records silence on the call side.
              </p>
            )}
            <div className="test-row">
              <button
                type="button"
                disabled={!ready}
                onClick={() => {
                  if (testing) return stopTest();
                  setLoudest({ you: 0, call: 0 });
                  preview(choice())
                    .then(setTesting)
                    .catch((e) => setProblem(startError(e)));
                }}
              >
                {testing ? "Stop test" : "Test"}
              </button>
              {testing && (
                <>
                  <Meter label="You" value={levels.you} />
                  {call && <Meter label="Call" value={levels.call} />}
                </>
              )}
            </div>
            {testing && onSystem && loudest.call < 0.05 && (
              <p className="muted small">
                The call side is silent. Play something (a video, the call): this meter should move. If it doesn't, macOS
                hasn't let Ollo record this Mac's sound yet: allow Ollo under “System Audio Recording Only”.{" "}
                <button type="button" className="link" onClick={() => askApp("privacy.audio")}>
                  Open System Settings
                </button>
              </p>
            )}
            {testing && call && !onSystem && loudest.call < 0.05 && (
              <p className="muted small">
                The call side is silent. Play something in your call app: this meter should move. If it doesn't, the call
                app's sound isn't going to BlackHole yet (see “Record the other people on calls” in the setup checklist).
              </p>
            )}
            {!hasBlackHole && !system && (
              <details className="muted small">
                <summary>Recording video calls with headphones on?</summary>
                <p>
                  Ollo hears the other people through a free audio helper, BlackHole. Install it from{" "}
                  <a href="https://existential.audio/blackhole/" target="_blank" rel="noreferrer">
                    existential.audio/blackhole
                  </a>{" "}
                  (choose BlackHole 2ch), then {inApp() ? "quit and reopen Ollo" : "restart this browser"}. The setup
                  checklist walks you through the rest.
                </p>
              </details>
            )}
          </>
        )}
        <div className="dialog-actions">
          <button
            type="button"
            onClick={() => {
              stopTest();
              onCancel();
            }}
          >
            Cancel
          </button>
          <button type="submit" className="primary" disabled={!ready || busy}>
            {saveOnly ? "Save" : busy ? "Starting…" : "Start recording"}
          </button>
        </div>
      </form>
    </div>,
    document.body,
  );
}

/** Picks an audio or video file from disk and sends it like a recording. */
export function ImportButton({ recorder, onProblem }: { recorder: Recorder; onProblem: (why: string) => void }) {
  const input = useRef<HTMLInputElement>(null);
  return (
    <>
      <button className="import" title="Transcribe an audio or video file (or drop one on the page)" onClick={() => input.current?.click()}>
        Import a file
      </button>
      <input
        ref={input}
        type="file"
        hidden
        multiple
        accept="audio/*,video/*,.m4a,.mp3,.wav,.ogg,.opus,.webm,.flac,.aac,.mp4,.mov"
        onChange={(e) => {
          for (const file of e.target.files ?? []) void recorder.importFile(file).catch((why: unknown) => onProblem(String(why instanceof Error ? why.message : why)));
          e.target.value = "";
        }}
      />
    </>
  );
}

/** Recordings this browser still holds: uploading, or waiting for a retry. */
export function UploadList({ recorder }: { recorder: Recorder }) {
  const shown = recorder.recordings.filter((s) => s.state !== "Recording");
  if (shown.length === 0 && recorder.durable) return null;
  return (
    <ul className="uploads">
      {!recorder.durable && (
        <li className="upload bad">
          This window can't keep recordings safe on disk (a private window, or site data is blocked), so closing it
          mid-recording loses the recording. Open Ollo in a normal window, or use the Ollo app.
        </li>
      )}
      {shown.map((s) => {
        const ctx = context(s);
        const state = stateOf(s);
        return (
          <li key={ctx.id} className={`upload${state === "Failed" ? " bad" : state === "Sent" ? " done" : ""}`}>
            <span className="upload-name">{ctx.fileName.replace(/\.[^.]+$/, "")}</span>
            <span className="upload-state">{describe(s)}</span>
            {state === "Failed" && (
              <span className="upload-actions">
                <button onClick={() => recorder.retry(ctx.id)}>Retry</button>
                <button onClick={() => void recorder.save(ctx.id)}>Save file</button>
                <button
                  className="danger"
                  onClick={() => {
                    if (window.confirm("Delete this recording? It never reached Ollo, so it can't be recovered. Use “Save file” first to keep a copy.")) void recorder.discard(ctx.id);
                  }}
                >
                  Delete
                </button>
              </span>
            )}
          </li>
        );
      })}
    </ul>
  );
}

function describe(s: Snapshot): string {
  const ctx = context(s);
  const mb = (ctx.sizeBytes / 1_000_000).toFixed(1);
  switch (stateOf(s)) {
    case "Announcing":
      return `Saving ${mb} MB…`;
    case "Uploading":
      return `Uploading ${mb} MB to the app…`;
    case "Confirming":
      return "Checking it arrived…";
    case "Sent":
      return "Sent, transcribing";
    case "Failed":
      return ctx.error ?? "Failed";
    default:
      return s.state;
  }
}

function clock(total: number): string {
  const h = Math.floor(total / 3600);
  const m = Math.floor((total % 3600) / 60);
  const s = total % 60;
  const p = (n: number) => String(n).padStart(2, "0");
  return h > 0 ? `${h}:${p(m)}:${p(s)}` : `${m}:${p(s)}`;
}

function startError(e: unknown): string {
  const name = e instanceof DOMException ? e.name : "";
  if (name === "NotAllowedError")
    return inApp()
      ? "Ollo isn't allowed to use the microphone. Open System Settings → Privacy & Security → Microphone, turn on Ollo, then try again."
      : "The browser wasn't allowed to use the microphone. Allow it from the icon in the address bar, then try again.";
  if (name === "NotFoundError" || name === "OverconstrainedError") return "One of the inputs isn't there any more. Choose again.";
  if (name === "NotReadableError") return "Another app is holding that input. Close it and try again.";
  return e instanceof Error ? e.message : String(e);
}
