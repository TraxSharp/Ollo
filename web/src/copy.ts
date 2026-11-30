// Copying a meeting's notes as Markdown, for pasting into chat or email.
import type { SummaryResult } from "./trax/index.g";
import { clock, speakerName, title, when, type Meeting } from "./format";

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

function heading(m: Meeting): string {
  return `## ${title(m)}\n_${when(m).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" })}_\n`;
}

export function actionsMarkdown(m: Meeting, s: SummaryResult, done: ReadonlySet<string> = new Set()): string {
  return s.actionItems
    .map((a) => `- [${done.has(a.task.toLowerCase()) ? "x" : " "}] **${speakerName(m, a.owner)}**: ${a.task}`)
    .join("\n");
}

/** The whole summary: gist, summary, decisions, action items and open questions. */
export function summaryMarkdown(m: Meeting, s: SummaryResult): string {
  const done = new Set(m.done.map((d) => d.toLowerCase()));
  const parts = [heading(m)];
  if (s.gist) parts.push(`> ${s.gist}\n`);
  if (s.summary) parts.push(`${s.summary.trim()}\n`);
  if (s.decisions.length) parts.push(`### Decisions\n${s.decisions.map((d) => `- ${d}`).join("\n")}\n`);
  if (s.actionItems.length) parts.push(`### Action items\n${actionsMarkdown(m, s, done)}\n`);
  if (s.questions.length) parts.push(`### Open questions\n${s.questions.map((q) => `- ${q}`).join("\n")}\n`);
  if (m.marks.length) parts.push(`### My notes during the meeting\n${m.marks.map((k) => `- ${clock(k.at)} ${k.text.replace(/\n/g, " ")}`).join("\n")}\n`);
  return parts.join("\n");
}
