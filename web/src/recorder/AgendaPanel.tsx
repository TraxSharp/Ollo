import { useEffect, useRef, useState } from "react";
import { askCalendarNow, onCalendarNow } from "../calendar/app";
import { Logo } from "../Logo";
import type { LiveAgendaView } from "./agenda";
import { current, readLive, setAgenda } from "./agendaApi";
import { AgendaView } from "./AgendaView";
import type { LiveAnswer } from "./live";

/** Whether the page was opened as the live agenda alone (`/?view=live-panel`), as the Mac app's floating panel loads it. */
export function isAgendaPanel(search: string = window.location.search): boolean {
  return new URLSearchParams(search).get("view") === "live-panel";
}

const FOLLOW_MS = 3000;
const READ_MS = 2000;

interface Followed {
  id: string;
  agenda: LiveAgendaView | null;
  ended: boolean;
  /** Lines read so far, and the newest one's end (for "Catch me up"). */
  seen: number;
  lastEnd: number;
}

/**
 * The live agenda alone, about 360 px wide, for a second window beside the call (the Mac app's floating panel, or a
 * browser window): it follows the recording in progress (GET /live/current) and reads its agenda every two seconds.
 * Without one it waits; after Stop it keeps the last agenda until the next recording starts. It never takes focus or
 * makes a sound: j or ↓ moves into the items once you press it.
 */
export function AgendaPanel() {
  const [followed, setFollowed] = useState<Followed | null>(null);
  const ref = useRef<Followed | null>(null);
  ref.current = followed;

  // Which recording: the one in progress now; a new one replaces the last.
  useEffect(() => {
    let live = true;
    const follow = async () => {
      const id = await current().catch(() => null);
      if (!live || !id || ref.current?.id === id) return;
      setFollowed({ id, agenda: null, ended: false, seen: 0, lastEnd: 0 });
      askCalendarNow();
    };
    void follow();
    const timer = window.setInterval(() => void follow(), FOLLOW_MS);
    return () => {
      live = false;
      window.clearInterval(timer);
    };
  }, []);

  // Its agenda, and how far its lines go.
  const id = followed?.id ?? null;
  useEffect(() => {
    if (!id) return;
    let live = true;
    const read = async () => {
      const at = ref.current;
      if (!at || at.id !== id) return;
      const answer = await readLive(id, at.seen).catch(() => null);
      if (!live || ref.current?.id !== id || answer === null) return;
      if (answer === "gone") setFollowed((f) => (f && f.id === id ? { ...f, ended: true } : f));
      else take(answer);
    };
    void read();
    const timer = window.setInterval(() => void read(), READ_MS);
    return () => {
      live = false;
      window.clearInterval(timer);
    };
  }, [id]);

  // The calendar event's end, from the Mac app: the last five minutes emphasise what's not discussed yet.
  useEffect(
    () =>
      onCalendarNow((event) => {
        const at = ref.current;
        if (at && event?.end) void setAgenda(at.id, { endsAt: new Date(event.end).toISOString() }).then((a) => a && take(a)).catch(() => undefined);
      }),
    [],
  );

  // j or ↓ with nothing focused steps into the items; nothing moves focus on its own.
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (document.activeElement !== document.body || e.metaKey || e.ctrlKey || e.altKey) return;
      if (e.key !== "j" && e.key !== "ArrowDown") return;
      const first = document.querySelector<HTMLElement>(".agenda [data-item]");
      if (!first) return;
      first.focus();
      e.preventDefault();
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  function take(answer: LiveAnswer) {
    setFollowed((f) => {
      if (!f) return f;
      const lines = answer.lines ?? [];
      const last = lines.at(-1);
      return {
        ...f,
        agenda: answer.agenda ?? f.agenda,
        ended: answer.ended ?? f.ended,
        seen: last ? Math.max(f.seen, last.index + 1) : f.seen,
        lastEnd: last ? Math.max(f.lastEnd, last.end) : f.lastEnd,
      };
    });
  }

  return (
    <main className="agenda-panel">
      <header className="agenda-panel-head">
        <Logo height={18} />
        <span className="live-status">
          {!followed ? "Waiting for a recording…" : followed.ended ? "Ended. Waiting for the next recording…" : "Live"}
        </span>
      </header>
      {followed ? (
        followed.agenda ? (
          <AgendaView id={followed.id} agenda={followed.agenda} lastEnd={followed.lastEnd} onAnswer={take} ended={followed.ended} />
        ) : (
          <p className="muted small">Reading the agenda…</p>
        )
      ) : (
        <p className="muted agenda-waiting">The live agenda shows here while Ollo records a meeting.</p>
      )}
    </main>
  );
}
