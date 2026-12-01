import { useEffect, useState } from "react";
import { settings as readSettings, type SettingsResult } from "./trax/index.g";
import { notifyOn, notifySupported, setNotify } from "./notify";
import { Cheatsheet } from "./Cheatsheet";
import { CorrectionsEditor } from "./Corrections";
import { askApp, inApp } from "./key";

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
        <h2>{inApp() ? "This window" : "This browser"}</h2>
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

      {inApp() && (
        <section>
          <h2>Ollo on this Mac</h2>
          <p className="muted small">
            Where Ollo runs, its AI models, global shortcuts, and the space it uses on disk (with Delete and Uninstall) are
            in the app's own settings.
          </p>
          <p className="setup-actions">
            <button className="primary" onClick={() => askApp("settings.models")}>
              AI models…
            </button>
            <button onClick={() => askApp("settings.general")}>General…</button>
            <button onClick={() => askApp("settings.storage")}>Storage…</button>
          </p>
        </section>
      )}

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
            {inApp() ? (
              <>Read-only here. Change the ones that matter in the app's settings (⌘,).</>
            ) : (
              <>
                Read-only here: they're set where Ollo runs. In the Docker setup, edit <code>.env</code> beside{" "}
                <code>compose.yaml</code> and run <code>ops/docker/local.sh</code> again; with a server, edit{" "}
                <code>server.env</code> and deploy. Keys are only shown as set or not.
              </>
            )}{" "}
            <a href="/trax/dashboard" target="_blank" rel="noreferrer">
              Trax console
            </a>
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
        </details>
      </section>

      <section>
        <h2>Keyboard shortcuts</h2>
        <Cheatsheet />
      </section>
    </div>
  );
}
