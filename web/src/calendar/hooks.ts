// The calendar's hooks: the event for the Brief, the event kept with each recording and its meeting, and the title
// a new meeting takes from it.
import { useEffect, useRef, useState } from "react";
import { editMeeting } from "../trax/index.g";
import type { Meeting } from "../format";
import { context } from "../recorder/machine";
import type { Recorder } from "../recorder/useRecorder";
import { inApp } from "../key";
import { askCalendarNext, askCalendarNow, loadKept, onCalendarNext, onCalendarNow, onKeptChanged, updateKept } from "./app";
import { meetingTitle, type CalendarEvent, type Kept } from "./event";

/** The event happening now, asked for when `active` turns true (the Brief is shown); null when there's none. */
export function useCalendarNow(active: boolean): CalendarEvent | null {
  const [event, setEvent] = useState<CalendarEvent | null>(null);
  useEffect(() => {
    if (!active || !inApp()) return;
    // The answer to Record's own ask may have come just before this (the live view opens a moment after Record).
    const stop = onCalendarNow(setEvent, true);
    askCalendarNow();
    return stop;
  }, [active]);
  return event;
}

/**
 * The next event, for Home, in the Mac app with its calendar on: asked when Home shows and every minute after; null
 * when there's none (or in a browser, or with the calendar off).
 */
export function useCalendarNext(active: boolean): CalendarEvent | null {
  const [event, setEvent] = useState<CalendarEvent | null>(null);
  useEffect(() => {
    if (!active || !inApp()) return;
    const stop = onCalendarNext(setEvent);
    askCalendarNext();
    const timer = window.setInterval(askCalendarNext, 60_000);
    return () => {
      stop();
      window.clearInterval(timer);
    };
  }, [active]);
  return event;
}

/** What is kept for this meeting, if anything; read again whenever it changes. */
export function useMeetingEvent(sha256: string): Kept | null {
  const [kept, setKept] = useState<Kept | null>(() => loadKept().meetings[sha256] ?? null);
  useEffect(() => {
    const read = () => setKept(loadKept().meetings[sha256] ?? null);
    read();
    return onKeptChanged(read);
  }, [sha256]);
  return kept;
}

/** Everything kept for meetings, for suggesting a project from the same series. */
export function useKeptMeetings(): Record<string, Kept> {
  const [all, setAll] = useState(() => loadKept().meetings);
  useEffect(() => onKeptChanged(() => setAll(loadKept().meetings)), []);
  return all;
}

/**
 * In the Mac app, with the calendar on: the event of each recording, kept from when it starts, moved to its meeting
 * once the app has it, and the meeting's title filled in from it while it has none. `meetings` is null until the
 * timeline has loaded.
 */
export function useCalendarRecordings(recorder: Recorder, meetings: Meeting[] | null, onChanged: () => Promise<void>): void {
  const liveId = recorder.live ? context(recorder.live).id : null;
  const liveRef = useRef<string | null>(null);
  liveRef.current = liveId;

  // A recording starts: the app sends the event by itself, and the page asks too (whichever comes first counts).
  useEffect(() => {
    if (!liveId || !inApp()) return;
    const stop = onCalendarNow((event) => {
      const id = liveRef.current;
      if (!event || !id) return;
      updateKept((s) => {
        s.recordings[id] = { event, at: Date.now() };
      });
    });
    askCalendarNow();
    return stop;
  }, [liveId]);

  // The app has the recording (it has a hash): its event goes with the meeting.
  const hashes = recorder.recordings.map((r) => `${context(r).id}:${context(r).sha256 ?? ""}`).join();
  useEffect(() => {
    const kept = loadKept();
    const moves = recorder.recordings
      .map((r) => context(r))
      .filter((c) => c.sha256 && kept.recordings[c.id]);
    if (moves.length === 0) return;
    updateKept((s) => {
      for (const c of moves) {
        const k = s.recordings[c.id];
        if (k && c.sha256) s.meetings[c.sha256] = { event: k.event, at: k.at };
        delete s.recordings[c.id];
      }
    });
  }, [hashes]);

  // A meeting without a title takes the event's, once. Meetings gone from the timeline lose their event.
  const filling = useRef(new Set<string>());
  useEffect(() => {
    if (!meetings) return;
    const kept = loadKept().meetings;
    const shown = new Map(meetings.map((m) => [m.sha256, m]));
    const gone = Object.entries(kept).filter(([sha, k]) => !shown.has(sha) && Date.now() - k.at > 3600_000);
    if (gone.length) updateKept((s) => gone.forEach(([sha]) => delete s.meetings[sha]));
    for (const [sha, k] of Object.entries(kept)) {
      const m = shown.get(sha);
      const title = meetingTitle(k.event);
      if (!m || k.titled || filling.current.has(sha)) continue;
      if (m.title || !title) {
        updateKept((s) => s.meetings[sha] && (s.meetings[sha].titled = true));
        continue;
      }
      filling.current.add(sha);
      void editMeeting({ sha256: sha, title, recordedAt: m.recordedAt, projectKey: m.projectKey, tags: m.tags, notes: m.notes })
        .then(async (answer) => {
          if (answer?.output?.problem) return;
          updateKept((s) => s.meetings[sha] && (s.meetings[sha].filled = true));
          await onChanged();
        })
        .catch(() => undefined)
        .finally(() => {
          // Tried once: a problem (the meeting moved on, say) leaves the title to you.
          updateKept((s) => s.meetings[sha] && (s.meetings[sha].titled = true));
          filling.current.delete(sha);
        });
    }
  }, [meetings]);
}
