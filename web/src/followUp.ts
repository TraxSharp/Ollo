// A follow-up email drafted from a meeting's notes: a subject and a plain-text body (the gist, decisions, action items
// with their owners, open questions; never the transcript). It's opened in your mail app, or the Mac's share picker,
// for you to read, change and send yourself. Pure, so node --test reads it as it is.

export type FollowUp = {
  title: string;
  gist: string;
  decisions: readonly string[];
  actions: readonly { owner: string; task: string; done: boolean }[];
  questions: readonly string[];
};

export function followUpSubject(title: string): string {
  return `Notes: ${title.replace(/\s+/g, " ").trim()}`;
}

export function followUpBody(f: FollowUp): string {
  const parts: string[] = ["Hi all,", "", `Here are my notes from ${f.title.trim()}.`];
  if (f.gist.trim()) parts.push("", f.gist.trim());
  const section = (heading: string, lines: string[]) => {
    if (lines.length) parts.push("", `${heading}:`, ...lines);
  };
  section("Decisions", f.decisions.map((d) => `- ${d}`));
  section(
    "Action items",
    f.actions.map((a) => `- ${a.owner}: ${a.task}${a.done ? " (done)" : ""}`),
  );
  section("Open questions", f.questions.map((q) => `- ${q}`));
  return parts.join("\n") + "\n";
}

/** Mail apps and browsers cut long mailto: links, some near 2,000 characters: past this, the body is copied instead. */
export const MAILTO_LIMIT = 1800;

/** Percent-encoding as mailto: wants it (RFC 6068): spaces as %20, not +, and line breaks as %0D%0A. */
const encode = (s: string) => encodeURIComponent(s.replace(/\r?\n/g, "\r\n"));

/**
 * The mailto: link with the subject and body, when it fits; otherwise one with the subject alone, and the body
 * to copy (the caller copies it and says so).
 */
export function mailtoFor(subject: string, body: string, limit = MAILTO_LIMIT): { url: string; bodyFits: boolean } {
  const full = `mailto:?subject=${encode(subject)}&body=${encode(body)}`;
  if (full.length <= limit) return { url: full, bodyFits: true };
  return { url: `mailto:?subject=${encode(subject)}`, bodyFits: false };
}
