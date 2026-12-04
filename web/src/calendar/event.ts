// The meeting a recording is of, from the calendars on the Mac (the Mac app's Settings → Calendar, off by default).
// The page asks the app with { calendarNow: true }; the app answers window.olloCalendarNow(event or null), and also
// calls it by itself when a recording starts. Nothing here runs in a browser: only the app has calendars.
//
// The event is kept in this page's own storage (the Mac's WebKit storage for Ollo), with the recording and then with
// its meeting, for 30 days: long enough to name the speakers and file the meeting. It never goes to the server,
// except the title, which becomes the meeting's when it has none, and, while it records, the title and the
// attendees' names (never their addresses) for the live checks' "meeting so far", held in memory with the recording.

/** A person invited to the event. */
export type Attendee = { name: string; email: string };

/** What the app sends (mac/Sources/Ollo/CalendarChoice.swift). */
export type CalendarEvent = {
  title: string;
  start: string;
  end: string;
  attendees: Attendee[];
  calendar: string;
  location?: string;
  /** The same for every occurrence of a repeating event. */
  seriesId?: string;
};

const MAX_TEXT = 500;
const MAX_ATTENDEES = 100;
/** The longest title the server takes (EntryLimits.Title). */
export const MAX_TITLE = 120;
/** The longest speaker name the server takes (EntryLimits.SpeakerName). */
export const MAX_SPEAKER = 60;

const text = (v: unknown, required = true): string | undefined | null => {
  if (v === undefined || v === null) return required ? null : undefined;
  return typeof v === "string" && v.length <= MAX_TEXT ? v : null;
};
const isDate = (v: unknown): v is string => typeof v === "string" && v.length <= 40 && !Number.isNaN(Date.parse(v));

/** The app's event, checked; null for null or anything out of shape. */
export function parseEvent(raw: unknown): CalendarEvent | null {
  if (!raw || typeof raw !== "object" || Array.isArray(raw)) return null;
  const r = raw as Record<string, unknown>;
  const title = text(r.title);
  const calendar = text(r.calendar);
  const location = text(r.location, false);
  const seriesId = text(r.seriesId, false);
  if (title == null || calendar == null || location === null || seriesId === null) return null;
  if (!isDate(r.start) || !isDate(r.end) || !Array.isArray(r.attendees) || r.attendees.length > MAX_ATTENDEES) return null;
  const attendees: Attendee[] = [];
  for (const a of r.attendees) {
    if (!a || typeof a !== "object") return null;
    const name = text((a as Record<string, unknown>).name);
    const email = text((a as Record<string, unknown>).email);
    if (name == null || email == null) return null;
    attendees.push({ name, email });
  }
  return {
    title,
    start: r.start,
    end: r.end,
    attendees,
    calendar,
    ...(location ? { location } : {}),
    ...(seriesId ? { seriesId } : {}),
  };
}

/** The event's title as a meeting title: one line, at most 120 characters; null when there's nothing left. */
export function meetingTitle(event: CalendarEvent): string | null {
  // eslint-disable-next-line no-control-regex
  const t = event.title.replace(/[\u0000-\u001f\u007f]+/g, " ").replace(/\s+/g, " ").trim();
  return t ? t.slice(0, MAX_TITLE).trim() : null;
}

/** The people's names for Name speakers: the name, or the email's local part, each once. */
export function attendeeNames(event: CalendarEvent | null): string[] {
  if (!event) return [];
  const seen = new Set<string>();
  const out: string[] = [];
  for (const a of event.attendees) {
    const name = (a.name.trim() && !a.name.includes("@") ? a.name.trim() : (a.email || a.name).split("@")[0].trim()).slice(0, MAX_SPEAKER);
    if (name && !seen.has(name.toLowerCase())) {
      seen.add(name.toLowerCase());
      out.push(name);
    }
  }
  return out;
}

/**
 * The names the live checks may read: only attendees' own names, each once; one with no name (or an address for a
 * name) is left out, so no part of an address goes to the server.
 */
export function invitedNames(event: CalendarEvent | null): string[] {
  if (!event) return [];
  const seen = new Set<string>();
  const out: string[] = [];
  for (const a of event.attendees) {
    const name = a.name.trim().slice(0, MAX_SPEAKER);
    if (name && !name.includes("@") && !seen.has(name.toLowerCase())) {
      seen.add(name.toLowerCase());
      out.push(name);
    }
  }
  return out;
}

// --- Keeping it, with the recording and then its meeting ---

/**
 * What is kept: the event, when it was kept, and for a meeting whether filling in its title was tried (`titled`) and
 * done (`filled`).
 */
export type Kept = { event: CalendarEvent; at: number; titled?: boolean; filled?: boolean };
export type Store = { recordings: Record<string, Kept>; meetings: Record<string, Kept> };

export const STORE_KEY = "ollo.calendar";
export const KEEP_MS = 30 * 24 * 3600 * 1000;

/** The kept events, without those older than 30 days. */
export function readStore(storage: Pick<Storage, "getItem"> | null, now = Date.now()): Store {
  let raw: unknown = null;
  try {
    raw = JSON.parse(storage?.getItem(STORE_KEY) ?? "null");
  } catch {
    raw = null;
  }
  const store: Store = { recordings: {}, meetings: {} };
  if (!raw || typeof raw !== "object") return store;
  for (const part of ["recordings", "meetings"] as const) {
    const entries = (raw as Record<string, unknown>)[part];
    if (!entries || typeof entries !== "object") continue;
    for (const [id, k] of Object.entries(entries as Record<string, unknown>)) {
      const kept = k as Partial<Kept> | null;
      const event = parseEvent(kept?.event);
      if (!event || typeof kept?.at !== "number" || now - kept.at > KEEP_MS) continue;
      store[part][id] = { event, at: kept.at, ...(kept.titled ? { titled: true } : {}), ...(kept.filled ? { filled: true } : {}) };
    }
  }
  return store;
}

export function writeStore(storage: Pick<Storage, "setItem" | "removeItem"> | null, store: Store): void {
  try {
    if (Object.keys(store.recordings).length + Object.keys(store.meetings).length === 0) storage?.removeItem(STORE_KEY);
    else storage?.setItem(STORE_KEY, JSON.stringify(store));
  } catch {
    // Not kept: the suggestions just don't come.
  }
}

/**
 * The project to suggest for a meeting of this event: the project of the latest earlier meeting of the same series,
 * or else of the latest one with the same title. Null when none of them is filed (or its project is archived).
 */
export function suggestProject(
  event: CalendarEvent,
  self: string,
  meetings: readonly { sha256: string; title: string | null; projectKey: string | null; recordedAt: string | null; announcedAt: string }[],
  kept: Record<string, Kept>,
  active: ReadonlySet<string>,
): string | null {
  const name = meetingTitle(event)?.toLowerCase() ?? null;
  const filed = meetings
    .filter((m) => m.sha256 !== self && m.projectKey && active.has(m.projectKey))
    .sort((a, b) => Date.parse(b.recordedAt ?? b.announcedAt) - Date.parse(a.recordedAt ?? a.announcedAt));
  if (event.seriesId) {
    const same = filed.find((m) => kept[m.sha256]?.event.seriesId === event.seriesId);
    if (same) return same.projectKey;
  }
  if (!name) return null;
  return filed.find((m) => m.title?.trim().toLowerCase() === name)?.projectKey ?? null;
}
