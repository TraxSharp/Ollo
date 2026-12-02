// A meeting as a Word document (.docx), written by hand: the smallest Office Open XML package Word, Pages, Google
// Docs and LibreOffice open. A document, its styles (headings, a quote, a bullet list) and the bullets' numbering, in a
// zip with stored entries (zip.ts). Every piece of text is escaped for XML.
import { BOX, TICKED, hasContent, parseMarkdown, runsOf, type Item, type Note, type Run } from "./richText.ts";
import { zipStored } from "./zip.ts";

/** Text made safe for XML: escaped, and without the control characters XML 1.0 can't hold at all. */
export function escapeXml(text: string): string {
  return text
    .replace(/[\u0000-\u0008\u000B\u000C\u000E-\u001F￾￿]/g, "")
    .replace(/[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]/g, "")
    .replace(/[&<>"]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]!);
}

const W = 'xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"';

function run(text: string, opts: { bold?: boolean; italic?: boolean; muted?: boolean } = {}): string {
  const props = [opts.bold ? "<w:b/>" : "", opts.italic ? "<w:i/>" : "", opts.muted ? '<w:color w:val="6B7280"/>' : ""].join("");
  return `<w:r>${props ? `<w:rPr>${props}</w:rPr>` : ""}<w:t xml:space="preserve">${escapeXml(text)}</w:t></w:r>`;
}

const BREAK = "<w:r><w:br/></w:r>";

function paragraph(runs: string, style?: string, bullet = false): string {
  const props = (style ? `<w:pStyle w:val="${style}"/>` : "") + (bullet ? '<w:numPr><w:ilvl w:val="0"/><w:numId w:val="1"/></w:numPr>' : "");
  return `<w:p>${props ? `<w:pPr>${props}</w:pPr>` : ""}${runs}</w:p>`;
}

const runs = (parts: Run[]) => parts.map((r) => run(r.text, { bold: r.bold })).join("");

function item(i: Item, checks: boolean): string {
  return paragraph(
    (checks ? run(`${i.checked ? TICKED : BOX} `) : "") + (i.owner ? run(i.owner, { bold: true }) + run(": ") : "") + (i.at ? run(`${i.at} `, { muted: true }) : "") + run(i.text),
    "ListParagraph",
    true,
  );
}

/** The note's blocks as the paragraphs of document.xml's body. */
export function bodyXml(note: Note): string {
  const out: string[] = [];
  for (const b of note.filter(hasContent))
    switch (b.kind) {
      case "title":
        out.push(paragraph(run(b.text), "Title"), paragraph(run(b.when, { italic: true, muted: true })));
        break;
      case "gist":
        out.push(paragraph(run(b.text), "Quote"));
        break;
      case "markdown":
        for (const p of parseMarkdown(b.text))
          if (p.kind === "bullets") out.push(...p.items.map((t) => paragraph(runs(runsOf(t)), "ListParagraph", true)));
          else out.push(paragraph(runs(runsOf(p.text)), p.kind === "heading" ? "Heading3" : undefined));
        break;
      case "list":
        out.push(paragraph(run(b.heading), "Heading2"), ...b.items.map((i) => item(i, !!b.checks)));
        break;
      case "text":
        out.push(paragraph(run(b.heading), "Heading2"), ...b.text.trim().split(/\r?\n/).map((l) => paragraph(run(l))));
        break;
      case "transcript":
        out.push(
          paragraph(run(b.heading), "Heading2"),
          ...b.turns.map((t) => paragraph(run(t.speaker, { bold: true }) + run(`  ${t.at}`, { muted: true }) + BREAK + run(t.text))),
        );
        break;
    }
  return out.join("");
}

const XML = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n';

const CONTENT_TYPES = `${XML}<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/><Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/><Override PartName="/word/numbering.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.numbering+xml"/><Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/></Types>`;

const RELS = `${XML}<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties" Target="docProps/core.xml"/></Relationships>`;

const DOCUMENT_RELS = `${XML}<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/numbering" Target="numbering.xml"/></Relationships>`;

function style(id: string, name: string, props: { size?: number; bold?: boolean; italic?: boolean; color?: string; before?: number; after?: number; outline?: number; indent?: number }): string {
  const ppr =
    (props.before != null || props.after != null ? `<w:spacing w:before="${props.before ?? 0}" w:after="${props.after ?? 120}"/>` : "") +
    (props.indent ? `<w:ind w:left="${props.indent}"/>` : "") +
    (props.outline != null ? `<w:outlineLvl w:val="${props.outline}"/>` : "");
  const rpr =
    (props.bold ? "<w:b/>" : "") + (props.italic ? "<w:i/>" : "") + (props.color ? `<w:color w:val="${props.color}"/>` : "") + (props.size ? `<w:sz w:val="${props.size}"/>` : "");
  return `<w:style w:type="paragraph" w:styleId="${id}"><w:name w:val="${name}"/><w:basedOn w:val="Normal"/><w:next w:val="Normal"/><w:qFormat/>${ppr ? `<w:pPr>${ppr}</w:pPr>` : ""}${rpr ? `<w:rPr>${rpr}</w:rPr>` : ""}</w:style>`;
}

const STYLES = `${XML}<w:styles ${W}><w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii="Calibri" w:hAnsi="Calibri" w:eastAsia="Calibri" w:cs="Calibri"/><w:sz w:val="22"/><w:lang w:val="en-US"/></w:rPr></w:rPrDefault><w:pPrDefault><w:pPr><w:spacing w:after="120" w:line="276" w:lineRule="auto"/></w:pPr></w:pPrDefault></w:docDefaults><w:style w:type="paragraph" w:default="1" w:styleId="Normal"><w:name w:val="Normal"/><w:qFormat/></w:style>${[
  style("Title", "Title", { size: 40, bold: true, after: 60 }),
  style("Heading1", "heading 1", { size: 32, bold: true, before: 240, outline: 0 }),
  style("Heading2", "heading 2", { size: 26, bold: true, before: 240, after: 80, outline: 1 }),
  style("Heading3", "heading 3", { size: 23, bold: true, before: 160, after: 60, outline: 2 }),
  style("Quote", "Quote", { italic: true, color: "404040", indent: 360 }),
  style("ListParagraph", "List Paragraph", { indent: 720, after: 60 }),
].join("")}</w:styles>`;

const NUMBERING = `${XML}<w:numbering ${W}><w:abstractNum w:abstractNumId="0"><w:multiLevelType w:val="singleLevel"/><w:lvl w:ilvl="0"><w:start w:val="1"/><w:numFmt w:val="bullet"/><w:lvlText w:val="•"/><w:lvlJc w:val="left"/><w:pPr><w:ind w:left="720" w:hanging="360"/></w:pPr></w:lvl></w:abstractNum><w:num w:numId="1"><w:abstractNumId w:val="0"/></w:num></w:numbering>`;

function core(title: string): string {
  return `${XML}<cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>${escapeXml(title)}</dc:title><dc:creator>Ollo</dc:creator></cp:coreProperties>`;
}

/** The note as a .docx file's bytes. */
export function docxBytes(title: string, note: Note, at = new Date()): Uint8Array<ArrayBuffer> {
  const utf8 = new TextEncoder();
  const document = `${XML}<w:document ${W}><w:body>${bodyXml(note)}<w:sectPr><w:pgSz w:w="11906" w:h="16838"/><w:pgMar w:top="1134" w:right="1134" w:bottom="1134" w:left="1134" w:header="567" w:footer="567" w:gutter="0"/></w:sectPr></w:body></w:document>`;
  return zipStored(
    [
      { name: "[Content_Types].xml", data: utf8.encode(CONTENT_TYPES) },
      { name: "_rels/.rels", data: utf8.encode(RELS) },
      { name: "docProps/core.xml", data: utf8.encode(core(title)) },
      { name: "word/document.xml", data: utf8.encode(document) },
      { name: "word/_rels/document.xml.rels", data: utf8.encode(DOCUMENT_RELS) },
      { name: "word/styles.xml", data: utf8.encode(STYLES) },
      { name: "word/numbering.xml", data: utf8.encode(NUMBERING) },
    ],
    at,
  );
}

export const DOCX_TYPE = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
