// The user key. In a browser it is kept in this browser's storage for the server's origin. Storage can be unavailable
// (private window, blocked site data), so every access is guarded and the page then just asks again.
// In the Mac app (mac/), the app hands over the key it keeps for this Mac (made fresh, from the macOS Keychain, from
// 1Password, or typed into its Settings → General) as window.olloApp before this page runs; it is never stored here,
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

/** What the address's #fragment carries from the Mac app's "Open in Browser", if anything. */
export type FromApp = { key: string } | { handoff: string } | null;

export function parseFragment(hash: string): FromApp {
  const key = /^#key=([A-Za-z0-9]{32,})$/.exec(hash)?.[1];
  if (key) return { key };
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
  if (!from || !("handoff" in from)) return null;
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
  // From an older Mac app's "Open in Browser": the key itself in the #fragment. It's taken, kept like a typed one,
  // and dropped from the address.
  const from = parseFragment(window.location.hash);
  if (from && "key" in from) {
    window.history.replaceState(null, "", window.location.pathname + window.location.search);
    saveKey(from.key);
    return from.key;
  }
  try {
    return window.localStorage.getItem(STORAGE);
  } catch {
    return null;
  }
}

export function saveKey(key: string): void {
  if (inApp()) return;
  try {
    window.localStorage.setItem(STORAGE, key);
  } catch {
    // Not remembered; it works for this visit.
  }
}

export function forgetKey(): void {
  current = null;
  if (inApp()) return;
  try {
    window.localStorage.removeItem(STORAGE);
  } catch {
    // Nothing to forget.
  }
}
