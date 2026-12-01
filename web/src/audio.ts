// A meeting's kept recording (Ollo__KeepAudio=true), fetched with the key and played from memory.
import { useEffect, useState } from "react";
import { loadAudio, type Audio } from "./audioLoad";
import { sessionKey } from "./key";

export function useMeetingAudio(sha256: string, wanted: boolean): Audio {
  const [audio, setAudio] = useState<Audio>({ state: "idle", url: null, error: null });
  useEffect(() => {
    if (!wanted) return;
    return loadAudio(sha256, sessionKey() ?? "", setAudio, {
      fetch: (url, init) => fetch(url, init),
      createObjectURL: (blob) => URL.createObjectURL(blob),
      revokeObjectURL: (url) => URL.revokeObjectURL(url),
    });
  }, [sha256, wanted]);
  return audio;
}
