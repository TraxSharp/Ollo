# Where your data lives

In the Docker-only setup:

| What | Where | For how long |
|---|---|---|
| A recording in progress | Your browser's storage (IndexedDB), in pieces | Until it's uploaded, then deleted |
| A file you dropped in `~/Ollo/inbox` | That folder | Until the app has it, then deleted (`OLLO_KEEP_RECORDINGS=1` keeps it in `~/Ollo/sent`) |
| The recording in the app | The `ollo_data` Docker volume | Until its transcript is written, then deleted (`OLLO_KEEP_AUDIO=true` keeps it, so the page can play it back) |
| Transcripts, summaries, search indexes, the database | `ollo_data` | Until you delete them |
| Notes | `~/Ollo/notes`, and `ollo_data` | Yours |
| The two keys | The `ollo_keys` and `ollo_synckey` volumes; the user key also in your browser | Until you rotate them |

Nothing leaves your machine. The app's only network route is to the model server on your Mac. The one exception is
one you set up yourself: if you make `~/Ollo/notes` a git repository with a remote, it's pushed there.
[SECURITY.md](../SECURITY.md) has the full picture.

## Deleting everything

```bash
docker compose --profile local down
docker volume rm ollo_data ollo_keys ollo_synckey
rm -rf ~/Ollo
```

Then clear the site's data for 127.0.0.1:5400 in your browser. To make new keys instead, run
`bash ops/docker/local.sh --rotate-keys`.

## This Mac (the Mac app)

When the Mac app runs Ollo on this Mac, there is no Docker: the server, the speech tools and the sync job run as
your own user, with your user's network access. The server listens on `127.0.0.1` only.

| What | Where | For how long |
|---|---|---|
| Meetings: the database, transcripts, summaries, search indexes | `~/Library/Application Support/Ollo/data` | Until you delete them |
| A recording waiting to be transcribed | `intake/` in that folder | Until its transcript is written, then deleted |
| Speech tools and models (about 600 MB, downloaded once you agree, and checked against the SHA-256 sums inside the app) | `~/Library/Application Support/Ollo/stt` | Until you uninstall, or *Re-download* in Settings → Storage |
| Logs (`server.log`, `sync.log`) | `~/Library/Logs/Ollo` | Each is started afresh past 10 MB, keeping one older copy |
| Inbox, notes | `~/Ollo/inbox`, `~/Ollo/notes` | As above |
| The two keys | Your login Keychain (service "Ollo"), in memory only (new each launch), or wherever your key commands read them from, such as a password manager: Settings → General → *Keep them in* | Until you change them |
| The notes repo's access token, for an `https://` remote | Your login Keychain, through git's `osxkeychain` helper, for that repo only | Until you disconnect the repo or uninstall |

**Deleting everything:** Settings → Storage → **Uninstall Ollo…**, with **Also delete my meetings** ticked, removes
the app, its data, speech tools, logs and settings, Ollo's keys in your Keychain, and the notes repo's access token
if Ollo saved it. Your notes and any keys in your password manager stay: remove them with `rm -rf ~/Ollo`, and in
your password manager.
Then clear the site data for `127.0.0.1` in any browser you opened Ollo in. [SECURITY.md](../SECURITY.md#this-mac-the-mac-app) has more.
