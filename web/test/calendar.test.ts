import { test } from "node:test";
import assert from "node:assert/strict";
import {
  attendeeNames,
  invitedNames,
  KEEP_MS,
  meetingTitle,
  parseEvent,
  readStore,
  STORE_KEY,
  suggestProject,
  writeStore,
  type CalendarEvent,
  type Store,
} from "../src/calendar/event.ts";

const EVENT: CalendarEvent = {
  title: "Weekly sync",
  start: "2026-12-02T14:00:00Z",
  end: "2026-12-02T14:30:00Z",
  attendees: [
    { name: "Dana Ruiz", email: "dana@example.com" },
    { name: "", email: "lee@example.com" },
  ],
  calendar: "Work",
  seriesId: "series-1",
};

test("takes the app's event, and nothing out of shape", () => {
  assert.deepEqual(parseEvent(EVENT), EVENT);
  assert.equal(parseEvent(null), null);
  assert.equal(parseEvent("Weekly sync"), null);
  assert.equal(parseEvent({ ...EVENT, start: "soon" }), null);
  assert.equal(parseEvent({ ...EVENT, title: 5 }), null);
  assert.equal(parseEvent({ ...EVENT, attendees: [{ name: "x" }] }), null);
  assert.equal(parseEvent({ ...EVENT, attendees: Array(101).fill({ name: "a", email: "" }) }), null);
  assert.equal(parseEvent({ ...EVENT, location: 3 }), null);
  assert.equal(parseEvent({ ...EVENT, title: "x".repeat(501) }), null);
  // Optional parts may be left out, or null.
  const { seriesId: _, ...oneOff } = EVENT;
  assert.deepEqual(parseEvent({ ...oneOff, location: null }), oneOff);
});

test("the meeting title is one line, at most 120 characters", () => {
  assert.equal(meetingTitle(EVENT), "Weekly sync");
  assert.equal(meetingTitle({ ...EVENT, title: " Plan\nreview\t " }), "Plan review");
  assert.equal(meetingTitle({ ...EVENT, title: "x".repeat(200) })?.length, 120);
  assert.equal(meetingTitle({ ...EVENT, title: "  " }), null);
});

test("people's names for Name speakers, from the name or the email, each once", () => {
  assert.deepEqual(attendeeNames(EVENT), ["Dana Ruiz", "lee"]);
  assert.deepEqual(invitedNames(EVENT), ["Dana Ruiz"], "the live checks get names only, never part of an address");
  assert.deepEqual(attendeeNames({ ...EVENT, attendees: [...EVENT.attendees, { name: "dana ruiz", email: "d2@example.com" }] }), ["Dana Ruiz", "lee"]);
  assert.deepEqual(attendeeNames({ ...EVENT, attendees: [{ name: "kim@example.com", email: "kim@example.com" }] }), ["kim"]);
  assert.deepEqual(attendeeNames(null), []);
});

const meeting = (sha256: string, title: string | null, projectKey: string | null, at: string) => ({
  sha256,
  title,
  projectKey,
  recordedAt: at,
  announcedAt: at,
});

test("suggests the project of the same series, else of the same title, the latest first", () => {
  const meetings = [
    meeting("a", "Weekly sync", "old", "2026-11-01T14:00:00Z"),
    meeting("b", "Weekly sync", "new", "2026-11-20T14:00:00Z"),
    meeting("c", "Renamed by hand", "series", "2026-11-10T14:00:00Z"),
    meeting("self", null, null, "2026-12-02T14:00:00Z"),
  ];
  const active = new Set(["old", "new", "series"]);
  const kept = { c: { event: EVENT, at: 0 } };
  assert.equal(suggestProject(EVENT, "self", meetings, kept, active), "series");
  assert.equal(suggestProject(EVENT, "self", meetings, {}, active), "new");
  assert.equal(suggestProject({ ...EVENT, title: "WEEKLY SYNC" }, "self", meetings, {}, active), "new");
  assert.equal(suggestProject({ ...EVENT, title: "Something else" }, "self", meetings, {}, active), null);
  // An archived project isn't suggested.
  assert.equal(suggestProject(EVENT, "self", meetings, {}, new Set(["old"])), "old");
});

/** A page's storage, in memory. */
function memory(): Storage & { items: Map<string, string> } {
  const items = new Map<string, string>();
  return {
    items,
    get length() {
      return items.size;
    },
    clear: () => items.clear(),
    getItem: (k) => items.get(k) ?? null,
    key: (i) => [...items.keys()][i] ?? null,
    removeItem: (k) => void items.delete(k),
    setItem: (k, v) => void items.set(k, String(v)),
  };
}

test("keeps events for 30 days, and nothing out of shape", () => {
  const storage = memory();
  const now = Date.parse("2026-12-02T15:00:00Z");
  const store: Store = {
    recordings: { r1: { event: EVENT, at: now } },
    meetings: { m1: { event: EVENT, at: now - 1000, titled: true, filled: true }, old: { event: EVENT, at: now - KEEP_MS - 1 } },
  };
  writeStore(storage, store);
  const back = readStore(storage, now);
  assert.deepEqual(back.recordings, store.recordings);
  assert.deepEqual(Object.keys(back.meetings), ["m1"]);
  assert.equal(back.meetings.m1.filled, true);

  storage.setItem(STORE_KEY, JSON.stringify({ meetings: { x: { event: { title: 1 }, at: now } } }));
  assert.deepEqual(readStore(storage, now), { recordings: {}, meetings: {} });
  storage.setItem(STORE_KEY, "{not json");
  assert.deepEqual(readStore(storage, now), { recordings: {}, meetings: {} });

  // Nothing left: nothing stays in storage.
  writeStore(storage, { recordings: {}, meetings: {} });
  assert.equal(storage.items.has(STORE_KEY), false);
});
