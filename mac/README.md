# Ollo for Mac

The page in a window of its own, and an Ollo item in the menu bar. The browser keeps working as before; use
either.

```bash
bash mac/build.sh             # → mac/build/Ollo.app
bash mac/build.sh --install   # also copies it to /Applications and opens it
```

Needs only the Xcode command line tools. It is signed ad hoc, which is enough on your own Mac.

- **The window** shows the page your server serves, so it is always the same version as in the browser. Closing it
  only hides it: a recording goes on, and the app stays in the menu bar. Links that leave the server open in your
  browser.
- **The menu bar item** opens the window or the page in the browser, turns Open at Login on and off, and changes the
  server.
- **The user key comes from 1Password, and only from there.** At launch, and on View → Reload (⌘R), the app runs
  `op read` on "Ollo user key" and hands the key to the page in memory. It is never written to disk: not to the
  page's storage, not to the Keychain, not to a file. If 1Password says no, the window says so; fix it and press ⌘R.

## Settings

The first launch takes the server from the sync job (`ops/mac/install.sh`) if it is installed, or asks for it. None
of these is a secret:

```bash
defaults write net.ollo.app ServerURL https://ollo.<tailnet>.ts.net
defaults write net.ollo.app UserKeyRef "op://Private/Ollo user key/password"   # default: the sync job's vault
defaults write net.ollo.app OpPath /opt/homebrew/bin/op                           # if op is somewhere else
```

## Not yet

The sync job (`ops/mac/ollo-sync.sh`, every 30 s) still does the syncing. It moves into this app next, driven by
the server's subscriptions in place of polling.
