// Suggested names for a meeting's speakers, from what was said in it (docs/speakers.md, stage 1): someone introducing
// themselves ("Hi, I'm Kim"), or being handed the floor right before they speak ("Thanks. Kim, go ahead"). Only the
// calendar event's attendees are suggested, only for speakers without a name, and only as a suggestion you accept.
// Nothing about anyone's voice is used or kept, it runs in the page, and nothing is learned from what you accept.

export type SpokenParagraph = { speaker: string; text: string };

export type SpeakerSuggestion = { name: string; why: string };

const escape = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

/** The words a name is said by: the whole name, and its first word ("Kim Lee": "Kim Lee", "Kim"). */
function spokenAs(name: string): string[] {
  const whole = name.trim();
  const first = whole.split(/\s+/)[0] ?? "";
  return [...new Set([whole, first].filter((n) => n.length >= 2))];
}

/** Whether `text` introduces its speaker as `name`: "I'm Kim", "this is Kim", "my name is Kim", "Kim here". */
function introduces(text: string, name: string): boolean {
  const n = escape(name);
  return new RegExp(`\\b(?:i'?m|i am|this is|my name is|it's)\\s+${n}\\b|^\\W*(?:hi|hey|hello)?\\W*${n}\\s+here\\b`, "i").test(text);
}

/** Whether `text` ends by handing the floor to `name`: "…, Kim?", "Kim, go ahead.", "over to you, Kim". */
function handsTo(text: string, name: string): boolean {
  const n = escape(name);
  const tail = text.slice(-120);
  return new RegExp(`(?:\\b${n}[,.!?]?\\s*(?:go ahead|over to you|your turn|what do you think|you're up)[.!?]?\\s*$)|(?:(?:over to you|go ahead|thanks|thank you|what about you|and you)\\W+${n}\\W*$)|(?:\\b${n}\\?\\s*$)`, "i").test(tail);
}

/**
 * A name for each speaker label that has none, when what was said points to one of the attendees: once by their own
 * introduction, or at least twice by being handed the floor right before speaking. Each name goes to one label at
 * most, the surest first; "You" (the microphone side) is never named here.
 */
export function suggestSpeakerNames(paragraphs: SpokenParagraph[], attendees: string[], named: Record<string, string>): Record<string, SpeakerSuggestion> {
  const free = new Set(paragraphs.map((p) => p.speaker).filter((l) => l !== "You" && !(named[l] ?? "").trim()));
  const taken = new Set(Object.values(named).map((n) => n.trim().toLowerCase()).filter(Boolean));
  const people = attendees.map((a) => a.trim()).filter((a) => a && !taken.has(a.toLowerCase()));
  const votes: { label: string; name: string; score: number; why: string }[] = [];
  const add = (label: string, name: string, score: number, why: string) => {
    const v = votes.find((x) => x.label === label && x.name === name);
    if (v) v.score += score;
    else votes.push({ label, name, score, why });
  };
  paragraphs.forEach((p, i) => {
    for (const person of people)
      for (const said of spokenAs(person)) {
        if (free.has(p.speaker) && introduces(p.text, said)) {
          add(p.speaker, person, 2, `introduced themselves (“${said}”)`);
          break;
        }
        const next = paragraphs[i + 1];
        if (next && next.speaker !== p.speaker && free.has(next.speaker) && handsTo(p.text, said)) {
          add(next.speaker, person, 1, `spoke right after “${said}” was asked`);
          break;
        }
      }
  });
  const out: Record<string, SpeakerSuggestion> = {};
  const used = new Set<string>();
  for (const v of votes.filter((v) => v.score >= 2).sort((a, b) => b.score - a.score)) {
    if (out[v.label] || used.has(v.name)) continue;
    out[v.label] = { name: v.name, why: v.why };
    used.add(v.name);
  }
  return out;
}
