// Before the page sends its key, it checks that the server answering is the one that holds that key: whatever else
// could be listening on this address (another program that took the port while Ollo was stopped) would get the key
// with the first request otherwise. The server proves it with POST /identity (src/Ollo/Intake/Identity.cs): an
// HMAC-SHA256 of a fresh nonce under the key, which the page computes too, with WebCrypto, and compares. The key itself
// never travels for this. The check runs before the first keyed request, again after any request that fails, and on
// every (re)connect of the GraphQL socket. When a server cannot prove it, the page stops and sends the key no more.

export const IDENTITY_PREFIX = "ollo-identity:";

/** base64url without padding, as the server writes it. */
export function base64url(bytes: Uint8Array): string {
  let text = "";
  for (const byte of bytes) text += String.fromCharCode(byte);
  return btoa(text).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

/** 32 random bytes, base64url: the 43 characters the server accepts. */
export function newNonce(random: (bytes: Uint8Array) => Uint8Array = (bytes) => crypto.getRandomValues(bytes)): string {
  return base64url(random(new Uint8Array(32)));
}

/** The proof a server holding `key` gives for `nonce`. */
export async function expectedProof(key: string, nonce: string, subtle: SubtleCrypto = crypto.subtle): Promise<string> {
  const encode = (text: string) => new TextEncoder().encode(text);
  const hmac = await subtle.importKey("raw", encode(key), { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  return base64url(new Uint8Array(await subtle.sign("HMAC", hmac, encode(IDENTITY_PREFIX + nonce))));
}

/** Compares two proofs in time that depends only on their length. */
export function sameProof(a: string, b: string): boolean {
  if (a.length !== b.length) return false;
  let differ = 0;
  for (let i = 0; i < a.length; i++) differ |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return differ === 0;
}

/** What the check found: the server holds the key, it answered but could not prove it, or nothing answered. */
export type Verdict = "ours" | "notOurs" | "unreachable";

type Post = (url: string, init: RequestInit) => Promise<Response>;

/** Asks whoever answers at this address to prove it holds `key` (the user key), without sending it. */
export async function checkServer(key: string, post: Post, nonce: string = newNonce()): Promise<Verdict> {
  let response: Response;
  try {
    response = await post("/identity", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ nonce, key: "user" }),
      redirect: "error",
      cache: "no-store",
    });
  } catch {
    return "unreachable";
  }
  // Busy or broken is not an answer; ask again next time.
  if (response.status === 429 || response.status >= 500) return "unreachable";
  const body = (await response.json().catch(() => null)) as { proof?: unknown } | null;
  const proof = response.ok && typeof body?.proof === "string" ? body.proof : null;
  if (!proof) return "notOurs";
  return sameProof(proof, await expectedProof(key, nonce)) ? "ours" : "notOurs";
}

/** What a keyed request fails with when the server answering is not the one that holds the key. */
export class NotYourServer extends Error {
  constructor() {
    super("This isn't your Ollo server: it couldn't prove it holds your key, so the key wasn't sent.");
    this.name = "NotYourServer";
  }
}

/**
 * Whether the server has proved it holds the key since the last failure. `ready()` is what every keyed request waits
 * for: it resolves once the server has proved it (checking at most once at a time), and rejects, without the key having
 * been sent, when the server could not prove it or did not answer. Once a server has answered without the proof, it is
 * never asked again and the key is never sent: the page shows that and waits to be reloaded.
 */
export class ServerTrust {
  private state: "unchecked" | "ours" | "notOurs" = "unchecked";
  private checking: Promise<void> | null = null;
  private readonly listeners = new Set<() => void>();
  private readonly key: () => string | null;
  private readonly check: (key: string) => Promise<Verdict>;

  constructor(key: () => string | null, check: (key: string) => Promise<Verdict>) {
    this.key = key;
    this.check = check;
  }

  get notOurs(): boolean {
    return this.state === "notOurs";
  }

  ready(): Promise<void> {
    if (this.state === "ours") return Promise.resolve();
    if (this.state === "notOurs") return Promise.reject(new NotYourServer());
    this.checking ??= this.verify().finally(() => {
      this.checking = null;
    });
    return this.checking;
  }

  /** After a failed request or a reconnect: the server proves itself again before the key is sent next. */
  recheck(): void {
    if (this.state === "ours") this.state = "unchecked";
  }

  /** Calls `listener` when the server turns out not to be ours; returns how to stop. */
  subscribe(listener: () => void): () => void {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  }

  private async verify(): Promise<void> {
    const key = this.key();
    if (!key) throw new Error("There is no key to check the server with.");
    const verdict = await this.check(key);
    if (verdict === "ours") {
      this.state = "ours";
      return;
    }
    if (verdict === "unreachable") throw new Error("Ollo isn't answering.");
    this.state = "notOurs";
    for (const listener of [...this.listeners]) listener();
    throw new NotYourServer();
  }
}

/** Whether a request carries the key: every keyed call the page makes sends it as X-Api-Key. */
export function carriesKey(input: RequestInfo | URL, init?: RequestInit): boolean {
  const headers = new Headers(init?.headers ?? (input instanceof Request ? input.headers : undefined));
  return headers.has("X-Api-Key");
}

/**
 * `fetch`, but a request carrying the key waits until the server has proved it holds it, and a failed one (no answer,
 * or an answer that is not 2xx) has the server prove itself again before the next. Requests without the key pass as
 * they are.
 */
export function guardFetch(inner: typeof fetch, trust: ServerTrust): typeof fetch {
  return async (input, init) => {
    if (!carriesKey(input, init)) return inner(input, init);
    await trust.ready();
    let response: Response;
    try {
      response = await inner(input, init);
    } catch (error) {
      trust.recheck();
      throw error;
    }
    if (!response.ok) trust.recheck();
    return response;
  };
}

/** The GraphQL socket's connection parameters: each (re)connect has the server prove itself before the key is sent. */
export function socketParams(trust: ServerTrust, key: string): () => Promise<Record<string, unknown>> {
  return async () => {
    trust.recheck();
    await trust.ready();
    return { apiKey: key };
  };
}
