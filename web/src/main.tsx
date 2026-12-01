import { StrictMode, useEffect, useState } from "react";
import { createRoot } from "react-dom/client";
import { configureTrax } from "./trax/index.g";
import { App } from "./App";
import { Logo } from "./Logo";
import { askApp, forgetKey, inApp, readKey, redeemHandoff, saveKey, takeHandoff, useKeyForSession } from "./key";
import { Working } from "./Working";
import "./styles.css";

// The page is served by the host itself, so GraphQL is on this origin (127.0.0.1:5400 through the tunnel).
function connect(key: string) {
  useKeyForSession(key);
  const origin = window.location.origin;
  configureTrax({
    url: `${origin}/trax/graphql`,
    socketUrl: `${origin.replace(/^http/, "ws")}/trax/graphql`,
    headers: () => ({ "X-Api-Key": key }),
    connectionParams: () => ({ apiKey: key }),
    user: "user",
  });
}

// "Open in Browser" from the Mac app hands the key over as a one-time code; it's swapped once, as the page loads.
const handoff = takeHandoff();
const fromHandoff: Promise<string | null> | null = handoff ? redeemHandoff(handoff).catch(() => null) : null;

function Root() {
  const [key, setKey] = useState<string | null>(() => {
    if (fromHandoff) return null;
    const k = readKey();
    if (k) connect(k);
    return k;
  });
  const [handingOver, setHandingOver] = useState(fromHandoff !== null);
  const [notice, setNotice] = useState<string | null>(null);
  useEffect(() => {
    if (!fromHandoff) return;
    let live = true;
    void fromHandoff.then((handed) => {
      if (!live) return;
      const k = handed ?? readKey();
      if (!k) setNotice("The link from the Mac app had expired. Choose Open in Browser again, or paste your key.");
      if (k) connect(k);
      setKey(k);
      setHandingOver(false);
    });
    return () => {
      live = false;
    };
  }, []);

  if (handingOver)
    return (
      <div className="loading-screen">
        <Working size={72} tile />
      </div>
    );

  // In the Mac app the key comes from the app, never typed: without one (the app is restarting Ollo with new
  // keys, say) the page waits for the app to load it again, rather than asking for a key nobody has seen.
  if (!key && inApp()) return <Reconnecting notice={notice} />;
  if (!key)
    return (
      <KeyGate
        notice={notice}
        onKey={(k) => {
          saveKey(k);
          connect(k);
          setNotice(null);
          setKey(k);
        }}
      />
    );
  return (
    <App
      onSignOut={(why) => {
        forgetKey();
        setNotice(why ?? null);
        setKey(null);
      }}
    />
  );
}

/** In the Mac app, while it brings Ollo back (new keys, a restart): the moving mark, then a way to reload. */
function Reconnecting({ notice }: { notice: string | null }) {
  const [slow, setSlow] = useState(false);
  useEffect(() => {
    const timer = window.setTimeout(() => setSlow(true), 10_000);
    return () => window.clearTimeout(timer);
  }, []);
  return (
    <div className="loading-screen reconnecting">
      <Working size={72} tile />
      <h1>Reconnecting to Ollo…</h1>
      <p className="muted">It's starting again with its keys. This takes a few seconds.</p>
      {slow && (
        <>
          {notice && <p className="muted small">{notice}</p>}
          <button className="primary" onClick={() => askApp("reload")}>
            Reload
          </button>
        </>
      )}
    </div>
  );
}

function KeyGate({ notice, onKey }: { notice: string | null; onKey: (key: string) => void }) {
  const [value, setValue] = useState("");
  const trimmed = value.trim();
  return (
    <main className="gate">
      <form
        className="gate-card"
        onSubmit={(e) => {
          e.preventDefault();
          if (trimmed.length >= 32) onKey(trimmed);
        }}
      >
        <h1>
          <Logo height={34} />
        </h1>
        {inApp() ? (
          <p>
            Ollo didn't accept the <strong>Ollo user key</strong> the app keeps for this Mac. Check it in Settings →
            General, then choose View → Reload (⌘R). Or paste the key below for now.
          </p>
        ) : (
          <p>
            Paste your <strong>Ollo user key</strong> to sign in. It's in your password manager as “Ollo user key”
            (the setup printed it once). It stays in this browser only.
          </p>
        )}
        {notice && <p className="gate-notice">{notice}</p>}
        <input
          type="password"
          autoFocus
          autoComplete="off"
          placeholder="40 letters and digits"
          value={value}
          onChange={(e) => setValue(e.target.value)}
          aria-label="Ollo user key"
        />
        <button type="submit" className="primary" disabled={trimmed.length < 32}>
          Open
        </button>
      </form>
    </main>
  );
}

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <Root />
  </StrictMode>,
);
