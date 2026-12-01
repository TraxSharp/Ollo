import { useCallback, useEffect, useState, type ReactNode } from "react";
import { isCallDevice, listInputs, systemAudioAvailable } from "./recorder/capture";
import { askApp, inApp } from "./key";
import { APP_COMMAND } from "./shortcuts";
import type { TimelineResult } from "./trax/index.g";

const KEY = "ollo.setup.dismissed";
const DONE_KEY = "ollo.setup.done";

export function setupDismissed(): boolean {
  try {
    return window.localStorage.getItem(KEY) === "yes";
  } catch {
    return false;
  }
}

function dismiss(yes: boolean) {
  try {
    window.localStorage.setItem(KEY, yes ? "yes" : "no");
  } catch {
    // Shown again next visit.
  }
}

/** Steps the page can't check for itself, ticked by hand ("I've done this"). */
function useTicked(): [Set<string>, (id: string, on: boolean) => void] {
  const [ticked, setTicked] = useState<Set<string>>(() => {
    try {
      return new Set(JSON.parse(window.localStorage.getItem(DONE_KEY) ?? "[]") as string[]);
    } catch {
      return new Set();
    }
  });
  const set = (id: string, on: boolean) =>
    setTicked((t) => {
      const next = new Set(t);
      if (on) next.add(id);
      else next.delete(id);
      try {
        window.localStorage.setItem(DONE_KEY, JSON.stringify([...next]));
      } catch {
        // Not remembered.
      }
      return next;
    });
  return [ticked, set];
}

type Inputs = { mic: "unknown" | "allowed" | "blocked" | "none"; blackHole: boolean | null };

/** The microphone and BlackHole, as this browser sees them. `check` asks for the microphone if it hasn't been allowed. */
function useInputs(): [Inputs, () => Promise<void>] {
  const [state, setState] = useState<Inputs>({ mic: "unknown", blackHole: null });
  const look = useCallback(async (ask: boolean) => {
    if (!navigator.mediaDevices?.enumerateDevices) return setState({ mic: "none", blackHole: null });
    try {
      const all = ask ? await listInputs() : (await navigator.mediaDevices.enumerateDevices()).filter((d) => d.kind === "audioinput");
      const named = all.some((d) => d.label);
      if (!named) return setState({ mic: all.length === 0 ? "none" : "unknown", blackHole: null });
      setState({ mic: all.some((d) => !isCallDevice(d)) ? "allowed" : "none", blackHole: all.some(isCallDevice) });
    } catch (e) {
      const blocked = e instanceof DOMException && e.name === "NotAllowedError";
      setState({ mic: blocked ? "blocked" : "none", blackHole: null });
    }
  }, []);
  useEffect(() => {
    void look(false);
  }, [look]);
  return [state, () => look(true)];
}

type Step = {
  id: string;
  label: string;
  ok: boolean | null;
  optional?: boolean;
  detail: ReactNode;
  actions?: ReactNode;
};

/**
 * The first-run checklist: what's working, and a button for what isn't. Open on first visit, and again by itself
 * whenever summaries stop working.
 */
