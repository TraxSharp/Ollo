// A meeting's notes as a list of blocks, written out as Markdown (the clipboard's plain text, the .md export), as HTML
// (the clipboard's rich text, for Google Docs, Word, Notion, Apple Notes, Slack) and as Word paragraphs (docx.ts).
// One structure for all three, so a new section is one more block. No imports, so node --test reads it as it is.

/** A line in a list: an action item has an owner and a box, one of your notes a time. */
export type Item = { text: string; owner?: string; checked?: boolean; at?: string };

/** A turn of the transcript: who spoke, when (a clock such as 3:04), and what they said. */
export type Turn = { speaker: string; at: string; text: string };

export type Block =
  /** The meeting's title, and when it was. */
  | { kind: "title"; text: string; when: string }
  /** The one-line gist, as a quote. */
  | { kind: "gist"; text: string }
  /** The model's summary: paragraphs, "- " bullets, **bold** and "#" headings. */
  | { kind: "markdown"; text: string }
  /** A list under a heading; with checks, each item has a box, ticked when done. */
  | { kind: "list"; heading: string; items: Item[]; checks?: boolean }
  /** Free text under a heading, its lines kept. */
  | { kind: "text"; heading: string; text: string }
  /** The transcript under a heading. */
  | { kind: "transcript"; heading: string; turns: Turn[] };

export type Note = Block[];

// ---- Markdown ----

/** One list item as a Markdown line: "- [x] **Dana**: send the deck", "- 3:04 a link", "- a decision". */
export function itemMarkdown(item: Item, checks = false): string {
  const box = checks ? `[${item.checked ? "x" : " "}] ` : "";
  const owner = item.owner ? `**${item.owner}**: ` : "";
  const at = item.at ? `${item.at} ` : "";
  return `- ${box}${owner}${at}${item.text}`;
}

function blockMarkdown(b: Block): string {
  switch (b.kind) {
    case "title":
      return `## ${b.text}\n_${b.when}_\n`;
    case "gist":
      return `> ${b.text}\n`;
    case "markdown":
      return `${b.text.trim()}\n`;
    case "list":
      return `### ${b.heading}\n${b.items.map((i) => itemMarkdown(i, b.checks)).join("\n")}\n`;
    case "text":
      return `### ${b.heading}\n${b.text.trim()}\n`;
    case "transcript":
      return `### ${b.heading}\n${b.turns.map((t) => `**${t.speaker}** [${t.at}]: ${t.text}`).join("\n\n")}\n`;
  }
}

/** The note as Markdown: each block, a blank line between them. Empty blocks are left out. */
export function noteMarkdown(note: Note): string {
  return note.filter(hasContent).map(blockMarkdown).join("\n");
}

export function hasContent(b: Block): boolean {
  switch (b.kind) {
    case "list":
      return b.items.length > 0;
    case "transcript":
      return b.turns.length > 0;
    default:
      return b.text.trim().length > 0;
  }
}

// ---- HTML ----

/** Text made safe to put in HTML, between tags or in a quoted attribute. */
export function escapeHtml(text: string): string {
  return text.replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]!);
}

/** A run of inline text: the model's **bold**, or plain. */
export type Run = { text: string; bold: boolean };

/** A line of the model's Markdown as runs: **bold** is the only inline markup it uses. */
export function runsOf(text: string): Run[] {
  return text
    .split(/(\*\*[^*]+\*\*)/g)
    .filter((part) => part !== "")
    .map((part) => (part.startsWith("**") && part.endsWith("**") && part.length > 4 ? { text: part.slice(2, -2), bold: true } : { text: part, bold: false }));
}

/** A line of the model's Markdown as HTML: escaped, with **bold** as <strong>. */
export function inlineHtml(text: string): string {
  return runsOf(text)
    .map((r) => (r.bold ? `<strong>${escapeHtml(r.text)}</strong>` : escapeHtml(r.text)))
    .join("");
}

/** The model's little Markdown, read the way the page shows it (markdown.tsx): paragraphs, bullets, headings. */
export type MarkdownPart = { kind: "paragraph"; text: string } | { kind: "heading"; text: string } | { kind: "bullets"; items: string[] };

export function markdownHtml(text: string): string {
  return parseMarkdown(text)
    .map((p) =>
      p.kind === "paragraph"
        ? `<p>${inlineHtml(p.text)}</p>`
        : p.kind === "heading"
          ? `<h4>${inlineHtml(p.text)}</h4>`
          : `<ul>${p.items.map((b) => `<li>${inlineHtml(b)}</li>`).join("")}</ul>`,
    )
    .join("");
}

export function parseMarkdown(text: string): MarkdownPart[] {
  const out: MarkdownPart[] = [];
  let bullets: string[] = [];
  let para: string[] = [];
  const flush = () => {
    if (para.length) out.push({ kind: "paragraph", text: para.join(" ") });
    if (bullets.length) out.push({ kind: "bullets", items: bullets });
    para = [];
    bullets = [];
  };
  for (const raw of text.split("\n")) {
    const line = raw.trim();
    const bullet = /^[-*•]\s+(.*)$/.exec(line) ?? /^\d+[.)]\s+(.*)$/.exec(line);
    const heading = /^#{1,6}\s+(.*)$/.exec(line);
    if (!line) flush();
    else if (heading) {
      flush();
      out.push({ kind: "heading", text: heading[1] });
    } else if (bullet) {
      if (para.length) {
        const keep = bullets;
        bullets = [];
        flush();
        bullets = keep;
      }
      bullets.push(bullet[1]);
    } else {
      if (bullets.length) flush();
      para.push(line);
    }
  }
  flush();
  return out;
}

// A ballot box rather than an <input>: Google Docs, Word and Slack drop form controls, but keep the character.
export const BOX = "☐";
export const TICKED = "☑";

/** One list item as an <li>. */
export function itemHtml(item: Item, checks = false): string {
  const box = checks ? `${item.checked ? TICKED : BOX} ` : "";
  const owner = item.owner ? `<strong>${escapeHtml(item.owner)}</strong>: ` : "";
  const at = item.at ? `${escapeHtml(item.at)} ` : "";
  return `<li>${box}${owner}${at}${escapeHtml(item.text)}</li>`;
}

/** A list without its heading, as for "Copy action items". */
export function listHtml(items: Item[], checks = false): string {
  return `<ul>${items.map((i) => itemHtml(i, checks)).join("")}</ul>`;
}

const lines = (text: string) => text.trim().split(/\r?\n/).map(escapeHtml).join("<br>");

function blockHtml(b: Block): string {
  switch (b.kind) {
    case "title":
      return `<h2>${escapeHtml(b.text)}</h2><p><em>${escapeHtml(b.when)}</em></p>`;
    case "gist":
      return `<blockquote>${escapeHtml(b.text)}</blockquote>`;
    case "markdown":
      return markdownHtml(b.text);
    case "list":
      return `<h3>${escapeHtml(b.heading)}</h3>${listHtml(b.items, b.checks)}`;
    case "text":
      return `<h3>${escapeHtml(b.heading)}</h3><p>${lines(b.text)}</p>`;
    case "transcript":
      return `<h3>${escapeHtml(b.heading)}</h3>${b.turns
        .map((t) => `<p><strong>${escapeHtml(t.speaker)}</strong> ${escapeHtml(t.at)}<br>${escapeHtml(t.text)}</p>`)
        .join("")}`;
  }
}

/** The note as an HTML fragment, every piece of text escaped. */
export function noteHtml(note: Note): string {
  return note.filter(hasContent).map(blockHtml).join("");
}
