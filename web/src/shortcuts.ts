// Keyboard shortcuts for the whole page. None fires while typing in a field, and none uses a modifier key.
import { useEffect, useRef } from "react";

export const SHORTCUTS: [string, string][] = [
  ["/", "Search"],
  ["a", "Ask your meetings"],
  ["r", "Record, or stop recording"],
  ["m", "While recording: mute or unmute yourself"],
  ["n", "While recording: write a note at this moment"],
  ["j k", "Next and previous meeting"],
  ["Esc", "Close the meeting, or clear the search"],
  ["1 2 3 4 5", "Timeline, Notes, Action items, Tags, Decisions"],
  ["?", "Show these shortcuts"],
];

export type ShortcutActions = {
  search: () => void;
  ask: () => void;
  record: () => void;
  mute: () => void;
  note: () => void;
  step: (by: 1 | -1) => void;
  escape: () => void;
  view: (n: number) => void;
  help: () => void;
};

function typing(target: EventTarget | null): boolean {
  const el = target as HTMLElement | null;
  if (!el) return false;
  return el.isContentEditable || ["INPUT", "TEXTAREA", "SELECT"].includes(el.tagName);
}

export function useShortcuts(actions: ShortcutActions): void {
  const ref = useRef(actions);
  ref.current = actions;
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.metaKey || e.ctrlKey || e.altKey || e.defaultPrevented) return;
      const a = ref.current;
      if (e.key === "Escape") {
        // In a field, Escape first leaves it.
        if (typing(e.target)) (e.target as HTMLElement).blur();
        a.escape();
        return;
      }
      if (typing(e.target) || document.querySelector("[role=dialog][aria-modal=true]")) return;
      const run: Record<string, () => void> = {
        "/": a.search,
        a: a.ask,
        r: a.record,
        m: a.mute,
        n: a.note,
        j: () => a.step(1),
        k: () => a.step(-1),
        "?": a.help,
      };
      const fn = run[e.key] ?? (/^[1-5]$/.test(e.key) ? () => a.view(Number(e.key)) : null);
      if (!fn) return;
      e.preventDefault();
      fn();
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);
}
