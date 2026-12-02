// Meeting types without the page: which type a meeting's summary is made as, and your types as the editor sends them.
import type { MeetingTypeInput } from "./trax/types.g";

/** The type a meeting gets when neither it nor its project says otherwise: the summary as it always was. */
export const GENERAL = "general";

/** Fired after your types change, so open lists read them again. */
export const TYPES_EVENT = "ollo:meeting-types";

export type TypeOption = { key: string; name: string; builtIn: boolean; sections: readonly { name: string; instruction: string }[] };

/** One of your types while you edit it: sections as rows, a new one without a key. */
export type TypeDraft = { key: string | null; name: string; sections: { name: string; instruction: string }[] };

const known = (key: string | null | undefined, types: readonly TypeOption[]) => (key && types.some((t) => t.key === key) ? key : null);

/** The type a meeting's next summary is made as: its own, else its project's, else General (a deleted type is General). */
export function effectiveType(meeting: string | null | undefined, project: string | null | undefined, types: readonly TypeOption[]): string {
  return known(meeting, types) ?? known(project, types) ?? GENERAL;
}

/** Whether a summary was made as another type than the meeting has now (a summary from before types was General). */
export function typeChanged(summaryType: string | null | undefined, effective: string): boolean {
  return (summaryType ?? GENERAL) !== effective;
}

export function typeName(key: string | null | undefined, types: readonly TypeOption[]): string {
  return types.find((t) => t.key === (key ?? GENERAL))?.name ?? "General";
}

/** Your types as saveMeetingTypes takes them: names trimmed, empty section rows left out. */
export function toInput(drafts: readonly TypeDraft[]): MeetingTypeInput[] {
  return drafts.map((d) => ({
    key: d.key,
    name: d.name.trim(),
    sections: d.sections
      .map((s) => ({ name: s.name.trim(), instruction: s.instruction.trim() }))
      .filter((s) => s.name || s.instruction),
  }));
}

/** A type as a draft to edit; a built-in one copied as a start for yours, under a new name. */
export function draftOf(t: TypeOption, copy = false): TypeDraft {
  return { key: copy ? null : t.key, name: copy ? `My ${t.name}` : t.name, sections: t.sections.map((s) => ({ ...s })) };
}
