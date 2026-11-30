import { SHORTCUTS, type Shortcut } from "./shortcuts";

const GROUPS: Shortcut["group"][] = ["Anywhere", "While recording", "With a meeting open"];

/** Every keyboard shortcut, grouped, each with the button that does the same. */
export function Cheatsheet() {
  return (
    <div className="cheatsheet">
      {GROUPS.map((group) => (
        <section key={group}>
          <h3>{group}</h3>
          <dl>
            {SHORTCUTS.filter((s) => s.group === group).map((s) => (
              <div key={s.id} className="cheat">
                <dt>
                  {s.keys.map((k) => (
                    <kbd key={k}>{k}</kbd>
                  ))}
                </dt>
                <dd>
                  {s.what}
                  <span className="muted small">{s.button}</span>
                </dd>
              </div>
            ))}
          </dl>
        </section>
      ))}
      <p className="muted small">Shortcuts don't fire while you're typing in a box. Esc leaves the box first.</p>
    </div>
  );
}
