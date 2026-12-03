import { useEffect, useRef, useState } from "react";
import { requestSync, setAutoSync, type TimelineResult } from "./trax/index.g";
import { askApp, inApp, tellAppSyncRequested } from "./key";
import { ago, problemText } from "./format";
import { SYNC_EVENT } from "./shortcuts";
import { askForSync, shortRemote } from "./vault";

type Vault = NonNullable<TimelineResult>["vault"];

const SETUP = "git -C ~/Ollo/notes remote add origin <your repo's URL>";

type Look = { label: string; tone: "syncing" | "done" | "pending" | "bad" | "quiet"; status: string };

/**
 * The Sync button beside Record: one press syncs the Obsidian vault with its git repo (green and turning while it
 * runs); the arrow opens where it stands (repo, last synced, last checked, what moved, conflicts, how to connect).
 */
export function SyncControl({ vault, onChanged, line = false }: { vault: Vault; onChanged: () => Promise<void>; /** The sidebar's status line rather than a button. */ line?: boolean }) {
  const [open, setOpen] = useState(false);
  const [at, setAt] = useState<{ top?: number; bottom?: number; left: number } | null>(null);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const [, tick] = useState(0);
  const box = useRef<HTMLDivElement>(null);

  // The "ago" times stay current, and the details close on a click elsewhere or Escape.
  useEffect(() => {
    const t = window.setInterval(() => tick((n) => n + 1), 30_000);
    return () => window.clearInterval(t);
  }, []);
  // The details float over the page, pinned to the window under the buttons (inside the sidebar they made it scroll).
  useEffect(() => {
    if (!open) return;
    const place = () => {
      const r = box.current?.parentElement?.getBoundingClientRect() ?? box.current?.getBoundingClientRect();
      if (!r) return;
      const width = Math.min(340, window.innerWidth - 32);
      const left = Math.max(16, Math.min(r.left, window.innerWidth - width - 16));
      // Low in the window (the sidebar's status lines), it opens upwards.
      setAt(r.bottom > window.innerHeight / 2 ? { bottom: window.innerHeight - r.top + 6, left } : { top: r.bottom + 6, left });
    };
    place();
    window.addEventListener("resize", place);
    window.addEventListener("scroll", place, true);
    return () => {
      window.removeEventListener("resize", place);
      window.removeEventListener("scroll", place, true);
    };
  }, [open]);
  useEffect(() => {
    if (!open) return;
    const away = (e: MouseEvent) => {
      if (box.current && !box.current.contains(e.target as Node)) setOpen(false);
    };
    const esc = (e: KeyboardEvent) => e.key === "Escape" && setOpen(false);
    document.addEventListener("mousedown", away);
    document.addEventListener("keydown", esc);
    return () => {
      document.removeEventListener("mousedown", away);
      document.removeEventListener("keydown", esc);
    };
  }, [open]);

  const look = lookOf(vault, busy);
  const canSync = vault.state === "Idle" || vault.state === "Failed";

  // From the Mac app's Sync now, the app is told once the request has landed, and runs its sync job then.
  const sync = async (fromApp = false) => {
    setBusy(true);
    setProblem(null);
    try {
      const p = await askForSync(
        async () => (await requestSync({ vault: "notes" }))?.output?.problem,
        fromApp ? tellAppSyncRequested : () => {},
      );
      if (p) {
        setProblem(problemText(p));
        setOpen(true);
      }
      await onChanged();
    } catch (e) {
      setProblem(e instanceof Error ? e.message : String(e));
      setOpen(true);
    } finally {
      setBusy(false);
    }
  };

  // The Mac app's Sync now (its menu, a global shortcut or ollo://sync) does what the button does.
  const syncNow = useRef<() => Promise<void> | void>(() => sync(true));
  syncNow.current = canSync && !busy ? () => sync(true) : () => {};
  useEffect(() => {
    const run = () => void syncNow.current();
    window.addEventListener(SYNC_EVENT, run);
    return () => window.removeEventListener(SYNC_EVENT, run);
  }, []);

  return (
    <div className={line ? `sync-line ${look.tone}` : `split sync ${look.tone}`} ref={box}>
      {line ? (
        <button className="status-line" title={`${look.status}: sync details`} aria-label="Sync details" aria-expanded={open} onClick={() => setOpen((o) => !o)}>
          <span className={`status-dot ${chipTone(look.tone)}`} aria-hidden />
          <span className="status-text">{lineText(vault, look)}</span>
        </button>
      ) : (
        <>
          <button
            className="split-main"
            title={look.status}
            disabled={look.tone === "syncing"}
            onClick={() => (canSync ? void sync() : setOpen((o) => !o))}
          >
            <SyncIcon /> {look.label}
          </button>
          <button className="split-more" aria-label="Sync details" aria-expanded={open} onClick={() => setOpen((o) => !o)}>
            ▾
          </button>
        </>
      )}
      {open && (
        <div className="popover" role="dialog" aria-label="Notes sync" style={at ? { top: at.top, bottom: at.bottom, left: at.left } : { visibility: "hidden" }}>
          <div className="popover-head">
            <strong>Obsidian notes ↔ git</strong>
            <span className={`chip ${chipTone(look.tone)}`}>{look.status}</span>
          </div>
          {vault.remote && (
            <p className="muted small mono" title={vault.remote}>
              {shortRemote(vault.remote)}
            </p>
          )}
          {vault.state !== "NotSetUp" && vault.state !== "Unknown" && (
            <p className="small">
              {vault.lastAuto && vault.syncedAt ? "Auto-synced" : "Synced"} <strong>{ago(vault.syncedAt)}</strong> · checked{" "}
              {ago(vault.checkedAt)}
              {vault.syncedAt && (vault.pulled ?? 0) + (vault.pushed ?? 0) > 0 && (
                <span className="muted"> · last time {vault.pulled ?? 0} in, {vault.pushed ?? 0} out</span>
              )}
            </p>
          )}
          {vault.state === "Idle" && vault.changedFiles > 0 && (
            <p className="small">
              {vault.changedFiles} file{vault.changedFiles === 1 ? "" : "s"} changed here since the last sync.
            </p>
          )}
          {vault.conflicts.length > 0 && (
            <p className="problem small">
              {vault.conflicts.length === 1 ? "1 note was" : `${vault.conflicts.length} notes were`} edited on the same lines
              by two people. This vault's version stayed; the other is beside it as “(conflict …)”.
            </p>
          )}
          {vault.state === "Failed" && <p className="problem small">{failure(vault)}</p>}
          {vault.state === "NotSetUp" && inApp() && (
            <div className="small setup">
              <p>
                Your notes stay on this Mac until you connect a git repo to sync them with (GitHub, Gitea or any git
                server, over https or SSH).
              </p>
              <button className="primary" onClick={() => askApp("settings.notes")}>
                Connect a repo…
              </button>
            </div>
          )}
          {vault.state === "NotSetUp" && !inApp() && (
            <div className="small setup">
              <p>
                Syncing is ready; it needs a git repo to sync with. Your notes are already a git repo
                ({vault.changedFiles} files), and they stay on this machine until you connect one:
              </p>
              <ol>
                <li>Create an empty private repo on any git server (GitHub, Gitea, your own).</li>
                <li>
                  On the Mac, open Ollo's Settings → Notes & Sync and connect it there (https with an access token,
                  or SSH). Without the app, run <code>{SETUP}</code>
                </li>
                <li>Press Sync.</li>
              </ol>
            </div>
          )}
          {vault.state === "Unknown" && <p className="muted small">Waiting for the Mac's sync job to report (every 30 s).</p>}
          {inApp() && vault.state !== "NotSetUp" && (
            <button className="link small" onClick={() => askApp("settings.notes")}>
              Sync settings…
            </button>
          )}
          {!inApp() && vault.state !== "NotSetUp" && vault.state !== "Unknown" && (
            <label className="toggle small">
              <input
                type="checkbox"
                checked={vault.autoSync}
                onChange={async (e) => {
                  setProblem(null);
                  try {
                    const p = (await setAutoSync({ enabled: e.target.checked }))?.output?.problem;
                    if (p) setProblem(problemText(p));
                    await onChanged();
                  } catch (err) {
                    setProblem(err instanceof Error ? err.message : String(err));
                  }
                }}
              />
              Sync on its own once notes have been quiet for 5 minutes
            </label>
          )}
          {problem && <p className="problem small">{problem}</p>}
          {canSync && (
            <button className="primary" onClick={() => void sync()}>
              Sync now
            </button>
          )}
        </div>
      )}
    </div>
  );
}

