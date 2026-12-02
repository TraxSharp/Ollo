// The live agenda's routes (src/Ollo/Live/Agenda/LiveAgendaRoutes.cs), with the user key. Each answers the live answer
// (lines from `after` on, flags, gist, agenda); `after` is set past the end so no lines come back.
import { sessionKey } from "../key";
import type { AgendaSettings } from "./agenda";
import type { LiveAnswer } from "./live";

const NO_LINES = 2_147_483_647;

function headers(json = false): HeadersInit {
  return { "X-Api-Key": sessionKey() ?? "", ...(json ? { "Content-Type": "application/json" } : {}) };
}

async function answer(response: Response): Promise<LiveAnswer | null> {
  if (!response.ok) return null;
  return (await response.json().catch(() => null)) as LiveAnswer | null;
}

/** Tells the server what the page knows for this recording's agenda: only what is sent changes. */
export async function setAgenda(id: string, settings: AgendaSettings): Promise<LiveAnswer | null> {
  return answer(
    await fetch(`/live/${id}/agenda?after=${NO_LINES}`, { method: "POST", headers: headers(true), body: JSON.stringify(settings) }),
  );
}

/** Keeps (`y`) or dismisses (`n`) an item; the answer no longer has a dismissed one. */
export async function judge(id: string, item: string, keep: boolean): Promise<LiveAnswer | null> {
  return answer(await fetch(`/live/${id}/agenda/${encodeURIComponent(item)}?keep=${keep}&after=${NO_LINES}`, { method: "POST", headers: headers() }));
}

/** Asks for a recap from `from` seconds on (default: the last 5 minutes); it comes in the agenda's catchUp. */
export async function catchUp(id: string, from?: number): Promise<LiveAnswer | null> {
  const query = from === undefined ? "" : `&from=${Math.max(0, Math.floor(from))}`;
  return answer(await fetch(`/live/${id}/catch-up?after=${NO_LINES}${query}`, { method: "POST", headers: headers() }));
}

/** The recording being made now, or null. */
export async function current(): Promise<string | null> {
  const response = await fetch("/live/current", { headers: headers() });
  if (!response.ok) return null;
  const { id } = ((await response.json().catch(() => ({}))) as { id?: unknown }) ?? {};
  return typeof id === "string" && /^[0-9a-f]{32}$/.test(id) ? id : null;
}

/**
 * The live answer from line `after` on, as a second window follows it; "gone" when the server no longer has the
 * session (dropped after two quiet minutes, or a restart).
 */
export async function readLive(id: string, after: number): Promise<LiveAnswer | "gone" | null> {
  const response = await fetch(`/live/${id}/lines?after=${Math.max(0, after)}`, { headers: headers() });
  if (response.status === 404) return "gone";
  return answer(response);
}
