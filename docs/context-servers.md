# Context servers

A context server is any tracker that speaks Ollo's own protocol, described here. Ollo knows only what this page says:
no tracker's concepts, names or internal ids. Set its address in the Mac app's **Settings → Connections** (or
`Ollo:Context:Servers:0:Url`, `…:1:Url`, … where Ollo runs), sign in from the page's **Settings → Connections**, and
the live agenda shows what it knows of every issue or pull request a meeting names, beside GitHub's.

This is protocol version 1. Version 2 is the same protocol as a GraphQL schema, [ollo-context.graphql](ollo-context.graphql)
([context-servers-graphql.md](context-servers-graphql.md)). Ollo asks for version 2 first (`server` at
`{base}/ollo/graphql`) and speaks this version to a server that doesn't answer it. Sign-in below is the same for both,
and live sessions stay on this version for now. The examples use a server named "Tracker" at `https://tracker.example.org`.

## Words

- **ref**: `owner/repo#number`, an issue or pull request in a GitHub repository.
- **Opaque**: a string Ollo keeps and sends back unchanged, and never reads (a question's id, a filing offer's `how`).

## Transport

- HTTPS, or plain HTTP only to this Mac or a private address (Ollo checks the address each connection goes to). Ollo
  reaches only the server's own host and port, and follows no redirect.
- JSON bodies, UTF-8. Every path below is under `{base}/ollo/v1`, where `{base}` is the address the person set:
  `https://tracker.example.org/ollo/v1/items/acme/Widgets/230`.
- Authenticated calls carry `Authorization: Bearer <access_token>`. A 401 means: Ollo renews the access token once and
  tries again; refused again, it asks the person to sign in.
- Errors: any non-2xx status, with `{ "error": "<code>", "message": "<for a person>" }`. Ollo shows `message` (cut at
  300 characters) where it says what went wrong.
- Ollo waits 15 seconds for an answer, and reads at most 4 MB of one.

## Discovery (no auth)

`GET /ollo/v1` →

```json
{ "name": "Tracker", "version": 1, "features": ["questions", "filing", "brief"] }
```

