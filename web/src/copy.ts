// Copying a meeting's notes, for pasting into chat, email or a document: Markdown as plain text, and the same notes as
// rich text (HTML), so a paste into Google Docs, Word, Notion, Apple Notes or Slack keeps headings, lists and boxes.
import type { SummaryResult, TranscriptResult } from "./trax/index.g";
import { clock, speakerName, title, when, type Meeting } from "./format.ts";
import { itemMarkdown, listHtml, noteHtml, noteMarkdown, type Block, type Item, type Note, type Turn } from "./richText.ts";

/** Copies text; false when the browser refused (no permission, or not a secure page). */
export async function copyText(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    // Older browsers, or a page served over plain HTTP from another machine: fall back to a hidden textarea.
    const area = document.createElement("textarea");
    area.value = text;
    area.style.position = "fixed";
    area.style.opacity = "0";
    document.body.appendChild(area);
    area.select();
    const ok = document.execCommand("copy");
    area.remove();
    return ok;
  }
}

/** Copies rich text with its plain-text twin; where the browser can't, the plain text alone. */
export async function copyRich(html: string, text: string): Promise<boolean> {
  try {
    if (typeof ClipboardItem !== "undefined" && navigator.clipboard?.write) {
      await navigator.clipboard.write([
        new ClipboardItem({
          "text/html": new Blob([html], { type: "text/html" }),
          "text/plain": new Blob([text], { type: "text/plain" }),
        }),
      ]);
      return true;
    }
  } catch {
    // Refused (not a secure page, say): plain text still works through the fallback.
  }
  return copyText(text);
}

const doneSet = (m: Meeting) => new Set(m.done.map((d) => d.toLowerCase()));

/** The action items as list items: the owner by the name you gave, and ticked when done. */
export function actionItems(m: Meeting, s: SummaryResult, done: ReadonlySet<string> = doneSet(m)): Item[] {
  return s.actionItems.map((a) => ({ owner: speakerName(m, a.owner), text: a.task, checked: done.has(a.task.toLowerCase()) }));
}

export function actionsMarkdown(m: Meeting, s: SummaryResult, done: ReadonlySet<string> = doneSet(m)): string {
  return actionItems(m, s, done)
    .map((i) => itemMarkdown(i, true))
    .join("\n");
}

export function actionsHtml(m: Meeting, s: SummaryResult, done: ReadonlySet<string> = doneSet(m)): string {
  return listHtml(actionItems(m, s, done), true);
}

export const meetingWhen = (m: Meeting) => when(m).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" });

/**
 * The summary's blocks: title, gist, summary, decisions, action items, open questions, and your notes during the
 * meeting. A new section of the summary is one more block here; Markdown, rich text and Word all follow.
 */
export function summaryNote(m: Meeting, s: SummaryResult): Note {
  return [
    { kind: "title", text: title(m), when: meetingWhen(m) },
    { kind: "gist", text: s.gist ?? "" },
    { kind: "markdown", text: s.summary ?? "" },
    // The meeting type's sections (Standup's Blockers, say), as the summary has them.
    ...(s.sections ?? []).map((x): Block => ({ kind: "list", heading: x.name, items: x.items.map((text) => ({ text })) })),
    { kind: "list", heading: "Decisions", items: s.decisions.map((text) => ({ text })) },
    { kind: "list", heading: "Action items", items: actionItems(m, s), checks: true },
    { kind: "list", heading: "Open questions", items: s.questions.map((text) => ({ text })) },
    { kind: "list", heading: "My notes during the meeting", items: m.marks.map((k) => ({ at: clock(k.at), text: k.text.replace(/\n/g, " ") })) },
  ];
}

/** The whole summary as Markdown: gist, summary, decisions, action items and open questions. */
export function summaryMarkdown(m: Meeting, s: SummaryResult): string {
  return noteMarkdown(summaryNote(m, s));
}

export function summaryHtml(m: Meeting, s: SummaryResult): string {
  return noteHtml(summaryNote(m, s));
}

/** Consecutive lines from one speaker as one turn, named as you named them; corrections are already applied. */
export function turnsOf(m: Meeting, t: TranscriptResult | null): Turn[] {
  const out: Turn[] = [];
  let last: { speaker: string } | null = null;
  for (const l of t?.lines ?? []) {
    const text = l.text.trim();
    if (!text) continue;
    if (last && last.speaker === l.speaker) out[out.length - 1].text += " " + text;
    else out.push({ speaker: speakerName(m, l.speaker), at: clock(l.start), text });
    last = l;
  }
  return out;
}

/** The whole meeting for an export: the summary (when there is one), your own notes, and the transcript. */
export function meetingNote(m: Meeting, s: SummaryResult | null, t: TranscriptResult | null): Note {
  const head: Note = s ? summaryNote(m, s) : [{ kind: "title", text: title(m), when: meetingWhen(m) }];
  return [...head, { kind: "text", heading: "My notes", text: m.notes ?? "" }, { kind: "transcript", heading: "Transcript", turns: turnsOf(m, t) }];
}
