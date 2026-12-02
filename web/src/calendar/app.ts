// The Mac app's side of the calendar: asking it for the event happening now, and hearing its answer.
import { inApp } from "../key";
import { parseEvent, readStore, writeStore, type CalendarEvent, type Store } from "./event";

declare global {
  interface Window {
    /** From the Mac app: the calendar event happening now, or null (mac/Sources/Ollo/MainWindow.swift). */
    olloCalendarNow?: (event: unknown) => void;
  }
}

type Listener = (event: CalendarEvent | null) => void;
const listeners = new Set<Listener>();

/** Hears each answer from the app; returns the function that stops listening. */
export function onCalendarNow(listener: Listener): () => void {
  if (inApp() && !window.olloCalendarNow) {
    window.olloCalendarNow = (raw) => {
      const event = parseEvent(raw);
      for (const l of [...listeners]) l(event);
    };
  }
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** Asks the app for the event happening now; the answer comes to onCalendarNow. Nothing in a browser. */
export function askCalendarNow(): void {
  if (inApp()) window.webkit?.messageHandlers?.ollo?.postMessage({ calendarNow: true });
}

// --- The page's own storage, for what is kept with recordings and meetings ---

const CHANGED = "ollo:calendar-kept";

function storage(): Storage | null {
  try {
    return window.localStorage;
  } catch {
    return null;
  }
}

export function loadKept(): Store {
  return readStore(storage());
}

/** Changes what is kept, and tells the page's hooks (useMeetingEvent) to read it again. */
export function updateKept(change: (store: Store) => void): void {
  const store = loadKept();
  change(store);
  writeStore(storage(), store);
  window.dispatchEvent(new Event(CHANGED));
}

export function onKeptChanged(run: () => void): () => void {
  window.addEventListener(CHANGED, run);
  return () => window.removeEventListener(CHANGED, run);
}

/** A discarded meeting's event goes with it. */
export function forgetMeetingEvent(sha256: string): void {
  updateKept((s) => {
    delete s.meetings[sha256];
  });
}
