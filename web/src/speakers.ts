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

/**
 * Whether `text` introduces its speaker as `name`: "I'm Kim", "my name is Kim", "Kim here", and "this is Kim" or "it's
 * Kim" opening a sentence. Not someone else's: "I'm with Kim", "this is Kim's call", "it's Kim who knows".
 */
function introduces(text: string, name: string): boolean {
  const n = escape(name);
  const opening = "(?:^|[.!?]\\s+)\\W*(?:(?:hi|hello|hey)\\W+)?(?:this is|it['’]s)";
  const self = `(?:${opening}|\\b(?:i['’]?m|i am|my name is))\\s+${n}\\b(?!['’]s\\b)(?!\\s+(?:who|that|and|or)\\b)`;
  return new RegExp(`${self}|^\\W*(?:(?:hi|hey|hello)\\W+)?${n}\\s+here\\b`, "i").test(text);
}

/**
 * Whether `text` ends by handing the floor to `name`: "…, Kim?", "Kim, go ahead.", "over to you, Kim". Not "thanks,
 * Kim": that thanks who just spoke.
 */
function handsTo(text: string, name: string): boolean {
  const n = escape(name);
  const tail = text.slice(-120);
  return new RegExp(`(?:\\b${n}[,.!?]?\\s*(?:go ahead|over to you|your turn|what do you think|you're up)[.!?]?\\s*$)|(?:(?:over to you|go ahead|what about you|and you)\\W+${n}\\W*$)|(?:\\b${n}\\?\\s*$)`, "i").test(tail);
}

/** What was said for each speaker and attendee, before what is already named is left out: worked out once per transcript. */
export type SpeakerVote = { label: string; name: string; score: number; why: string };

/** The votes in what was said: 2 for an introduction, 1 for being handed the floor right before speaking. Never for "You". */
export function speakerVotes(paragraphs: SpokenParagraph[], attendees: string[]): SpeakerVote[] {
  const people = [...new Set(attendees.map((a) => a.trim()).filter(Boolean))].map((person) => ({
    person,
    said: spokenAs(person).map((said) => ({ said, intro: (t: string) => introduces(t, said), hand: (t: string) => handsTo(t, said) })),
  }));
  const votes: SpeakerVote[] = [];
  const add = (label: string, name: string, score: number, why: string) => {
    const v = votes.find((x) => x.label === label && x.name === name);
    if (v) v.score += score;
    else votes.push({ label, name, score, why });
  };
  paragraphs.forEach((p, i) => {
    const next = paragraphs[i + 1];
    for (const { person, said } of people)
      for (const form of said) {
        if (p.speaker !== "You" && form.intro(p.text)) {
          add(p.speaker, person, 2, `introduced themselves (“${form.said}”)`);
          break;
        }
        if (next && next.speaker !== p.speaker && next.speaker !== "You" && form.hand(p.text)) {
          add(next.speaker, person, 1, `spoke right after “${form.said}” was asked`);
          break;
        }
      }
  });
  return votes;
}

/**
 * A name for each speaker label that has none, from the votes: an attendee who introduced themselves once, or was handed
 * the floor at least twice right before speaking. Each name goes to one label at most, the surest first, and a name
 * already given is not suggested again.
 */
export function pickSpeakerNames(votes: SpeakerVote[], named: Record<string, string>): Record<string, SpeakerSuggestion> {
  const taken = new Set(Object.values(named).map((n) => n.trim().toLowerCase()).filter(Boolean));
  const out: Record<string, SpeakerSuggestion> = {};
  const used = new Set<string>();
  for (const v of votes.filter((v) => v.score >= 2).sort((a, b) => b.score - a.score)) {
    if (out[v.label] || used.has(v.name) || (named[v.label] ?? "").trim() || taken.has(v.name.toLowerCase())) continue;
    out[v.label] = { name: v.name, why: v.why };
    used.add(v.name);
  }
  return out;
}

/** Both at once: the suggested names for what was said, given the names already there. */
export function suggestSpeakerNames(paragraphs: SpokenParagraph[], attendees: string[], named: Record<string, string>): Record<string, SpeakerSuggestion> {
  return pickSpeakerNames(speakerVotes(paragraphs, attendees), named);
}
