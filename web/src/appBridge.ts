// What the page asks the Mac app to do for the user, each on a press: share text through the macOS share picker, print
// the page, add tasks to Apple Reminders. In a browser none of these are offered, and the page uses window.print() and
// mailto: links instead. Links to things:, omnifocus:, todoist: and mailto: are opened by the Mac app itself, so they
// need nothing here.
import { inApp } from "./key";

declare global {
  interface Window {
    /** Called by the Mac app once it has added the reminders asked for, or couldn't. */
    olloRemindersDone?: (result: RemindersResult) => void;
  }
}

export type RemindersResult = { added: number } | { error: string };
export type Reminder = { title: string; notes?: string; due?: string };

function post(message: unknown): boolean {
  const handler = window.webkit?.messageHandlers?.ollo;
  if (!inApp() || !handler) return false;
  handler.postMessage(message);
  return true;
}

/** Opens the macOS share picker (Mail, Messages, Notes, AirDrop…) with this text; false outside the Mac app. */
export function share(title: string, text: string, url?: string): boolean {
  return post({ share: url ? { title, text, url } : { title, text } });
}

/** Prints the page from the Mac app, with its print stylesheet; outside it, the browser's own print. */
export function printPage(title: string): void {
  if (!post({ print: { title } })) window.print();
}

// Asking for access to Reminders the first time waits on the user, so allow a while.
const REMINDERS_WAIT_MS = 120_000;
let pending: ((r: RemindersResult) => void) | null = null;

/** Adds the items to Apple Reminders through the Mac app, and says how it went. */
export function addReminders(items: Reminder[], list?: string): Promise<RemindersResult> {
  if (!inApp()) return Promise.resolve({ error: "Apple Reminders works in the Ollo Mac app." });
  // One request at a time: an earlier one still waiting is answered as superseded.
  pending?.({ error: "Superseded by a newer request." });
  return new Promise((resolve) => {
    const timer = window.setTimeout(() => finish({ error: "The Mac app didn't answer. Is Ollo up to date?" }), REMINDERS_WAIT_MS);
    const finish = (r: RemindersResult) => {
      window.clearTimeout(timer);
      if (pending === finish) pending = null;
      resolve(r);
    };
    pending = finish;
    window.olloRemindersDone = (r) => pending?.(r);
    if (!post({ reminders: list ? { list, items } : { items } })) finish({ error: "Apple Reminders works in the Ollo Mac app." });
  });
}

/** What to tell the user once the Mac app has answered. */
export function remindersText(r: RemindersResult): string {
  if ("error" in r) return `Reminders: ${r.error}`;
  return r.added === 1 ? "Added 1 reminder" : `Added ${r.added} reminders`;
}
