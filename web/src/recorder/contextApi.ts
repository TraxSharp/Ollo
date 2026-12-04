// The context sources' routes (src/Ollo/Context/ContextRoutes.cs), with the user key. The live ones answer the live
// answer like agendaApi.ts's (with `after` past the end, so no lines come back), or the server's problem; the others are
// what waits on you (Home's brief) and Settings → Connections' list of sources and their sign-in.
import { sessionKey } from "../key";
import type { LiveAnswer } from "./live";
import type { ContextAnswer } from "./agenda";
import type { ContextBrief } from "./brief";

const NO_LINES = 2_147_483_647;

function headers(json = false): HeadersInit {
  return { "X-Api-Key": sessionKey() ?? "", ...(json ? { "Content-Type": "application/json" } : {}) };
}

/** The live answer, or why not: the server's problem code (BAD_REF, NO_QUESTION, FAILED…) and its message, if any. */
export type ContextResult = { answer: LiveAnswer } | { problem: string; message?: string | null };

async function result(response: Response): Promise<ContextResult> {
  const body = (await response.json().catch(() => null)) as (LiveAnswer & { problem?: string; message?: string }) | null;
  if (response.ok && body) return { answer: body };
  return { problem: body?.problem ?? "FAILED", message: body?.message ?? null };
}

async function post(url: string, body?: unknown): Promise<ContextResult> {
  try {
    return await result(
      await fetch(url, { method: "POST", headers: headers(body !== undefined), body: body === undefined ? undefined : JSON.stringify(body) }),
    );
  } catch {
    return { problem: "UNREACHABLE" };
  }
}

/** Puts an issue or pull request on the live agenda by hand: `owner/repo#238`, `repo#238`, `repo 238` or `#238`. */
export function addContext(id: string, ref: string): Promise<ContextResult> {
  return post(`/live/${id}/context?after=${NO_LINES}`, { ref });
}

/** Asks every source about a card again. */
export function refreshContext(id: string, item: string): Promise<ContextResult> {
  return post(`/live/${id}/context/${encodeURIComponent(item)}/refresh?after=${NO_LINES}`);
}

/** Joins, leaves or contributes to a card's live session; only when you press so, with the text you saw. */
export function workSession(
  id: string,
  item: string,
  action: "join" | "leave" | "contribute",
  body: { source: string; session: string; kind?: string; targetType?: string | null; targetId?: string | null; text?: string; options?: string[] },
): Promise<ContextResult> {
  return post(`/live/${id}/context/${encodeURIComponent(item)}/sessions/${action}?after=${NO_LINES}`, body);
}

/** Confirms a card suggested from what was said (not its number): only then is it looked up. */
export function confirmContext(id: string, item: string): Promise<ContextResult> {
  return post(`/live/${id}/context/${encodeURIComponent(item)}/confirm?after=${NO_LINES}`);
}

/** Answers a question of several parts, one answer per part in order, as you; then it is asked again. */
export function answerContextParts(id: string, item: string, source: string, answers: ContextAnswer[]): Promise<ContextResult> {
  return post(`/live/${id}/context/${encodeURIComponent(item)}/answer?after=${NO_LINES}`, { source, answers });
}

/** Answers the question a source waits on (an option's label, or your own words), as you; then it is asked again. */
export function answerContext(id: string, item: string, source: string, answer: string): Promise<ContextResult> {
  return post(`/live/${id}/context/${encodeURIComponent(item)}/answer?after=${NO_LINES}`, { source, answer });
}

/** What waits on you in every source that gives briefs (kept two minutes unless `fresh`); null when the server didn't answer. */
export async function contextBrief(fresh = false): Promise<ContextBrief | null> {
  try {
    const response = await fetch(`/context/brief${fresh ? "?fresh=true" : ""}`, { headers: headers() });
    if (!response.ok) return null;
    return ((await response.json().catch(() => null)) as ContextBrief | null) ?? null;
  } catch {
    return null;
  }
}

// --- Settings → Connections ---

/** A sign-in waiting in the browser: open the link, check it shows the code, allow it. */
export interface ContextSignIn {
  link: string;
  code: string;
  /** ISO 8601. */
  expiresAt: string;
}

/** A source as Settings shows it (src/Ollo/Context/ContextSourceState.cs). */
export interface ContextSourceState {
  key: string;
  name: string;
  configured: boolean;
  signedInAs?: string | null;
  where?: string | null;
  repositories?: number | null;
  problem?: string | null;
  /** Signed in to from here (a context server's device sign-in), its address set. */
  signsIn?: boolean;
  signingIn?: ContextSignIn | null;
}

/** Every context source and how it is; null when the server didn't answer. */
export async function contextSources(): Promise<ContextSourceState[] | null> {
  try {
    const response = await fetch("/context", { headers: headers() });
    if (!response.ok) return null;
    const body = (await response.json().catch(() => null)) as { sources?: ContextSourceState[] } | null;
    return body?.sources ?? null;
  } catch {
    return null;
  }
}

/** Starts (`POST`) or ends (`DELETE`) a source's sign-in: its state afterwards, or why not. */
export async function contextSignIn(source: string, on: boolean): Promise<{ state: ContextSourceState } | { problem: string; message?: string | null }> {
  try {
    const response = await fetch(`/context/${encodeURIComponent(source)}/sign-in`, { method: on ? "POST" : "DELETE", headers: headers() });
    const body = (await response.json().catch(() => null)) as (ContextSourceState & { problem?: string; message?: string }) | null;
    if (response.ok && body) return { state: body };
    return { problem: body?.problem ?? "FAILED", message: body?.message ?? null };
  } catch {
    return { problem: "UNREACHABLE" };
  }
}
