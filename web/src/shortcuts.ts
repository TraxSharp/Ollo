// Keyboard shortcuts for the whole page. None fires while typing in a field, and none uses a modifier key.
import { useEffect, useRef } from "react";

export type ShortcutId = "search" | "ask" | "views" | "record" | "mute" | "note" | "step" | "escape" | "help";

export interface Shortcut {
  id: ShortcutId;
  keys: string[];
  what: string;
  /** The button on the page that does the same, for anyone not using the keyboard. */
  button: string;
  group: "Anywhere" | "While recording" | "With a meeting open";
}

/** Every shortcut, once: the cheatsheet and the buttons' hover hints are both made from this. */
export const SHORTCUTS: Shortcut[] = [
  { id: "search", keys: ["/"], what: "Search everything, transcripts too", button: "The search box at the top of Home and Meetings", group: "Anywhere" },
  { id: "ask", keys: ["a"], what: "Ask your meetings a question", button: "Ask, in the sidebar", group: "Anywhere" },
  { id: "views", keys: ["1", "2", "3", "4", "5"], what: "Home, Meetings, Action items, Decisions, Ask", button: "The views at the top of the sidebar", group: "Anywhere" },
  { id: "record", keys: ["r"], what: "Record, or stop recording", button: "Record and Stop, top of the sidebar", group: "Anywhere" },
  { id: "help", keys: ["?"], what: "Show this cheatsheet", button: "Shortcuts, at the foot of the sidebar", group: "Anywhere" },
  { id: "mute", keys: ["m"], what: "Mute or unmute yourself (the call still records)", button: "Mute me, in the live view", group: "While recording" },
  { id: "note", keys: ["n"], what: "Write a note at this moment, such as a link", button: "Note, in the live view", group: "While recording" },
  { id: "step", keys: ["j", "k"], what: "Next and previous meeting", button: "‹ and › at the top of the meeting", group: "With a meeting open" },
  { id: "escape", keys: ["Esc"], what: "Back from the meeting, close a dialog, or clear the search", button: "The back link above the meeting, × on the dialog or the search box", group: "With a meeting open" },
];

/** " (R)": the shortcut for a button's hover text. */
export function keyHint(id: ShortcutId): string {
  const s = SHORTCUTS.find((x) => x.id === id);
  return s ? ` (${s.keys.map((k) => (k.length === 1 ? k.toUpperCase() : k)).join(" / ")})` : "";
}

/**
 * Commands from the Mac app (mac/): its global shortcuts, menu bar items and ollo:// links reach the page as an
 * `ollo:command` event whose detail names one, and run the same action as the key or button. Sync is passed on as
 * SYNC_EVENT, which the Sync control answers.
 */
export const APP_COMMAND = "ollo:command";
export const SYNC_EVENT = "ollo:sync";
/** The app's Settings window also opens places in the page: the setup checklist, the word corrections and the meeting types. */
export type AppCommand = "record" | "mute" | "note" | "search" | "ask" | "sync" | "setup" | "corrections" | "types" | "autosync-on" | "autosync-off";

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
  setup: () => void;
  corrections: () => void;
  types: () => void;
  /** The Mac app's Settings → Notes & Sync: syncing on its own, on or off (the server keeps the setting). */
  autoSync: (on: boolean) => void;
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
    const onCommand = (e: Event) => {
      const a = ref.current;
      const run: Record<AppCommand, () => void> = {
        record: a.record,
        mute: a.mute,
        note: a.note,
        search: a.search,
        ask: a.ask,
        sync: () => window.dispatchEvent(new Event(SYNC_EVENT)),
        setup: a.setup,
        corrections: a.corrections,
        types: a.types,
        "autosync-on": () => a.autoSync(true),
        "autosync-off": () => a.autoSync(false),
      };
      const id = (e as CustomEvent<unknown>).detail;
      if (typeof id === "string" && id in run) run[id as AppCommand]();
    };
    window.addEventListener("keydown", onKey);
    window.addEventListener(APP_COMMAND, onCommand);
    return () => {
      window.removeEventListener("keydown", onKey);
      window.removeEventListener(APP_COMMAND, onCommand);
    };
  }, []);
}
