// A meeting's kept recording (Ollo__KeepAudio=true), fetched with the key and played from memory.
import { useEffect, useState } from "react";
import { sessionKey } from "./key";

export type Audio = { state: "idle" | "loading" | "ready" | "none" | "error"; url: string | null; error: string | null };

export function useMeetingAudio(sha256: string, wanted: boolean): Audio {
  const [audio, setAudio] = useState<Audio>({ state: "idle", url: null, error: null });
  useEffect(() => {
    if (!wanted) return;
    let url: string | null = null;
    let live = true;
    setAudio({ state: "loading", url: null, error: null });
    void (async () => {
      try {
        const response = await fetch(`/recordings/${sha256}/audio`, { headers: { "X-Api-Key": sessionKey() ?? "" } });
        if (response.status === 404) return live && setAudio({ state: "none", url: null, error: null });
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        url = URL.createObjectURL(await response.blob());
        if (live) setAudio({ state: "ready", url, error: null });
      } catch (e) {
        if (live) setAudio({ state: "error", url: null, error: e instanceof Error ? e.message : String(e) });
      }
    })();
    return () => {
      live = false;
      if (url) URL.revokeObjectURL(url);
    };
  }, [sha256, wanted]);
  return audio;
}