function lookOf(v: Vault, busy: boolean): Look {
  if (busy || v.state === "SyncRequested") return { label: "Syncing…", tone: "syncing", status: "Waiting for the Mac" };
  switch (v.state) {
    case "Syncing":
      return { label: "Syncing…", tone: "syncing", status: "Syncing" };
    case "NotSetUp":
      return { label: "Sync", tone: "quiet", status: "No git repo yet" };
    case "Failed":
      return { label: "Sync", tone: "bad", status: "Last sync failed" };
    case "Idle":
      return v.changedFiles === 0
        ? { label: "Synced", tone: "done", status: "Up to date" }
        : {
            label: `Sync ${v.changedFiles}`,
            tone: "pending",
            status: `${v.changedFiles} change${v.changedFiles === 1 ? "" : "s"} not synced${v.autoSync ? " · syncs on its own when quiet" : ""}`,
          };
    default:
      return { label: "Sync", tone: "quiet", status: "Checking…" };
  }
}

/** The sidebar's line: where the notes stand, in a few words. */
function lineText(v: Vault, look: Look): string {
  if (look.tone === "syncing") return "Notes syncing…";
  switch (v.state) {
    case "NotSetUp":
      return "Notes on this machine only";
    case "Failed":
      return "Notes sync failed";
    case "Idle":
      return v.changedFiles === 0 ? "Notes synced" : `Notes: ${v.changedFiles} not synced`;
    default:
      return "Notes: checking…";
  }
}

function chipTone(tone: Look["tone"]): string {
  return tone === "syncing" ? "ok" : tone === "done" ? "ok" : tone === "pending" ? "busy" : tone === "bad" ? "bad" : "quiet";
}

function failure(v: Vault): string {
  // The machine moves to Failed on its own when the Mac never picked the request up.
  if (v.error && v.failedAt && (!v.requestedAt || v.failedAt >= v.requestedAt)) return v.error;
  return "The Mac didn't pick up the sync. Is its sync job running?";
}

function SyncIcon() {
  return (
    <svg className="sync-icon" width="15" height="15" viewBox="0 0 16 16" aria-hidden="true">
      <path
        d="M13.5 6.5A5.5 5.5 0 0 0 3.2 4.8M2.5 9.5a5.5 5.5 0 0 0 10.3 1.7M3 2v3h3M13 14v-3h-3"
        fill="none"
        stroke="currentColor"
        strokeWidth="1.6"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </svg>
  );
}
