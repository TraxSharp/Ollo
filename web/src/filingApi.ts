// The filing routes (src/Ollo/Context/FilingRoutes.cs), with the user key: what an item can become, filing it, and a
// saved meeting's filed items. The live ones answer the live answer, like contextApi.ts's.
import { sessionKey } from "./key";
import type { LiveAnswer } from "./recorder/live";
import type { FiledItem, FilingOptions, WorkKind } from "./filing";

const NO_LINES = 2_147_483_647;

/** An answer, or why not: the server's problem code (KEEPS_LOCAL, ALREADY_FILED, FAILED…) and the source's message. */
export type Answer<T> = { ok: T } | { problem: string; message?: string | null };

async function post<T>(url: string, body: unknown): Promise<Answer<T>> {
  try {
    const response = await fetch(url, {
      method: "POST",
      headers: { "X-Api-Key": sessionKey() ?? "", "Content-Type": "application/json" },
      body: JSON.stringify(body),
    });
    const answer = (await response.json().catch(() => null)) as (T & { problem?: string; message?: string }) | null;
    if (response.ok && answer) return { ok: answer };
    return { problem: answer?.problem ?? "FAILED", message: answer?.message ?? null };
  } catch {
    return { problem: "UNREACHABLE" };
  }
}

/** What you pick in the picker: the source and its option, where it goes, and the title for one that has a title. */
export interface FilingSend {
  source: string;
  how: string;
  target: string;
  title: string;
}

/** What a live action or decision can become; `meeting` is the title the page knows (the calendar event's). */
export function liveFilingOptions(id: string, item: string, meeting: string | null): Promise<Answer<FilingOptions>> {
  return post(`/live/${id}/agenda/${encodeURIComponent(item)}/filing`, { meeting });
}

/** Files a live action or decision: the live answer, the item then carrying its link. */
export function fileLive(id: string, item: string, send: FilingSend, meeting: string | null): Promise<Answer<LiveAnswer>> {
  return post(`/live/${id}/agenda/${encodeURIComponent(item)}/file?after=${NO_LINES}`, { ...send, meeting });
}

/** What a saved meeting's action item or decision can become, by its kind and text as the summary shows them. */
export function meetingFilingOptions(sha256: string, kind: WorkKind, text: string): Promise<Answer<FilingOptions>> {
  return post(`/meetings/${sha256}/filing`, { kind, text });
}

/** Files a saved meeting's item: what it became, and everything of the meeting filed so far. */
export function fileFromMeeting(sha256: string, kind: WorkKind, text: string, send: FilingSend): Promise<Answer<{ filed: FiledItem; all: FiledItem[] }>> {
  return post(`/meetings/${sha256}/file`, { kind, text, ...send });
}

/** Everything of a saved meeting filed so far; empty when the server didn't answer. */
export async function meetingFiled(sha256: string): Promise<FiledItem[]> {
  try {
    const response = await fetch(`/meetings/${sha256}/filed`, { headers: { "X-Api-Key": sessionKey() ?? "" } });
    if (!response.ok) return [];
    const body = (await response.json().catch(() => null)) as { filed?: FiledItem[] } | null;
    return body?.filed ?? [];
  } catch {
    return [];
  }
}
