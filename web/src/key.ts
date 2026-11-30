// The user key, kept in this browser's storage for 127.0.0.1:5400. Storage can be unavailable (private window,
// blocked site data), so every access is guarded and the page then just asks again.
const STORAGE = "ollo.userKey";

// The key in use this visit, for the one call that is not GraphQL (the recorder's upload).
let current: string | null = null;

export function sessionKey(): string | null {
  return current;
}

export function useKeyForSession(key: string | null): void {
  current = key;
}

export function readKey(): string | null {
  try {
    return window.localStorage.getItem(STORAGE);
  } catch {
    return null;
  }
}

export function saveKey(key: string): void {
  try {
    window.localStorage.setItem(STORAGE, key);
  } catch {
    // Not remembered; it works for this visit.
  }
}

export function forgetKey(): void {
  current = null;
  try {
    window.localStorage.removeItem(STORAGE);
  } catch {
    // Nothing to forget.
  }
}
