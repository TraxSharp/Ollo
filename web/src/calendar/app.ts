// The Mac app's side of the calendar: asking it for the event happening now, and hearing its answer.
import { inApp } from "../key";
import { parseEvent, readStore, writeStore, type CalendarEvent, type Store } from "./event";

declare global {
  interface Window {
    /** From the Mac app: the calendar event happening now, or null (mac/Sources/Ollo/MainWindow.swift). */
    olloCalendarNow?: (event: unknown) => void;
    /** From the Mac app: the next calendar event (one just started, or the next within 12 hours), or null. */
    olloCalendarNext?: (event: unknown) => void;
  }
}

type Listener = (event: CalendarEvent | null) => void;
const listeners = new Set<Listener>();
/** The app's last answer, for a listener that starts just after it came (the live view opens a moment after Record). */
let lastNow: { event: CalendarEvent | null; at: number } | null = null;

/**
 * Hears each answer from the app; returns the function that stops listening. With `replay`, the last answer too, if it
 * came in the past 30 seconds.
 */
export function onCalendarNow(listener: Listener, replay = false): () => void {
  if (inApp() && !window.olloCalendarNow) {
    window.olloCalendarNow = (raw) => {
      const event = parseEvent(raw);
      lastNow = { event, at: Date.now() };
      for (const l of [...listeners]) l(event);
    };
  }
  listeners.add(listener);
  const recent = replay && lastNow && Date.now() - lastNow.at < 30_000 ? lastNow.event : null;
  if (recent) queueMicrotask(() => listeners.has(listener) && listener(recent));
  return () => listeners.delete(listener);
}

/** Asks the app for the event happening now; the answer comes to onCalendarNow. Nothing in a browser. */
export function askCalendarNow(): void {
  if (inApp()) window.webkit?.messageHandlers?.ollo?.postMessage({ calendarNow: true });
}

const nextListeners = new Set<Listener>();
/** The app's last answer, so Home shows the event at once when it opens again, before the app answers anew. */
let lastNext: { event: CalendarEvent | null; at: number } | null = null;

/** Hears each answer to askCalendarNext, and the last one if it came in the past 2 minutes; returns the function that stops listening. */
export function onCalendarNext(listener: Listener): () => void {
  if (inApp() && !window.olloCalendarNext) {
    window.olloCalendarNext = (raw) => {
      const event = parseEvent(raw);
      lastNext = { event, at: Date.now() };
      for (const l of [...nextListeners]) l(event);
    };
  }
  nextListeners.add(listener);
  const recent = lastNext && Date.now() - lastNext.at < 120_000 ? lastNext.event : null;
  if (recent) queueMicrotask(() => nextListeners.has(listener) && listener(recent));
  return () => nextListeners.delete(listener);
}

/** Asks the app for the next event, for Home; the answer comes to onCalendarNext. Nothing in a browser. */
export function askCalendarNext(): void {
  if (inApp()) window.webkit?.messageHandlers?.ollo?.postMessage({ calendarNext: true });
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
