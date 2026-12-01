import { StrictMode, useState } from "react";
import { createRoot } from "react-dom/client";
import { configureTrax } from "./trax/index.g";
import { App } from "./App";
import { Logo } from "./Logo";
import { forgetKey, inApp, readKey, saveKey, useKeyForSession } from "./key";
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

function Root() {
  const [key, setKey] = useState<string | null>(() => {
    const k = readKey();
    if (k) connect(k);
    return k;
  });
  const [notice, setNotice] = useState<string | null>(null);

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
            Ollo didn't accept the <strong>Ollo user key</strong> saved in 1Password. If you changed it, update the
            1Password item, then choose View → Reload (⌘R). Or paste the key below for now.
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
