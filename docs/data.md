# Where your data lives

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
