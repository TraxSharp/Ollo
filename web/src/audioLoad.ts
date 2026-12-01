// Fetching a meeting's kept recording into a Blob URL, and letting go of it: useMeetingAudio (audio.ts) runs one load
// per meeting it shows, and cancels it when the panel closes or moves on, whether or not the download has finished.

export type Audio = { state: "idle" | "loading" | "ready" | "none" | "error"; url: string | null; error: string | null };

export interface AudioLoadDeps {
  fetch(url: string, init: RequestInit): Promise<Response>;
  createObjectURL(blob: Blob): string;
  revokeObjectURL(url: string): void;
}

/** Starts the download and reports how it goes; the function it returns stops it and frees what it holds. */
export function loadAudio(sha256: string, key: string, onState: (audio: Audio) => void, deps: AudioLoadDeps): () => void {
  const abort = new AbortController();
  let url: string | null = null;
  let live = true;
  onState({ state: "loading", url: null, error: null });
  void (async () => {
    try {
      const response = await deps.fetch(`/recordings/${sha256}/audio`, { headers: { "X-Api-Key": key }, signal: abort.signal });
      if (response.status === 404) return live && onState({ state: "none", url: null, error: null });
      if (!response.ok) throw new Error(`HTTP ${response.status}`);
      const blob = await response.blob();
      // Cancelled while the bytes came in: no URL, so nothing keeps the recording in memory.
      if (!live) return;
      url = deps.createObjectURL(blob);
      onState({ state: "ready", url, error: null });
    } catch (e) {
      if (live) onState({ state: "error", url: null, error: e instanceof Error ? e.message : String(e) });
    }
  })();
  return () => {
    live = false;
    abort.abort();
    if (url) deps.revokeObjectURL(url);
    url = null;
  };
}
