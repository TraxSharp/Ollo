// Browser notifications when a meeting is ready, so the tab needn't be watched. Off until turned on in Settings.
import { title, type Meeting } from "./format";

const KEY = "ollo.notify";

export function notifySupported(): boolean {
  return typeof window !== "undefined" && "Notification" in window;
}

export function notifyOn(): boolean {
  try {
    return notifySupported() && Notification.permission === "granted" && window.localStorage.getItem(KEY) === "on";
  } catch {
    return false;
  }
}

/** Turns notifications on (asking the browser first) or off; the answer is whether they are on now. */
export async function setNotify(on: boolean): Promise<boolean> {
  if (!notifySupported()) return false;
  if (on && Notification.permission !== "granted" && (await Notification.requestPermission()) !== "granted") return false;
  try {
    window.localStorage.setItem(KEY, on ? "on" : "off");
  } catch {
    // Not remembered past this visit.
  }
  return notifyOn();
}

/** What a meeting moving to this state is worth telling, or null. */
function message(state: string): string | null {
  switch (state) {
    case "Summarized":
      return "Summary ready";
    case "Transcribed":
      return "Transcript ready";
    case "TranscribeFailed":
      return "Transcription failed";
    case "SummarizeFailed":
      return "Summary failed";
    default:
      return null;
  }
}

/** Compares the meetings with their states last time, and notifies for each that moved on while the tab was hidden. */
export function notifyChanges(before: Map<string, string>, meetings: Meeting[], onOpen: (sha: string) => void): void {
  if (!notifyOn() || document.visibilityState === "visible") return;
  for (const m of meetings) {
    const was = before.get(m.sha256);
    if (!was || was === m.state) continue;
    const what = message(m.state);
    if (!what) continue;
    const n = new Notification(`${what}: ${title(m)}`, { body: m.gist ?? undefined, tag: m.sha256, icon: "/favicon.svg" });
    n.onclick = () => {
      window.focus();
      onOpen(m.sha256);
      n.close();
    };
  }
}