export function SetupChecklist({ data, onClose, onRefresh }: { data: TimelineResult; onClose: () => void; onRefresh: () => Promise<void> }) {
  const [inputs, checkInputs] = useInputs();
  const [ticked, tick] = useTicked();
  const [checking, setChecking] = useState<string | null>(null);
  const [open, setOpen] = useState<string | null>(null);
  const app = inApp();

  const check = async (id: string, run: () => Promise<void>) => {
    setChecking(id);
    try {
      await run();
    } finally {
      setChecking(null);
    }
  };
  const again = (id: string, run: () => Promise<void>) => (
    <button onClick={() => void check(id, run)} disabled={checking === id}>
      {checking === id ? "Checking…" : "Check again"}
    </button>
  );

  const vault = data.vault.state;
  const model = data.model;
  const callStepsDone = ticked.has("call.route") && ticked.has("call.app");

  // In the Mac app the call's side can be everything this Mac plays (no BlackHole); in a browser it's BlackHole, and
  // the app still offers it (recorder/capture.ts).
  const system = systemAudioAvailable();
  const blackHoleSteps = (
      <ol className="setup-steps">
        <li className={inputs.blackHole ? "done" : ""}>
          <span>
            Install <strong>BlackHole 2ch</strong>, then {app ? "quit and reopen Ollo" : "restart this browser"}.
          </span>
          {inputs.blackHole ? (
            <span className="ok-text">Installed</span>
          ) : (
            <span className="setup-step-actions">
              <a className="button" href="https://existential.audio/blackhole/" target="_blank" rel="noreferrer">
                Download BlackHole
              </a>
              {again("blackhole", checkInputs)}
            </span>
          )}
        </li>
        <li className={ticked.has("call.route") ? "done" : ""}>
          <span>
            Hear the call and send it to BlackHole at once: in <strong>Audio MIDI Setup</strong>, click <kbd>+</kbd> →{" "}
            <em>Create Multi-Output Device</em>, and tick your headphones and BlackHole 2ch.
          </span>
          <span className="setup-step-actions">
            {app && <button onClick={() => askApp("audio.midi")}>Open Audio MIDI Setup</button>}
            <label className="toggle small">
              <input type="checkbox" checked={ticked.has("call.route")} onChange={(e) => tick("call.route", e.target.checked)} /> Done
            </label>
          </span>
        </li>
        <li className={ticked.has("call.app") ? "done" : ""}>
          <span>
            In Zoom, Meet, Teams or Slack, set the <strong>speaker</strong> to that Multi-Output Device. Then press Record,
            choose BlackHole 2ch for “Other people on a call”, and press Test: the Call meter moves when they talk.
          </span>
          <span className="setup-step-actions">
            <label className="toggle small">
              <input type="checkbox" checked={ticked.has("call.app")} onChange={(e) => tick("call.app", e.target.checked)} /> Done
            </label>
          </span>
        </li>
      </ol>
  );

  const steps: Step[] = [
    {
      id: "summaries",
      label: "Summaries and Ask",
      ok: model === "Available" || model === "Busy" ? true : model === "Unknown" ? null : false,
      detail:
        model === "Unknown" ? (
          "Checking…"
        ) : model === "Available" || model === "Busy" ? (
          "Your AI app is answering: meetings are summarized on their own, and Ask works."
        ) : app ? (
          <>
            Ollo writes summaries with a free AI app on this Mac, such as <strong>LM Studio</strong>. It isn't answering
            yet. Ollo's settings find it, pick the model, and tell you what's missing.
          </>
        ) : (
          <>
            Ollo writes summaries with a free AI app, such as <strong>LM Studio</strong>, running where Ollo runs. It
            isn't answering yet. Open LM Studio, download the model it suggests for Ollo, and load it; Ollo notices within
            30 seconds. Transcripts work without it.
          </>
        ),
      actions:
        model === "Available" || model === "Busy" ? undefined : (
          <>
            {app ? (
              <button className="primary" onClick={() => askApp("settings.models")}>
                Set up AI models…
              </button>
            ) : (
              <a className="button primary" href="https://lmstudio.ai" target="_blank" rel="noreferrer">
                Get LM Studio
              </a>
            )}
            {again("summaries", onRefresh)}
          </>
        ),
    },
    {
      id: "mic",
      label: "Your microphone",
      ok: inputs.mic === "allowed" ? true : inputs.mic === "unknown" ? null : false,
      detail:
        inputs.mic === "allowed"
          ? "Ollo can hear your microphone."
          : inputs.mic === "blocked"
            ? app
              ? "Ollo isn't allowed to use the microphone. Turn it on in System Settings → Privacy & Security → Microphone, then check again."
              : "This browser is blocking the microphone for this page. Allow it from the icon in the address bar, then check again."
            : inputs.mic === "none"
              ? "No microphone was found. Plug one in (or use the Mac's own), then check again."
              : "Ollo asks once to use your microphone. Nothing is recorded by this check.",
      actions:
        inputs.mic === "allowed" ? undefined : (
          <>
            <button className={inputs.mic === "unknown" ? "primary" : ""} onClick={() => void check("mic", checkInputs)} disabled={checking === "mic"}>
              {checking === "mic" ? "Asking…" : inputs.mic === "unknown" ? "Allow the microphone" : "Check again"}
            </button>
            {app && inputs.mic === "blocked" && <button onClick={() => askApp("privacy.microphone")}>Open System Settings</button>}
          </>
        ),
    },
    system
      ? {
          id: "call",
          label: "Record the other people on video calls",
          optional: true,
          ok: ticked.has("call.system") || (inputs.blackHole === true && callStepsDone),
          detail: (
            <>
              With headphones on, your microphone hears only you. Ollo records the others from what this Mac plays: the
              call app, or Meet in a browser tab. Nothing to install, and you hear the call as usual. Not needed for meetings
              in a room.
              {(open === "call" || !ticked.has("call.system")) && (
                <ol className="setup-steps">
                  <li>
                    <span>
                      Let Ollo record this Mac's sound. macOS asks once (“System Audio Recording Only”); if you said no,
                      turn Ollo on in System Settings.
                    </span>
                    <span className="setup-step-actions">
                      <button className="primary" onClick={() => askApp("audio.allow")}>
                        Allow…
                      </button>
                      <button onClick={() => askApp("privacy.audio")}>Open System Settings</button>
                    </span>
                  </li>
                  <li className={ticked.has("call.system") ? "done" : ""}>
                    <span>
                      In Settings → Recording, “Hear them from” is <strong>Everything this Mac plays</strong>. Play something
                      and press Test: the Call meter moves.
                    </span>
                    <span className="setup-step-actions">
                      <button onClick={() => askApp("settings.recording")}>Open Recording Settings</button>
                      <label className="toggle small">
                        <input type="checkbox" checked={ticked.has("call.system")} onChange={(e) => tick("call.system", e.target.checked)} />{" "}
                        Done
                      </label>
                    </span>
                  </li>
                </ol>
              )}
              <details className="setup-alt">
                <summary>Or use BlackHole{inputs.blackHole ? " (installed)" : ""}, as Ollo does in a browser</summary>
                {blackHoleSteps}
              </details>
            </>
          ),
          actions: ticked.has("call.system") ? (
            <button className="link" onClick={() => setOpen(open === "call" ? null : "call")}>
              {open === "call" ? "Hide the steps" : "Show the steps"}
            </button>
          ) : undefined,
        }
      : {
          id: "call",
          label: "Record the other people on video calls",
          optional: true,
          ok: inputs.blackHole === true && callStepsDone ? true : inputs.blackHole === null ? null : false,
          detail: (
            <>
              With headphones on, your microphone hears only you. To record the others too, their sound goes through a free
              audio helper, <strong>BlackHole</strong>. Not needed for meetings in a room.
              {open === "call" || (inputs.blackHole !== null && !callStepsDone) ? (
                blackHoleSteps
              ) : inputs.blackHole === null ? (
                <> Allow the microphone first; then this checks for BlackHole.</>
              ) : null}
            </>
          ),
          actions:
            inputs.blackHole === true && callStepsDone ? (
              <button className="link" onClick={() => setOpen(open === "call" ? null : "call")}>
                {open === "call" ? "Hide the steps" : "Show the steps"}
              </button>
            ) : undefined,
        },
    {
      id: "notes",
      label: "Read your notes in Obsidian",
      optional: true,
      ok: vault === "Unknown" ? null : ticked.has("notes.obsidian"),
      detail:
        vault === "Unknown" ? (
          "Waiting for the notes folder to report in…"
        ) : (
          <>
            Each meeting's notes are saved as a file in <code>~/Ollo/notes</code>. To read and link them in Obsidian (free),
            open that folder there as a vault.
            {vault === "NotSetUp" && " To back them up or share them, connect it to GitHub from the Sync button."}
          </>
        ),
      actions:
        vault === "Unknown" ? undefined : (
          <>
            {app && (
              <>
                <button
                  className={ticked.has("notes.obsidian") ? "" : "primary"}
                  onClick={() => {
                    askApp("notes.obsidian");
                    tick("notes.obsidian", true);
                  }}
                >
                  Open in Obsidian
                </button>
                <button onClick={() => askApp("notes.reveal")}>Show in Finder</button>
              </>
            )}
            <a className="button" href="https://obsidian.md" target="_blank" rel="noreferrer">
              Get Obsidian
            </a>
            {!app && !ticked.has("notes.obsidian") && (
              <button className="link" onClick={() => tick("notes.obsidian", true)}>
                I've done this
              </button>
            )}
          </>
        ),
    },
    {
      id: "first",
      label: "Your first meeting",
      ok: data.meetings.length > 0,
      detail:
        data.meetings.length > 0
          ? "You have meetings. You're set."
          : "Press Record when a meeting starts, or drop an audio or video file anywhere on this window.",
      actions:
        data.meetings.length > 0 ? undefined : (
          <button className="primary" onClick={() => window.dispatchEvent(new CustomEvent(APP_COMMAND, { detail: "record" }))}>
            Record
          </button>
        ),
    },
  ];
  const required = steps.filter((s) => !s.optional);
  const done = required.filter((c) => c.ok).length;
  const allDone = done === required.length;
  return (
    <section className="setup" aria-label="Setup">
      <div className="section-head">
        <h2>
          {allDone ? "You're set up" : "Getting set up"}{" "}
          <span className="muted">
            {done} of {required.length}
          </span>
        </h2>
        <button
          className="icon"
          aria-label="Hide the setup checklist"
          title="Hide (Settings → Show the setup checklist brings it back)"
          onClick={() => {
            dismiss(true);
            onClose();
          }}
        >
          ×
        </button>
      </div>
      <ul>
        {steps.map((c) => (
          <li key={c.id} className={c.ok ? "ok" : c.ok === false ? (c.optional ? "wait" : "bad") : "wait"}>
            <span className="setup-mark" aria-hidden>
              {c.ok ? "✓" : c.ok === false && !c.optional ? "!" : "·"}
            </span>
            <div>
              <strong>{c.label}</strong>
              {c.optional && <span className="muted small"> optional</span>}
              <div className="muted small setup-detail">{c.detail}</div>
              {c.actions && <div className="setup-actions">{c.actions}</div>}
            </div>
          </li>
        ))}
      </ul>
      {allDone && (
        <p className="muted small">
          <button
            className="link"
            onClick={() => {
              dismiss(true);
              onClose();
            }}
          >
            Hide this checklist
          </button>
        </p>
      )}
    </section>
  );
}

/** When the checklist is hidden but summaries stop working: one line, with the fix. */
export function SummariesOffBanner({ onOpen }: { onOpen: () => void }) {
  return (
    <div className="banner bad" role="status">
      <span>Summaries are off: your AI app isn't answering. New meetings are transcribed and wait for it.</span>
      {inApp() ? (
        <button onClick={() => askApp("settings.models")}>Fix…</button>
      ) : (
        <button onClick={onOpen}>How to fix</button>
      )}
    </div>
  );
}

/** For views that stay empty without summaries: says so, with the fix. */
export function SummariesOffNote() {
  return (
    <p className="muted small">
      Summaries are off, so this fills in once your AI app answers.{" "}
      {inApp() ? (
        <button className="link" onClick={() => askApp("settings.models")}>
          Set up AI models…
        </button>
      ) : (
        <a href="https://lmstudio.ai" target="_blank" rel="noreferrer">
          Get LM Studio
        </a>
      )}
    </p>
  );
}

export function showSetupAgain() {
  dismiss(false);
}
