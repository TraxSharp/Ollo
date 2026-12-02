import { WorkingLine } from "./Working";
import { DeviceDialog } from "./recorder/RecorderBar";
import { saveChoice, savedChoice, supported as canRecord } from "./recorder/capture";
import { useEffect, useState } from "react";
import { settings as readSettings, type SettingsResult } from "./trax/index.g";
import { notifyOn, notifySupported, setNotify } from "./notify";
import { Cheatsheet } from "./Cheatsheet";
import { CorrectionsEditor } from "./Corrections";
import { copyText } from "./copy";
import { TaskAppPicker } from "./Export";
import { MeetingTypesEditor } from "./MeetingTypes";
import { AGENDA_KEY, readAgendaPrefs, TALK_NOTES_KEY, writeAgendaPref } from "./recorder/agenda";

function localStore(): Storage | null {
  try {
    return window.localStorage;
  } catch {
    return null;
  }
}

/**
 * Settings in a browser: this browser's preferences, the word corrections, and every setting Ollo runs with (read-only).
 * The Mac app doesn't show this page: its own Settings window (⌘,) is the one place for settings there.
 */
const mcpUrl = `${window.location.origin}/mcp`;
const claudeCommand = `claude mcp add --transport http ollo ${mcpUrl} --header "X-Api-Key: <your user key>"`;

export function SettingsView({ onSetup }: { onSetup: () => void }) {
  const [data, setData] = useState<SettingsResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notify, setNotifyState] = useState(notifyOn());
  const [onlyChanged, setOnlyChanged] = useState(false);
  const [inputs, setInputs] = useState(savedChoice);
  const [choosing, setChoosing] = useState(false);
  const [copied, setCopied] = useState<boolean | null>(null);
  const [prefs, setPrefs] = useState(() => readAgendaPrefs(localStore()));

  useEffect(() => {
    readSettings()
      .then(setData)
      .catch((e: unknown) => setError(e instanceof Error ? e.message : String(e)));
  }, []);

  const shown = (data?.settings ?? []).filter((s) => !onlyChanged || s.changed);
  return (
    <div className="settings">
      <section>
        <h2>This browser</h2>
        <label className="toggle">
          <input
            type="checkbox"
            checked={notify}
            disabled={!notifySupported()}
            onChange={(e) => void setNotify(e.target.checked).then(setNotifyState)}
          />
          Notify me when a transcript or summary is ready (while this tab is in the background)
        </label>
        <label className="toggle">
          <input
            type="checkbox"
            checked={prefs.on}
            onChange={(e) => {
              writeAgendaPref(localStore(), AGENDA_KEY, e.target.checked);
              setPrefs(readAgendaPrefs(localStore()));
            }}
          />
          Live agenda while recording: open questions, the Brief ticking off, sections, earlier meetings (the model checks the
          newest lines every 20 seconds)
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
        {notifySupported() && Notification.permission === "denied" && (
          <p className="muted small">The browser is blocking notifications for this page. Allow them in its site settings.</p>
        )}
        <p>
          <button className="link" onClick={onSetup}>
            Show the setup checklist
          </button>
        </p>
      </section>

      {canRecord() && (
        <section>
          <h2>Recording</h2>
          <p className="muted small">Record uses these every time, so it starts right away; its ▾ changes them for one meeting.</p>
          <p>
            {inputs ? (
              <>
                You: <strong>{inputs.micLabel || "a microphone"}</strong> · The call:{" "}
                <strong>{inputs.callLabel || "nobody else (just the microphone)"}</strong>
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
        </section>
      )}

      <section>
        <h2>Task app</h2>
        <p className="muted small">
          Action items get a button that opens this app with the task filled in, its owner and a link back to the meeting
          in its notes. Apple Reminders is in the Ollo Mac app.
        </p>
        <TaskAppPicker />
      </section>

      <section>
        <h2>Corrections</h2>
        <CorrectionsEditor />
      </section>

      <section>
        <h2>AI apps</h2>
        <p className="muted small">
          Claude Code, Claude Desktop, Cursor and other MCP apps can read your meetings here, with your user key. They
          change nothing. The app's model reads what it fetches: with a cloud model, those meetings go to its provider.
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

      <section>
        <h2>Meeting types</h2>
        <MeetingTypesEditor />
      </section>

      <section>
        <details className="advanced">
          <summary>Advanced: every setting Ollo runs with (for troubleshooting)</summary>
          <div className="section-head">
            <label className="toggle small">
              <input type="checkbox" checked={onlyChanged} onChange={(e) => setOnlyChanged(e.target.checked)} /> Only the ones you
              changed
            </label>
          </div>
          <p className="muted small">
            Read-only here: they're set where Ollo runs. In the Docker setup, edit <code>.env</code> beside{" "}
            <code>compose.yaml</code> and run <code>ops/docker/local.sh</code> again; with a server, edit <code>server.env</code>{" "}
            and deploy. Keys are only shown as set or not.{" "}
            <a href="/trax/dashboard" target="_blank" rel="noreferrer">
              Trax console
            </a>
          </p>
          {error && <p className="problem">{error}</p>}
          {!data && !error && <WorkingLine>Loading…</WorkingLine>}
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

      <section>
        <h2>Keyboard shortcuts</h2>
        <Cheatsheet />
      </section>
    </div>
  );
}
