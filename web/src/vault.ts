// The Sync control's pieces that need no page: how a vault's git remote is shown, and asking for a sync.

/**
 * A git remote as "host/path", for any git server: scp-style (git@host:path), ssh://, https:// or http://. Any
 * user name or token in it is left out; anything else is shown as it is.
 */
export function shortRemote(remote: string): string {
  const trimmed = remote.trim();
  const url = /^(?:ssh|https?|git):\/\/(?:[^@/]*@)?([^/]+)\/(.+)$/i.exec(trimmed);
  const scp = /^(?:[^@/:]+@)?([^/:]+):(?!\/\/)(.+)$/.exec(trimmed);
  const [host, path] = url ? [url[1], url[2]] : scp ? [scp[1], scp[2]] : [null, trimmed];
  const tidy = path.replace(/\/+$/, "").replace(/\.git$/, "");
  return host ? `${host}/${tidy.replace(/^\/+/, "")}` : tidy;
}

/**
 * Asks for a sync, and once the request has landed with no problem, says so (in the Mac app, its sync job then runs
 * at once rather than on its next check). Answers the problem code, or null.
 */
export async function askForSync(
  request: () => Promise<string | null | undefined>,
  onRequested: () => void,
): Promise<string | null> {
  const problem = await request();
  if (problem) return problem;
  onRequested();
  return null;
}
