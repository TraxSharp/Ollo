# Design: knowing who is talking

Status: design, written 2026-12-03 before any code ([roadmap](roadmap.md) item 2). Stage 1's suggestions from what
was said are built (`web/src/speakers.ts`); nothing of stage 2 is. The consent and encryption parts are requirements,
not options: no code that keeps a voice ships without them.

## What it is for

- Action items get real owners ("Sam: send the notes"), not "Speaker 2".
- The brief and the live agenda can say who in the room is waiting on what (an attendee who is also the GitHub login
  a review waits on).
- Speakers are named once and recognised in later meetings, for the people who agreed to that.

## Two stages

**Stage 1, naming per meeting: no voice is kept.** After a meeting, the call side's Speaker 1, 2, … are named by the
person, picking from the calendar event's attendees (the page already offers them when you name speakers). Ollo may
*suggest* a name from what was said ("Thanks, Kim" right before Speaker 2's turn, or a person introducing
themselves), never from the voice. Names map to logins through a list you keep in Settings → Connections ("Kim =
kim-acme on GitHub, kim@tracker"), so a named owner can become an assignee when you file. Nothing biometric exists in
stage 1, and it needs no consent beyond what recording itself needs. It can ship on its own.

**Stage 2, remembered voices: only with consent.** A person's voice embedding (a vector a speaker model makes from
their speech) is kept, so later meetings recognise them without naming. Everything below is about stage 2.

## Consent

- **Per person, before anything is kept.** Without it, stage 1 applies to them: named per meeting, nothing kept.
  Remembering a voice is biometric processing of someone else's data. Illinois' BIPA wants written consent, the
  GDPR treats it as a special category, and Texas and Washington have laws of their own. This is not legal advice;
  the design takes the strictest reading.
- **The person records the consent.** Ollo can't verify it, so you attest it: in Settings → Speakers, *Remember
  Kim's voice* asks *Has Kim agreed to Ollo remembering their voice?*, with how (in writing, said in a recorded meeting)
  and when. Ollo keeps that statement with the voice and shows it.
- **Your own voice** ("You", the microphone side) can be remembered on your own say-so, with the same switch.
- **Withdrawing is forgetting** (below). There is no paused state that keeps the data.
- **No learning from what you do:** a remembered voice changes only when you add a sample on purpose
  ("This was Kim", in a meeting you choose), never from your corrections or confirmations in passing.

## What is kept, and where

For each remembered person: their name, one embedding (the mean of up to 8 samples, each from one meeting you chose),
the meetings the samples came from (their ids only), the consent statement, and when it was added and last matched.
No audio, no samples' audio, no transcript.

All of it is one file, `~/Library/Application Support/Ollo/voices.sealed`: the records as JSON, encrypted with
AES-256-GCM (CryptoKit) under a random 256-bit key, with a fresh nonce on every write and the file's format version
as authenticated data. Without the key the file is noise.

**The key** lives in the macOS Keychain, as a generic password (service `net.traxsharp.ollo.voices`):
- `kSecAttrAccessibleWhenUnlockedThisDeviceOnly`: readable only while the Mac is unlocked, and never restored to
  another Mac from a backup;
- `kSecAttrSynchronizable = false`: never in iCloud Keychain;
- an access control list naming only the Ollo app, so another program running as you is refused (or, on macOS's
  prompt, needs you to allow it);
- and, where the Mac has a Secure Enclave, the key is stored *wrapped* (ECIES) by a Secure Enclave P-256 key that
  can't be exported, so even the Keychain item is useless off this Mac.

**A limit of today's builds:** Ollo is ad hoc signed (no Developer ID), so the Keychain's access list can only name
this exact build. After each update macOS asks once whether the new Ollo may read the key. That's the right default,
and it is what the user sees. A Developer ID would remove the prompt, and would also allow the data-protection
Keychain with an access group.

## Where matching happens

The voice data stays inside the Mac app (Swift). The server process never holds a remembered voice.

1. **The server** extracts an embedding per speaker of *this* recording (a speaker-embedding model beside the
   diarization model, from the same audio), in memory only. It is never written to disk, the database, the summary,
   the run log or any train's input or output, and it is dropped once the speakers are named, or after the job.
2. **The Mac app** asks the server for this recording's speaker embeddings over the local loopback, on a route that
   takes only the app's own handover secret (the one it already writes to the server's stdin at start). The page's
   user key doesn't open it, so the page, a browser or an AI app can't.
3. **The Mac app** decrypts the remembered voices in its own memory, compares them (cosine; a match needs a
   margin over the second best), and hands back only *names*, with how sure it is. The page shows "Speaker 2: Kim
   (recognised)", and the person can change it, as with any name.

A server (Docker) install has no Keychain and no app, so it doesn't offer remembered voices at all: stage 1 only.

## Never leaves the Mac

Not in the vault or its sync, not in exports, not in Ask, not over MCP, not to an AI app, a context server or any
model, cloud or local, and not in logs, the run log or crash reports. The names it produces are ordinary speaker names
and follow the meeting like any other.

## Forgetting

- **Forget one person:** their record is removed, and the file is rewritten under a new nonce. The meetings it named
  keep the names as text (as if you had typed them); nothing links them to a voice any more.
- **Forget everyone:** the file and the Keychain item (and the Secure Enclave key) are deleted.
- **Settings → Speakers** lists who is remembered, since when, from which meetings, and the consent statement, with
  both buttons.
- Uninstalling Ollo leaves the Keychain item behind: the uninstall notes say how to delete it (`security
  delete-generic-password -s net.traxsharp.ollo.voices`).

## Before it ships

- [data.md](data.md) and [SECURITY.md](../SECURITY.md) describe all of the above.
- Tests:
  - the sealed file doesn't open with another key, and a changed byte fails;
  - forgetting removes the record, and the last forget removes the key;
  - the embeddings route refuses the user key;
  - no embedding appears in any train's stored input or output, or in the run log;
  - a Docker install doesn't offer the feature.
- The speaker-embedding model is a download like the speech models: asked for first, checked against a pinned hash,
  never fetched by a script on its own.

## Open questions

- The speaker-embedding model: which one, its size, and its licence, and how well it does on two-channel meeting audio
  (a sweep like the diarization threshold's, on the AMI meetings).
- Whether an attested consent is enough for your use, or a signed form should be attached.

Decided 2026-12-04: stage 2 waits for a Developer ID build, so the Keychain's access list names Ollo itself and macOS
doesn't ask again after each update.
