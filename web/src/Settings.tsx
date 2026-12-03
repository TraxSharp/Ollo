import { WorkingLine } from "./Working";
import { DeviceDialog } from "./recorder/RecorderBar";
import { saveChoice, savedChoice, supported as canRecord } from "./recorder/capture";
import { useEffect, useState, type ReactNode } from "react";
import { settings as readSettings, type SettingsResult, type TimelineResult } from "./trax/index.g";
import { notifyOn, notifySupported, setNotify } from "./notify";
import { Cheatsheet } from "./Cheatsheet";
import { CorrectionsEditor } from "./Corrections";
import { copyText } from "./copy";
import { TaskAppPicker } from "./Export";
import { MeetingTypesEditor } from "./MeetingTypes";
import { AGENDA_KEY, isWebLink, readAgendaPrefs, TALK_NOTES_KEY, writeAgendaPref } from "./recorder/agenda";
import { askApp, inApp, type AppAction } from "./key";
import { SyncControl } from "./VaultPanel";
import { FlagIcon } from "./icons";
import { liveChecksModel } from "./cloud";
import { contextSignIn, contextSources, type ContextSourceState } from "./recorder/contextApi";

function localStore(): Storage | null {
  try {
    return window.localStorage;
  } catch {
    return null;
  }
}

export type SettingsSection = "general" | "recording" | "models" | "agenda" | "calendar" | "types" | "notes" | "connections" | "mcp" | "keys";

export const SECTIONS: [SettingsSection, string][] = [
  ["general", "General"],
  ["recording", "Recording"],
  ["models", "Models"],
  ["agenda", "Live agenda"],
  ["calendar", "Calendar"],
  ["types", "Meeting types"],
  ["notes", "Notes and sync"],
  ["connections", "Connections"],
  ["mcp", "AI apps (MCP)"],
  ["keys", "Keys"],
];

const mcpUrl = `${window.location.origin}/mcp`;
const claudeCommand = `claude mcp add --transport http ollo ${mcpUrl} --header "X-Api-Key: <your user key>"`;

type Data = NonNullable<TimelineResult>;

/**
 * Settings: a section list on the left and one section at a time. What the page itself keeps (this browser's
 * switches, the task app, word corrections, meeting types) is changed here; what Ollo runs with is shown, and in the
 * Mac app each section points to the app's own Settings window for what only it can change (models, keys, calendar,
 * recording inputs).
 */
export function SettingsView({
  section,
  onSection,
  data,
  onSetup,
  onChanged,
}: {
  section: SettingsSection;
  onSection: (s: SettingsSection) => void;
  data: Data | null;
  onSetup: () => void;
  onChanged: () => Promise<void>;
}) {
  const [settings, setSettings] = useState<SettingsResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    readSettings()
      .then(setSettings)
      .catch((e: unknown) => setError(e instanceof Error ? e.message : String(e)));
  }, []);
  const label = SECTIONS.find(([k]) => k === section)?.[1] ?? "Settings";

  return (
    <div className="settings-view">
      <nav className="settings-nav" aria-label="Settings sections">
        <p className="lab">Settings</p>
        {SECTIONS.map(([k, name]) => (
          <button key={k} className={`nav-item nav-main${section === k ? " on" : ""}`} aria-current={section === k ? "page" : undefined} onClick={() => onSection(k)}>
            {name}
          </button>
        ))}
      </nav>
      <div className="settings-body">
        <div className="settings">
          <h1>{label}</h1>
          {section === "general" && <General settings={settings} error={error} onSetup={onSetup} />}
          {section === "recording" && <Recording />}
          {section === "models" && <Models data={data} settings={settings} />}
          {section === "agenda" && <Agenda />}
          {section === "calendar" && <Calendar />}
          {section === "types" && (
            <section>
              <MeetingTypesEditor />
            </section>
          )}
          {section === "notes" && <NotesSync data={data} onChanged={onChanged} />}
          {section === "connections" && <Connections />}
          {section === "mcp" && <Mcp />}
          {section === "keys" && <Keys />}
        </div>
      </div>
    </div>
  );
}

/** A button to the Mac app's own Settings window, at one of its tabs; nothing in a browser. */
function InApp({ action, children }: { action: AppAction; children: ReactNode }) {
  if (!inApp()) return null;
  return (
    <p>
      <button onClick={() => askApp(action)}>{children}</button>
    </p>
  );
}

