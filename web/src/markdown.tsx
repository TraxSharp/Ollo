import { Fragment, type ReactNode } from "react";

// The model's summary is a little Markdown: paragraphs, "- " bullets, **bold**, and "#" headings. Rendered as React
// elements (never as HTML), so nothing in it can become markup.
export function Markdown({ text }: { text: string }) {
  const blocks: ReactNode[] = [];
  let bullets: string[] = [];
  let para: string[] = [];
  const flush = () => {
    if (para.length) blocks.push(<p key={blocks.length}>{inline(para.join(" "))}</p>);
    if (bullets.length)
      blocks.push(
        <ul key={blocks.length}>
          {bullets.map((b, i) => (
            <li key={i}>{inline(b)}</li>
          ))}
        </ul>,
      );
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
      blocks.push(<h4 key={blocks.length}>{inline(heading[1])}</h4>);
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
  return <div className="md">{blocks}</div>;
}

function inline(text: string): ReactNode {
  return text.split(/(\*\*[^*]+\*\*)/g).map((part, i) =>
    part.startsWith("**") && part.endsWith("**") && part.length > 4 ? <strong key={i}>{part.slice(2, -2)}</strong> : <Fragment key={i}>{part}</Fragment>,
  );
}

const URL_PATTERN = /(https?:\/\/[^\s<>"')\]]+[^\s<>"')\].,;:!?])/g;

/** github.com/owner/repo/pull/12 as owner/repo#12, and other links as their host and path, shortened. */
export function linkLabel(href: string): string {
  try {
    const u = new URL(href);
    const parts = u.pathname.split("/").filter(Boolean);
    if (u.hostname === "github.com" && parts.length >= 2) {
      const repo = `${parts[0]}/${parts[1]}`;
      if ((parts[2] === "pull" || parts[2] === "issues") && parts[3]) return `${repo}#${parts[3]}`;
      if (parts[2] === "commit" && parts[3]) return `${repo}@${parts[3].slice(0, 7)}`;
      return parts.length === 2 ? repo : `${repo}/${parts.slice(2).join("/")}`;
    }
    const shown = u.hostname.replace(/^www\./, "") + (u.pathname === "/" ? "" : u.pathname);
    return shown.length > 60 ? shown.slice(0, 57) + "…" : shown;
  } catch {
    return href;
  }
}

/** Plain text with its http(s) links made into links (opened in a new tab). Nothing else becomes markup. */
export function Linkify({ text }: { text: string }) {
  return (
    <>
      {text.split(URL_PATTERN).map((part, i) =>
        i % 2 === 1 ? (
          <a key={i} href={part} target="_blank" rel="noreferrer noopener" title={part}>
            {linkLabel(part)}
          </a>
        ) : (
          <Fragment key={i}>{part}</Fragment>
        ),
      )}
    </>
  );
}
