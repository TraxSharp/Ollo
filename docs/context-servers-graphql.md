# Context servers over GraphQL (design, 2026-12-04)

Not built yet. Waits on Trax 1.73.0 (contract schemas, client subscriptions,
`availableEvents`, `Decides`).

## Why

Version 1 is REST under `/ollo/v1`. Version 2 is the same protocol as a GraphQL schema Ollo owns
([ollo-context.graphql](ollo-context.graphql)), so a server has one typed contract to implement, a session can be pushed instead of
polled, and each answer says what the person may do next (`actions`), worked out by the server.

REST stays: Ollo keeps a version 1 client for servers that speak only REST. The choice sits behind the interfaces Ollo
already has, so nothing above them changes.

## The abstraction (unchanged interfaces)

`IContextSource`, `IAnswersQuestions`, `IGivesBriefs`, `IFilesWork`, `IRunsSessions` and `Knows(ContextRef)` stay as
they are. Today's implementations: GitHub, Jira, and the context server. The context server splits in two:

| Implementation | Speaks | Chosen when |
|---|---|---|
| `GraphQLContextServer` | `{base}/ollo/graphql`, the generated typed client from Trax 1.73 (`trax client --schema`) | `server { version }` answers 2 |
| `RestContextServer` | `{base}/ollo/v1`, today's code, moved | otherwise (`GET /ollo/v1` answers) |

Discovery tries GraphQL first and remembers the answer with the 15-minute discovery cache. Sign-in (device flow,
`/ollo/v1/device`, `/token`, `/revoke`) is shared by both: OAuth stays HTTP.

The transport rules hold for both: the address check on every connection (the socket included), no redirects, 15 s,
4 MB, Keep-local sends nothing. The socket is opened only while a session is joined, and closed when the recording
stops.

## The participation machine (Ollo's side)

One `SessionParticipation` instance per joined session, in Ollo's own database (Trax.StateMachine, system-owned).
It is Ollo's private machine; the server sees only the protocol's `LISTED`/`JOINED`/`LEFT` and `actions`.

```
Listed ──Join pressed──▶ Joining ──joined──▶ Joined ──Leave pressed / recording stops──▶ Leaving ──left──▶ Left
              │                │ problem             │ push or re-read says LEFT
              │                ▼                     ▼
              │             Refused               Left
              ▼
         (nothing sent until pressed)
```

- `Joining` and `Leaving` hold the idempotency key, so a retry after a crash or a dropped answer sends the same key.
- `Joined` runs a 60-second timer that re-reads `session` while the socket is down; a push resets it.
- A contribution is its own small machine, `Held → Sending → Sent | Stale | Refused`. `Held` is where the person reads
  and edits; only Send moves it. `Stale` shows the session as the answer returned it and keeps the person's words.
- Buttons come from the server's `actions` only. The machine's own state decides only what is in flight.

## Suggestions for a session's targets (System One)

What the room seems to have settled for an open target, offered the way an item's question already is:

- A `Suggesting` state on a target (Ollo's own machine) whose outcome comes from a decision
  (`Decides<TargetSuggestion>`, Trax 1.73), run on the Mac with the model Ollo already uses. The decision reads the
  target and the live notes on the Mac; nothing new leaves the Mac.
- The outcome is a **draft** in `Held`, never a contribution. Only Send sends it.
- No learning from what the person keeps, edits, sends or dismisses: none of it is recorded for tuning or ranking.

## Order

1. Trax 1.73.0 with contract schemas, client subscriptions, `availableEvents` and `Decides`.
2. Ollo on Trax 1.73: `GraphQLContextServer` for today's features (items, questions, brief, filing), the schema file
   published, contract tests run against a test server built from the schema; `RestContextServer` unchanged.
3. Sessions over GraphQL: the participation and contribution machines, the push with the 60-second fallback.
4. Suggestions for session targets.
5. After a release with step 3, servers may drop `/ollo/v1` (except sign-in); Ollo keeps its REST client.

## Tests

- A schema test: the published file parses, and the typed client's documents validate against it.
- A contract fake (a Trax host serving `ollo-context.graphql` with in-memory trains) drives every route test that
  `WorkSessionRoutesTests` and the context tests run today, through GraphQL as well as REST.
- Push fallback: socket refused → re-read within 60 s; socket drops mid-session → re-read, then reconnect.
- Idempotency: a join retried after a dropped answer sends the same key and ends `Joined` once.
- Keep-local: no request of either kind, the socket included.
