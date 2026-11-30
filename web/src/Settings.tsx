import { useEffect, useState } from "react";
import { settings as readSettings, type SettingsResult } from "./trax/index.g";
import { notifyOn, notifySupported, setNotify } from "./notify";
import { SHORTCUTS } from "./shortcuts";
import { CorrectionsEditor } from "./Corrections";

/** Every setting the app runs with (read-only: they live in its environment), and this browser's own preferences. */
export function SettingsView({ onSetup }: { onSetup: () => void }) {
  const [data, setData] = useState<SettingsResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notify, setNotifyState] = useState(notifyOn());
  const [onlyChanged, setOnlyChanged] = useState(false);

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
        {notifySupported() && Notification.permission === "denied" && (
          <p className="muted small">The browser is blocking notifications for this page. Allow them in its site settings.</p>
        )}
        <p>
          <button className="link" onClick={onSetup}>
            Show the setup checklist
          </button>
        </p>
      </section>

      <section>
        <h2>Corrections</h2>
        <CorrectionsEditor />
      </section>

      <section>
        <div className="section-head">
          <h2>The app's settings</h2>
          <label className="toggle small">
            <input type="checkbox" checked={onlyChanged} onChange={(e) => setOnlyChanged(e.target.checked)} /> Only the ones you changed
          </label>
        </div>
        <p className="muted small">
          Read-only here: they're set where the app runs. In the Docker setup, edit <code>.env</code> beside{" "}
          <code>compose.yaml</code> (<code>OLLO_TIMEZONE</code>, <code>OLLO_MODEL_URL</code>, <code>OLLO_MODEL</code>,{" "}
          <code>OLLO_KEEP_AUDIO</code>) and run <code>ops/docker/local.sh</code> again; with a server, edit <code>server.env</code>{" "}
          and deploy. Keys are only shown as set or not.
        </p>
        {error && <p className="problem">{error}</p>}
        {!data && !error && <p className="muted">Loading…</p>}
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
      </section>

      <section>
        <h2>Keyboard shortcuts</h2>
        <ShortcutList />
      </section>
    </div>
  );
}

export function ShortcutList() {
  return (
    <dl className="shortcuts">
      {SHORTCUTS.map(([keys, what]) => (
        <div key={keys}>
          <dt>
            {keys.split(" ").map((k) => (
              <kbd key={k}>{k}</kbd>
            ))}
          </dt>
          <dd>{what}</dd>
        </div>
      ))}
    </dl>
  );
}
