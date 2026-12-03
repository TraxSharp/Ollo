// The user key. In a browser it is kept in this tab's session storage for the server's origin, so it is gone when the
// tab closes rather than left for whatever answers at this address later. Storage can be unavailable (private window,
// blocked site data), so every access is guarded and the page then just asks again. Pages before this kept it in local
// storage: it is moved once, and deleted there.
// In the Mac app (mac/), the app hands over the key it keeps for this Mac (made fresh, from the macOS Keychain, from
// a command such as a password manager's, or typed when it asks) as window.olloApp before this page runs; it is never stored here,
// since the app already keeps it.
const STORAGE = "ollo.userKey";

declare global {
  interface Window {
    /** From the Mac app: the key, and whether it can record what this Mac plays (recorder/capture.ts). */
    olloApp?: { readonly userKey?: string; readonly systemAudio?: boolean };
    webkit?: { messageHandlers?: { ollo?: { postMessage: (message: unknown) => void } } };
  }
}

/** Tells the Mac app something about the page (whether it is recording); nothing in a browser. */
export function tellApp(message: { recording: boolean; muted: boolean }): void {
  if (inApp()) window.webkit?.messageHandlers?.ollo?.postMessage(message);
}

/** Tells the Mac app the page's sync request has landed, so its sync job can run now; nothing in a browser. */
export function tellAppSyncRequested(): void {
  if (inApp()) window.webkit?.messageHandlers?.ollo?.postMessage({ syncRequested: true });
}

/** Tells the Mac app how the vault's sync is going, for its Settings → Notes & Sync; nothing in a browser. */
export function tellAppVault(vault: { state: string; autoSync: boolean; syncedAt: string | null }): void {
  if (inApp()) window.webkit?.messageHandlers?.ollo?.postMessage({ vault });
}

/** What the page can ask the Mac app to do: open one of its Settings tabs, or a place on the Mac. Nothing else. */
export type AppAction =
  | "settings.general"
  | "reload"
  | "settings.recording"
  | "settings.notes"
  | "settings.models"
  | "settings.calendar"
  | "settings.shortcuts"
  | "settings.storage"
  | "privacy.microphone"
  | "audio.midi"
  | "notes.reveal"
  | "notes.obsidian"
  | "privacy.audio"
  | "audio.allow";

export function askApp(action: AppAction): void {
  if (inApp()) window.webkit?.messageHandlers?.ollo?.postMessage({ action });
}

/** Whether the page is running inside the Ollo Mac app. */
export function inApp(): boolean {
  return typeof window !== "undefined" && window.olloApp !== undefined;
}

// The key in use this visit, for the one call that is not GraphQL (the recorder's upload).
let current: string | null = null;

export function sessionKey(): string | null {
  return current;
}

export function useKeyForSession(key: string | null): void {
  current = key;
}

/** What the address's #fragment carries from the Mac app's "Open in Browser", if anything: a one-time code. */
export type FromApp = { handoff: string } | null;

export function parseFragment(hash: string): FromApp {
  const handoff = /^#handoff=([A-Za-z0-9_-]{32,128})$/.exec(hash)?.[1];
  return handoff ? { handoff } : null;
}

/**
 * "Open in Browser" from the Mac app: a one-time code in the address's #fragment (never sent to the server), which the
 * server swaps once for the key. The code is dropped from the address before anything else happens. Null when the
 * address has none, or in the Mac app itself.
 */
export function takeHandoff(): string | null {
  if (inApp()) return null;
  const from = parseFragment(window.location.hash);
  if (!from) return null;
  window.history.replaceState(null, "", window.location.pathname + window.location.search);
  return from.handoff;
}

/** Swaps a handoff code for the key (a code works once, for a minute); null when the server no longer has it. */
export async function redeemHandoff(
  code: string,
  post: (url: string, init: RequestInit) => Promise<Response> = (url, init) => fetch(url, init),
): Promise<string | null> {
  const response = await post("/key-handoff/redeem", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ code }),
  });
  if (!response.ok) return null;
  const { key } = (await response.json().catch(() => ({}))) as { key?: unknown };
  if (typeof key !== "string" || !/^[A-Za-z0-9]{32,}$/.test(key)) return null;
  saveKey(key);
  return key;
}

export function readKey(): string | null {
  if (inApp()) return window.olloApp?.userKey ?? null;
  try {
    const kept = window.sessionStorage.getItem(STORAGE);
    if (kept) return kept;
  } catch {
    // Not available; look for an older page's copy.
  }
  return moveOldKey();
}

/** A key an older page kept in local storage, where it outlived the tab: moved to this tab's storage, and deleted. */
function moveOldKey(): string | null {
  let old: string | null;
  try {
    old = window.localStorage.getItem(STORAGE);
    window.localStorage.removeItem(STORAGE);
  } catch {
    return null;
  }
  if (old) saveKey(old);
  return old;
}

export function saveKey(key: string): void {
  if (inApp()) return;
  try {
    window.sessionStorage.setItem(STORAGE, key);
  } catch {
    // Not remembered; it works for this visit.
  }
}

export function forgetKey(): void {
  current = null;
  if (inApp()) return;
  for (const storage of ["sessionStorage", "localStorage"] as const)
    try {
      window[storage].removeItem(STORAGE);
    } catch {
      // Nothing to forget.
    }
}
