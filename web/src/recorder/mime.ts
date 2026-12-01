// What the recording is saved as. Ogg or WebM Opus where the browser can make them; WebKit before Safari 18.4 makes
// only MP4 (AAC), so that is the last choice, and the file is named for what it really is.

export const MIMES = ["audio/ogg;codecs=opus", "audio/webm;codecs=opus", "audio/ogg", "audio/webm", "audio/mp4"];

/** The first type the browser can record, or "" to take the browser's own default. */
export function pickMime(canRecord: (mime: string) => boolean): string {
  return MIMES.find((m) => canRecord(m)) ?? "";
}

/** The file extension for a recorded type: ogg, m4a for MP4 audio, and webm otherwise (Chrome's and Firefox's default). */
export function extensionFor(mime: string): string {
  const type = mime.toLowerCase();
  if (type.includes("ogg")) return "ogg";
  if (type.includes("mp4") || type.includes("aac") || type.includes("m4a")) return "m4a";
  return "webm";
}
