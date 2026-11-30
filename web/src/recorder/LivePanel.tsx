import { useEffect, useRef } from "react";
import type { LiveLink } from "./live";

/** The words of the call as they are said: yours and the call's, a second or two behind. */
export function LivePanel({ link, recording, onDismiss }: { link: LiveLink; recording: boolean; onDismiss: () => void }) {
  const list = useRef<HTMLOListElement>(null);
  const pinned = useRef(true);

  // Follows the newest line unless you have scrolled up to read.
  useEffect(() => {
    const el = list.current;
    if (el && pinned.current) el.scrollTop = el.scrollHeight;
  }, [link.lines.length]);

  const status =
    link.state === "Opening"
      ? "Connecting…"
      : link.state === "Streaming"
        ? "Live"
        : link.state === "Closing"
          ? "Finishing the last words…"
          : link.state === "Lost"
            ? (link.reason ?? "Live text stopped.")
            : "Ended. The full transcript, with each speaker, comes once it's uploaded.";

  return (
    <section className="live" aria-label="Live transcript">
      <header className="live-head">
        <h2>
          {link.state === "Streaming" && <span className="live-dot" aria-hidden />}
          Live transcript
        </h2>
        <span className={`live-status${link.state === "Lost" ? " bad" : ""}`}>{status}</span>
        {!recording && (
          <button className="icon" aria-label="Close the live transcript" onClick={onDismiss}>
            ×
          </button>
        )}
      </header>
      <ol
        className="live-lines"
        ref={list}
        aria-live="polite"
        onScroll={(e) => {
          const el = e.currentTarget;
          pinned.current = el.scrollHeight - el.scrollTop - el.clientHeight < 40;
        }}
      >
        {link.lines.length === 0 && <li className="muted live-empty">Words show up here a moment after each person finishes a sentence.</li>}
        {link.lines.map((l) => (
          <li key={l.index} className={`live-line${l.speaker === "You" ? " you" : ""}`}>
            <span className="live-time">{clock(l.start)}</span>
            <span className="live-speaker">{l.speaker}</span>
            <span className="live-text">{l.text}</span>
          </li>
        ))}
      </ol>
    </section>
  );
}

function clock(seconds: number): string {
  const t = Math.floor(seconds);
  const m = Math.floor(t / 60);
  const s = t % 60;
  return `${m}:${String(s).padStart(2, "0")}`;
}