`name` is what Ollo shows (its host until it has answered). `version` must be there. `features` lists the optional
parts the server has: `questions` (an item's question, and answers), `brief` (what waits on you), `filing` (taking a
meeting's work), `sessions` (live working sessions a meeting can take part in). A part not listed is never called. Ollo keeps this answer 15 minutes.

## Sign-in (no auth)

The OAuth 2.0 Device Authorization Grant ([RFC 8628](https://www.rfc-editor.org/rfc/rfc8628)), with refresh tokens.

1. `POST /ollo/v1/device`, body `{ "client_id": "ollo" }` →
   `{ "device_code", "user_code", "verification_uri", "verification_uri_complete"?, "expires_in", "interval" }`.
   Ollo opens `verification_uri_complete` (or `verification_uri`) in the browser and shows `user_code` to check.
2. Ollo polls `POST /ollo/v1/token`, body
   `{ "grant_type": "urn:ietf:params:oauth:grant-type:device_code", "device_code", "client_id": "ollo" }`, every
   `interval` seconds (5 when not given):
   - allowed: `{ "access_token", "token_type": "Bearer", "expires_in", "refresh_token" }`;
   - not yet: 400 `{ "error": "authorization_pending" }`;
   - too often: 400 `{ "error": "slow_down" }`, and Ollo waits 5 seconds more from then on;
   - over: 400 `{ "error": "expired_token" }` or `{ "error": "access_denied" }`, and Ollo stops.
3. Ollo asks `GET /ollo/v1/me` (with the new access token) for whom it signed in as, to show in Settings.
4. Renewing: `POST /ollo/v1/token`, body `{ "grant_type": "refresh_token", "refresh_token", "client_id": "ollo" }` →
   the same answer as above. `refresh_token` may be the one sent, or a new one (Ollo then keeps the new one). 400
   `{ "error": "invalid_grant" }` signs Ollo out: the person signs in again.
5. Signing out: `POST /ollo/v1/revoke`, body `{ "token": "<refresh_token>" }` → 204
   ([RFC 7009](https://www.rfc-editor.org/rfc/rfc7009)). Ollo forgets the tokens whether or not this succeeds.

Ollo keeps the refresh token on disk, readable by the person's user only, writes it before it counts as signed in,
keeps access tokens in memory, and never logs either.

## Who (auth)

`GET /ollo/v1/me` → `{ "login": "kim", "name": "Kim Lee" }` (`name` optional).

## Repositories (auth)

`GET /ollo/v1/repositories` →

```json
{ "repositories": [ { "owner": "acme", "repo": "Widgets", "spoken": ["widgets app"] }, { "owner": "acme", "repo": "Gadgets" } ] }
```

The repositories people may name in a meeting. `spoken` (optional) adds names people say for one. Ollo reads this
every 15 minutes or so, and after a sign-in.

## An item (auth)

`GET /ollo/v1/items/{owner}/{repo}/{number}` → 404 when the server doesn't know it, else:

```json
{
  "kind": "issue",
  "title": "Keep the zip code between steps",
  "state": "Review",
  "url": "https://tracker.example.org/acme/Widgets/230",
  "notes": [ { "label": "Decided", "text": "Keep it in the session", "url": null } ],
  "question": null
}
```

- `kind`: `issue` or `pullRequest`.
- `state` and the notes' labels are the server's own words, shown as given. Ollo shows up to 20 notes.
- `question` (with feature `questions`): when a person waits to be asked something about the item. One thing asked:

  ```json
  {
    "id": "q-1",
    "asker": "design review",
    "text": "Where should the zip code live?",
    "options": [ { "label": "Session", "description": "Lost when the tab closes", "recommended": true } ],
    "parts": []
  }
  ```

  No `options` means it is answered in words. Several things at once: `parts`, each
  `{ "text", "header"?, "multiSelect", "options": [...] }`, answered together in their order (then `text` and `options`
  may be empty). `id` is opaque.

While someone records, Ollo may suggest the answer the room seems to have agreed on; nothing is sent until the person
presses Send.

## Answering (auth, feature `questions`)

`POST /ollo/v1/answers`, body:

```json
{ "question": "q-1", "answers": [ { "selected": ["Session"], "other": null } ] }
```

One answer per part, in order, or one for a question of one thing. `selected` holds option labels; `other` the
person's own words. → 204. 409 `{ "error": "stale" }` when the question changed or was answered meanwhile: Ollo reads
the item again and shows what waits now.

## Brief (auth, feature `brief`)

`GET /ollo/v1/brief?repo=acme/Widgets&repo=acme/Gadgets` (no `repo`: everything) →

```json
{
  "items": [
    { "kind": "review", "owner": "acme", "repo": "Widgets", "number": 238, "title": "Review the zip code fix",
      "why": "kim asked you", "url": "https://tracker.example.org/acme/Widgets/238", "at": "2026-12-02T09:00:00Z" }
  ],
  "errors": []
}
```

`kind` is one of Ollo's: `review`, `changes`, `failing`, `question`, `handoff`, `assigned`, `other` (anything else is
shown as `other`). The server maps its own things onto these. `number` may be null for something about no one item.
Items in repositories not asked for are left out. Ollo keeps a brief two minutes.

## Filing (auth, feature `filing`)

`GET /ollo/v1/filing` → the ways the server takes a meeting's work:

```json
{
  "offers": [
    { "kind": "action", "how": "new-item", "name": "New item", "target": "repository",
      "titled": true, "quotes": true, "maxLength": 8000 },
    { "kind": "decision", "how": "note-on-item", "name": "Decision on the issue", "target": "ref",
      "titled": false, "quotes": false, "maxLength": 400 }
  ]
}
```

- `kind`: `action` or `decision`. `how`: opaque, sent back. `name`: what the picker calls it.
- `target`: `ref` (an issue or pull request the meeting named) or `repository`.
- `titled`: it takes a title, which the person may change.
- `quotes`: Ollo may quote the lines the item was said in.
- `maxLength`: Ollo keeps the text within it (0 or missing: no limit of the server's).

Ollo writes the text itself, and shows it before Send:

- with `quotes`: `Action item: …` (and `Owner: …`) or `Decided: …`, then `From the meeting “…” on 2026-12-03,
  recorded with Ollo.`, then up to four lines it was said in, quoted with `> `; over `maxLength`, the last quotes go
  first, then the text is cut (ending in `…`);
- without: only `Decided: …` (or the action and its owner), cut to `maxLength`; the meeting goes in its own fields.

`POST /ollo/v1/filing`, body:

```json
{ "how": "note-on-item", "kind": "decision", "ref": "acme/Widgets#230", "repository": null,
  "title": null, "text": "Decided: Keep the zip code in the session", "meeting": "Weekly sync", "date": "2026-12-03" }
```

Exactly one of `ref` and `repository` is set, as the offer's `target` says. `title` is null for an offer that isn't
`titled`. → `{ "url": "…", "title": "…" }`, the link Ollo shows and keeps with the meeting. 400 with a `message` when
the server refuses (too long, an unknown repository). Ollo files an item to a server once.

## Live sessions (auth, feature `sessions`)

Some trackers run working sessions on an item that several people take part in: an interview that asks questions
until a design is settled, a review, a spec being written. A meeting about that item can take part as one more
participant: what the room settles goes in, each piece confirmed by the person, never the transcript. The server maps
its own sessions onto these shapes, as it does its questions.

`GET /ollo/v1/items/{owner}/{repo}/{number}/sessions` → the live sessions on the item (none: an empty list):

```json
{
  "sessions": [
    { "id": "s-7", "shape": "interview", "name": "Design interview", "people": ["Kim", "Sam"],
      "waitsOn": "Where should the zip code live?", "url": "https://tracker.example.org/sessions/7", "joinable": true }
  ]
}
```

- `id`: opaque. `name`, `waitsOn`: the server's words, shown as given. `people`: who is in it (names to show).
- `shape`: one of Ollo's, which says what Ollo offers on the card: `interview` (questions to settle), `review` (open
  threads on a change), `spec` (sections being written), `other` (shown, with nothing to contribute but notes).
- `joinable`: whether this person may join it.

`GET /ollo/v1/sessions/{id}` → the session as above, plus what a meeting can contribute to:

```json
{
  "id": "s-7", "shape": "review", "name": "Review", "people": ["Kim"], "waitsOn": "2 open threads", "joinable": true,
  "targets": [
    { "type": "thread", "id": "t-1", "title": "src/checkout.ts:42", "text": "Should this keep the zip code?", "state": "open" },
    { "type": "section", "id": "sec-2", "title": "Storage", "text": "(empty)", "state": "open" },
    { "type": "question", "id": "q-1", "title": "Where should the zip code live?", "text": "", "state": "open",
      "options": [ { "label": "Session", "description": null, "recommended": true } ] }
  ]
}
```

- `type`: `thread` (a review's open comment thread), `section` (a part of a spec), `question` (as an item's question,
  options or words). `id`: opaque. `text`: the thread's last comment, the section's current text (cut by the server),
  or the question's detail. Up to 30 targets are shown; `state` `open` ones are the ones a meeting may settle.
- Ollo reads a session when the person joins it, after each contribution, and when its card is refreshed.

`POST /ollo/v1/sessions/{id}/join`, body `{ "meeting": "Weekly sync", "date": "2026-12-03" }` →
`{ "participant": "p-3" }`, opaque, sent with every contribution. Only when the person presses **Join**. `POST
/ollo/v1/sessions/{id}/leave` with `{ "participant": "p-3" }` → 204, when they press **Leave** or the recording stops.

`POST /ollo/v1/sessions/{id}/contributions`, body:

```json
{ "participant": "p-3", "kind": "decision", "target": { "type": "thread", "id": "t-1" },
  "text": "Decided: keep the zip code in the session", "options": null }
```

- `kind`: `decision`, `answer` (to a `question` target: `options` holds the chosen labels, or `text` the words),
  `question` (an open question the room raised), `comment`.
- `target`: one of the session's, or null for the session as a whole.
- `text`: the person's own words for what the room settled (or, for an answer, the options they picked), never the
  transcript; sent only when they press **Send**.
- → `{ "id": "c-9", "url": "…" }`. 409 `{ "error": "stale" }` when the target was closed or changed meanwhile: Ollo
  reads the session again. 403 when the participant has left or was removed.

Ollo doesn't yet suggest what the room settled for a session's targets (it does for an item's question); when it does,
nothing will be sent until the person presses Send.

## What leaves the Mac

Only: refs and repository names; the answers the person sends; what they file (the text they saw); the repositories a
brief is asked for; and, with `sessions`, joining (the meeting's title and date) and each contribution the person
sends. Never the transcript. A project kept local never calls a server.
