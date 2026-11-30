import { useEffect, useState } from "react";
import { isCallDevice } from "./recorder/capture";
import type { TimelineResult } from "./trax/index.g";

const KEY = "ollo.setup.dismissed";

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

type Check = { label: string; ok: boolean | null; detail: string; optional?: boolean };

/** Whether this browser can see BlackHole: null until the browser has named its inputs (after a first recording). */
function useBlackHole(): boolean | null {
  const [found, setFound] = useState<boolean | null>(null);
  useEffect(() => {
    if (!navigator.mediaDevices?.enumerateDevices) return;
    void navigator.mediaDevices.enumerateDevices().then((all) => {
      const inputs = all.filter((d) => d.kind === "audioinput");
      setFound(inputs.some((d) => d.label) ? inputs.some(isCallDevice) : null);
    });
  }, []);
  return found;
}

/** The first-run checklist: what's working, and what to do about what isn't. */
export function SetupChecklist({ data, onClose }: { data: TimelineResult; onClose: () => void }) {
  const blackHole = useBlackHole();
  const vault = data.vault.state;
  const checks: Check[] = [
    { label: "Signed in", ok: true, detail: "This browser has your key." },
    {
      label: "Summaries",
      ok: data.model === "Available" || data.model === "Busy" ? true : data.model === "Unknown" ? null : false,
      detail:
        data.model === "Unavailable"
          ? "The model server isn't answering, or the model isn't loaded. Start LM Studio (or Ollama) with the model loaded; it's picked up within 30 seconds."
          : data.model === "Unknown"
            ? "Checking the model server…"
            : "The model server answers. Meetings are summarized on their own.",
    },
    {
      label: "The other side of the call",
      ok: blackHole,
      optional: true,
      detail:
        blackHole === true
          ? "BlackHole is installed, so calls are recorded on their own channel."
          : blackHole === false
            ? "BlackHole isn't showing up. Install it (brew install blackhole-2ch), restart the browser, and route your call app's sound to it. Without it only your microphone is recorded."
            : "Record once (and allow the microphone) so the browser can list its inputs; then this checks for BlackHole.",
    },
    {
      label: "Notes in Obsidian",
      ok: vault === "Unknown" ? null : true,
      optional: true,
      detail:
        vault === "Unknown"
          ? "The sync job hasn't reported yet. It copies notes into your Ollo folder; open its notes folder as an Obsidian vault."
          : vault === "NotSetUp"
            ? "Notes are arriving in your vault. Add a GitHub remote to it if you want them synced and shared."
            : "Notes are arriving in your vault, and it syncs with GitHub.",
    },
    {
      label: "Your first meeting",
      ok: data.meetings.length > 0,
      detail: data.meetings.length > 0 ? "You have meetings. You're set." : "Press Record, or drop an audio file anywhere on this page.",
    },
  ];
  const done = checks.filter((c) => c.ok).length;
  return (
    <section className="setup" aria-label="Setup">
      <div className="section-head">
        <h2>
          Getting set up <span className="muted">{done} of {checks.length}</span>
        </h2>
        <button
          className="icon"
          aria-label="Hide the setup checklist"
          onClick={() => {
            dismiss(true);
            onClose();
          }}
        >
          ×
        </button>
      </div>
      <ul>
        {checks.map((c) => (
          <li key={c.label} className={c.ok ? "ok" : c.ok === false ? "bad" : "wait"}>
            <span className="setup-mark" aria-hidden>
              {c.ok ? "✓" : c.ok === false ? "!" : "…"}
            </span>
            <div>
              <strong>{c.label}</strong>
              {c.optional && <span className="muted small"> optional</span>}
              <p className="muted small">{c.detail}</p>
            </div>
          </li>
        ))}
      </ul>
    </section>
  );
}

export function showSetupAgain() {
  dismiss(false);
}