function General({ settings, error, onSetup }: { settings: SettingsResult | null; error: string | null; onSetup: () => void }) {
  const [notify, setNotifyState] = useState(notifyOn());
  const [onlyChanged, setOnlyChanged] = useState(false);
  const shown = (settings?.settings ?? []).filter((s) => !onlyChanged || s.changed);
  return (
    <>
      <section>
        <h2>This {inApp() ? "app's page" : "browser"}</h2>
        <label className="toggle">
          <input type="checkbox" checked={notify} disabled={!notifySupported()} onChange={(e) => void setNotify(e.target.checked).then(setNotifyState)} />
          Notify me when a transcript or summary is ready (while this {inApp() ? "window" : "tab"} is in the background)
        </label>
        {notifySupported() && Notification.permission === "denied" && <p className="muted small">The browser is blocking notifications for this page. Allow them in its site settings.</p>}
        <p>
          <button className="link" onClick={onSetup}>
            Show the setup checklist
          </button>
        </p>
      </section>

      <section>
        <h2>Task app</h2>
        <p className="muted small">
          Action items get a button that opens this app with the task filled in, its owner and a link back to the meeting in its notes. Apple Reminders is in
          the Ollo Mac app.
        </p>
        <TaskAppPicker />
      </section>

      <section>
        <h2>Keyboard shortcuts</h2>
        <Cheatsheet />
        <InApp action="settings.shortcuts">Global shortcuts and ollo:// links…</InApp>
      </section>

      <section>
        <details className="advanced">
          <summary>Advanced: every setting Ollo runs with (for troubleshooting)</summary>
          <div className="section-head">
            <label className="toggle small">
              <input type="checkbox" checked={onlyChanged} onChange={(e) => setOnlyChanged(e.target.checked)} /> Only the ones you changed
            </label>
          </div>
          <p className="muted small">
            Read-only here: they're set where Ollo runs. {inApp() ? "In the Mac app, its Settings window sets them." : <>In the Docker setup, edit <code>.env</code> beside <code>compose.yaml</code> and run <code>ops/docker/local.sh</code> again; with a server, edit <code>server.env</code> and deploy.</>}{" "}
            Keys are only shown as set or not.{" "}
            <a href="/trax/dashboard" target="_blank" rel="noreferrer">
              Trax console
            </a>
          </p>
          {error && <p className="problem">{error}</p>}
          {!settings && !error && <WorkingLine>Loading…</WorkingLine>}
          <table className="settings-table">
            <tbody>
              {shown.map((s) => (
                <tr key={s.name} className={s.changed ? "changed" : ""}>
                  <th scope="row">
                    {s.name}
                    <code className="small">{s.variable}</code>
                  </th>
                  <td>
                    <span className={`setting-value${s.value == null ? " muted" : ""}`}>{s.value ?? "not set"}</span>
                    {s.changed && !s.secret && <span className="chip quiet">changed</span>}
                    {!s.secret && s.default != null && s.changed && <span className="muted small"> default {s.default}</span>}
                    <p className="muted small">{s.description}</p>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </details>
      </section>
    </>
  );
}

function Recording() {
  const [inputs, setInputs] = useState(savedChoice);
  const [choosing, setChoosing] = useState(false);
  return (
    <>
      <section>
        <h2>What to record</h2>
        {inApp() ? (
          <>
            <p className="muted small">Your microphone and the call's side (everything this Mac plays, or BlackHole) are set in the Mac app, so Record starts right away. Record's ▾ changes them for one meeting.</p>
            <InApp action="settings.recording">Open Recording in the Mac app's Settings…</InApp>
          </>
        ) : canRecord() ? (
          <>
            <p className="muted small">Record uses these every time, so it starts right away; its ▾ changes them for one meeting.</p>
            <p>
              {inputs ? (
                <>
                  You: <strong>{inputs.micLabel || "a microphone"}</strong> · The call: <strong>{inputs.callLabel || "nobody else (just the microphone)"}</strong>
                </>
              ) : (
                <span className="muted">Not chosen yet: the first Record asks.</span>
              )}{" "}
              <button className="link" onClick={() => setChoosing(true)}>
                {inputs ? "Change…" : "Choose…"}
              </button>
            </p>
            {choosing && (
              <DeviceDialog
                error={null}
                busy={false}
                saveOnly
                onCancel={() => setChoosing(false)}
                onStart={(choice) => {
                  saveChoice(choice);
                  setInputs(choice);
                  setChoosing(false);
                }}
              />
            )}
          </>
        ) : (
          <p className="muted">Recording isn't available in this browser: it needs Safari, Chrome or Firefox on an https address, or the Ollo app. Importing a file still works.</p>
        )}
      </section>
      <section>
        <h2>Word corrections</h2>
        <CorrectionsEditor />
      </section>
    </>
  );
}

const PROVIDERS: [string, string, string][] = [
  ["anthropic", "Anthropic", "Claude writes summaries and answers the live checks. Your transcripts go to Anthropic."],
  ["openai", "OpenAI", "GPT models. Your transcripts go to OpenAI."],
  ["custom", "Another provider", "Any OpenAI-compatible HTTPS address, such as OpenRouter or Groq."],
];

/** Where the models run: on this Mac or your network, or a cloud provider; which one is set where Ollo runs. */
function Models({ data, settings }: { data: Data | null; settings: SettingsResult | null }) {
  const value = (name: string) => settings?.settings.find((s) => s.name === name)?.value ?? null;
  const provider = value("Cloud:Provider")?.toLowerCase() ?? null;
  const cloud = !!provider && PROVIDERS.some(([k]) => k === provider) && data?.models.some((m) => m.cloud) !== false;
  const models = data?.models ?? [];
  const local = (role: string) => models.find((m) => m.role === role && !m.cloud);
  const remote = (role: string) => models.find((m) => m.role === role && m.cloud);
  const liveChecks = liveChecksModel(models, value);
  const keptLocal = (data?.projects ?? []).filter((p) => p.keepLocal && !p.archived);
  const row = (name: string, model: string | null | undefined, connected: boolean | undefined) => (
    <div className="model-pick">
      <span className="muted small">{name}</span>
      <span className="model-name">
        {model ?? <span className="muted">not set</span>}
        {connected !== undefined && <span className={`pill ${connected ? "ok" : "bad"}`}>{connected ? "ready" : "off"}</span>}
      </span>
    </div>
  );
  return (
    <>
      <p className="muted">Speech is always recognized on {inApp() ? "this Mac" : "the machine Ollo runs on"}. Summaries, Ask and the live agenda use the model chosen here.</p>
      <div className={`radio${cloud ? "" : " on"}`} aria-current={cloud ? undefined : "true"}>
        <span className="radio-dot" aria-hidden />
        <div className="radio-body">
          <strong>On this Mac or my network</strong>
          <span className="muted small">LM Studio or Ollama. Nothing leaves your machines.</span>
          <div className="model-grid">
            {row("Summaries", local("summaries")?.name ?? value("Model"), local("summaries")?.connected)}
            {row("Live checks", liveChecks?.name, liveChecks?.connected)}
            {row("Search by meaning", local("search")?.name ?? value("EmbeddingModel"), local("search")?.connected)}
          </div>
        </div>
      </div>
      {PROVIDERS.map(([k, name, about]) => {
        const on = cloud && provider === k;
        return (
          <div key={k} className={`radio${on ? " on" : ""}`} aria-current={on ? "true" : undefined}>
            <span className="radio-dot" aria-hidden />
            <div className="radio-body">
              <strong>
                {name} <span className="pill busy">cloud</span>
              </strong>
              <span className="muted small">{about}</span>
              {on && (
                <div className="model-grid">
                  {row("Summaries", remote("summaries")?.name ?? value("Cloud:Model"), remote("summaries")?.connected)}
                  {row("Live checks", remote("decisions")?.name ?? value("Cloud:DecisionModel"), remote("decisions")?.connected)}
                  {row("Agreed to", value("Cloud:Consent"), undefined)}
                </div>
              )}
            </div>
          </div>
        );
      })}
      <div className="card kept-local">
        <span className="kept-icon">
          <FlagIcon />
        </span>
        <div>
          <strong>Projects kept local</strong>
          <p className="muted small">
            {keptLocal.length > 0
              ? `${keptLocal.map((p) => p.name).join(", ")} never ${keptLocal.length === 1 ? "goes" : "go"} to a cloud model, whatever is chosen above.`
              : "None yet. A project kept local never goes to a cloud model, whatever is chosen above."}{" "}
            Change it from the project's ⋯ menu in the sidebar.
          </p>
        </div>
      </div>
      {inApp() ? (
        <InApp action="settings.models">Change models in the Mac app's Settings…</InApp>
      ) : (
        <p className="muted small">
          Chosen where Ollo runs: <code>ops/docker/local.sh</code> asks (its <code>--cloud</code> turns a cloud model on, after its warning), or <code>.env</code> and{" "}
          <code>server.env</code>. Every value is under General → Advanced.
        </p>
      )}
    </>
  );
}

function Agenda() {
  const [prefs, setPrefs] = useState(() => readAgendaPrefs(localStore()));
  return (
    <section>
      <p className="muted small">While you record, the main window shows the live agenda first and the transcript beside it.</p>
      <label className="toggle">
        <input
          type="checkbox"
          checked={prefs.on}
          onChange={(e) => {
            writeAgendaPref(localStore(), AGENDA_KEY, e.target.checked);
            setPrefs(readAgendaPrefs(localStore()));
          }}
        />
        Live agenda while recording: open questions, the Brief ticking off, sections, earlier meetings (the model checks the newest lines every 20 seconds)
      </label>
      <label className="toggle">
        <input
          type="checkbox"
          checked={prefs.talkNotes}
          disabled={!prefs.on}
          onChange={(e) => {
            writeAgendaPref(localStore(), TALK_NOTES_KEY, e.target.checked);
            setPrefs(readAgendaPrefs(localStore()));
          }}
        />
        Talk-time notes: a quiet note when I've talked 3 minutes without the call side speaking
      </label>
    </section>
  );
}

function Calendar() {
  return (
    <section>
      <p className="muted small">
        With the calendar on, the Mac app names each recording after the event happening now, offers its people as speaker names, picks the project of
        earlier meetings with the same title, shows the next event on Home, and can remind you to record. Calendars are read on the Mac and never sent
        anywhere (only a meeting's title, when it takes the event's).
      </p>
      {inApp() ? <InApp action="settings.calendar">Open Calendar in the Mac app's Settings…</InApp> : <p className="muted">Only the Ollo Mac app reads calendars.</p>}
    </section>
  );
}

function NotesSync({ data, onChanged }: { data: Data | null; onChanged: () => Promise<void> }) {
  return (
    <section>
      <p className="muted small">Every meeting is also a Markdown note in an Obsidian vault, synced with a git repo of yours when you connect one.</p>
      {data && <SyncControl vault={data.vault} onChanged={onChanged} />}
      <InApp action="settings.notes">Open Notes & Sync in the Mac app's Settings…</InApp>
    </section>
  );
}

const signInProblems: Record<string, string> = {
  NOT_SET_UP: "Set its address first.",
  NO_SOURCE: "This source has no sign-in.",
  UNREACHABLE: "Ollo didn't answer.",
};

/**
 * The context sources: where an issue or pull request named in a meeting is looked up (GitHub and the context servers).
 * Their addresses, the GitHub token and the repository aliases are set where Ollo runs; a context server signs in from
 * here, with its device sign-in (open the link, check the code, allow it).
 */
function Connections() {
  const [sources, setSources] = useState<ContextSourceState[] | null>(null);
  const [failed, setFailed] = useState(false);
  const [busy, setBusy] = useState<string | null>(null);
  const [problem, setProblem] = useState<{ key: string; text: string } | null>(null);
  const load = () =>
    contextSources().then((s) => {
      setFailed(s === null);
      if (s) setSources(s);
    });
  useEffect(() => {
    void load();
  }, []);
  // While a sign-in waits in the browser, ask every 2 seconds until it is signed in or the code runs out.
  const waiting = sources?.some((s) => s.signingIn && !s.signedInAs && new Date(s.signingIn.expiresAt).getTime() > Date.now()) ?? false;
  useEffect(() => {
    if (!waiting) return;
    const t = window.setInterval(() => void load(), 2000);
    return () => window.clearInterval(t);
  }, [waiting]);

  const sign = (source: ContextSourceState, on: boolean) => {
    setBusy(source.key);
    setProblem(null);
    void contextSignIn(source.key, on)
      .then((r) => {
        if ("state" in r) {
          setSources((all) => all?.map((s) => (s.key === source.key ? r.state : s)) ?? [r.state]);
          if (on && r.state.signingIn && isWebLink(r.state.signingIn.link)) window.open(r.state.signingIn.link, "_blank", "noopener");
        } else setProblem({ key: source.key, text: signInProblems[r.problem] ?? `${source.name} didn't answer${r.message ? `: ${r.message}` : "."}` });
      })
      .finally(() => setBusy(null));
  };

  return (
    <section>
      <p className="muted small">
        When someone names an issue or pull request in a meeting ("PR 238 in WidgetShop"), the live agenda shows what these know of it. Only the reference
        (owner/repo#238) is sent to them, never what was said, and nothing from a project kept local.
      </p>
      <p className="muted small">
        GitHub's token, the owners, the repository aliases and the context servers' addresses are set{" "}
        {inApp() ? "in the Mac app's Settings → Connections" : (
          <>
            where Ollo runs (its <code>Ollo:Context:*</code> settings)
          </>
        )}
        .
      </p>
      {failed && !sources && <p className="problem">Ollo didn't answer. Try again in a moment.</p>}
      {!sources && !failed && <WorkingLine>Loading…</WorkingLine>}
      {sources?.length === 0 && <p className="muted">No sources are set up.</p>}
      {sources?.map((s) => {
        const signIn = s.signingIn && !s.signedInAs && new Date(s.signingIn.expiresAt).getTime() > Date.now() ? s.signingIn : null;
        return (
          <div key={s.key} className="card connection">
            <div className="connection-head">
              <strong>{s.name}</strong>
              <span className={`pill ${s.problem ? "bad" : s.configured ? "ok" : ""}`}>{s.problem ? "not working" : s.configured ? "set up" : "not set up"}</span>
            </div>
            <p className="muted small">
              {[
                s.where,
                s.signedInAs ? `signed in as ${s.signedInAs}` : null,
                s.repositories != null ? `${s.repositories} ${s.repositories === 1 ? "repository" : "repositories"}` : null,
              ]
                .filter(Boolean)
                .join(" · ") || (s.configured ? "Not asked yet." : "Not set up.")}
            </p>
            {s.problem && <p className="problem small">{s.problem}</p>}
            {s.signsIn && (
              <p>
                {s.signedInAs ? (
                  <button disabled={busy === s.key} onClick={() => sign(s, false)}>
                    Sign out
                  </button>
                ) : (
                  <button className={signIn ? undefined : "primary"} disabled={busy === s.key} onClick={() => sign(s, true)}>
                    {signIn ? "Start again" : "Sign in…"}
                  </button>
                )}
              </p>
            )}
            {signIn && (
              <div className="connection-sign-in" role="status">
                <p className="small">
                  Check that the page shows this code, then allow it:{" "}
                  <code className="connection-code">{signIn.code}</code>
                </p>
                <p className="small">
                  <a href={isWebLink(signIn.link) ? signIn.link : undefined} target="_blank" rel="noreferrer noopener">
                    Open the sign-in page
                  </a>{" "}
                  <span className="muted">
                    · the code works until {new Date(signIn.expiresAt).toLocaleTimeString(undefined, { hour: "numeric", minute: "2-digit" })}
                  </span>
                </p>
              </div>
            )}
            {problem?.key === s.key && <p className="problem small">{problem.text}</p>}
          </div>
        );
      })}
    </section>
  );
}

function Mcp() {
  const [copied, setCopied] = useState<boolean | null>(null);
  return (
    <section>
      <p className="muted small">
        Claude Code, Claude Desktop, Cursor and other MCP apps can read your meetings here, with your user key. They change nothing. The app's model reads
        what it fetches: with a cloud model, those meetings go to its provider.
      </p>
      <p>
        <code>{mcpUrl}</code>
      </p>
      <p>
        <code className="small">{claudeCommand}</code>{" "}
        <button className="link" onClick={() => void copyText(claudeCommand).then(setCopied)}>
          Copy
        </button>{" "}
        {copied === true && <span className="muted small">Copied. Put your user key in it.</span>}
        {copied === false && <span className="problem small">The browser refused to copy.</span>}
      </p>
    </section>
  );
}

function Keys() {
  return (
    <section>
      {inApp() ? (
        <>
          <p className="muted small">
            The Mac app keeps Ollo's keys (the user key this page signs in with, and the sync key) where you chose: this Mac's Keychain, a password manager's
            command, or in memory until it quits.
          </p>
          <InApp action="settings.general">Open the keys in the Mac app's Settings…</InApp>
        </>
      ) : (
        <p className="muted small">
          This tab is signed in with your Ollo user key, kept only until the tab closes. The keys themselves are set where Ollo runs (<code>ops/keys.sh</code>
          ); General → Advanced shows them only as set or not. Sign out is at the foot of the sidebar.
        </p>
      )}
    </section>
  );
}
