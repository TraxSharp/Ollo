# Contributing to Ollo

Thanks for looking. Ollo is early (0.x) and built by one person, so the way in is small and simple.

## Before you start

- **Bugs:** open an issue with the bug form. Say which setup (the Mac app on This Mac or with a server, Docker-only,
  or a server), the version, and what the logs say.
- **Ideas and bigger changes:** open an issue first, before writing code, so we can agree the change fits. Ollo's
  scope is recording, transcribing and summarizing conversations on your own machine, with nothing leaving it that
  you didn't send. Features that need an account, a cloud service or analytics won't be taken.
- **Security problems:** never in an issue. See [SECURITY.md](SECURITY.md).

**Never paste a transcript, a recording, a note or a key** into an issue or a pull request, not even a short one.
Logs can hold meeting titles and names: read them before you paste, and cut what's private.

## Making a change

[docs/development.md](docs/development.md) covers the repository and the tests. In short:

- Nothing builds or runs on your machine itself: the tests run in a container through the egress proxy
  (`bash ops/test/run.sh`), and the Mac app is built with `mac/build.sh` ([mac/README.md](mac/README.md)).
- The .NET code follows Trax's analyzers: one type per file, the injected `TimeProvider` instead of
  `DateTimeOffset.UtcNow`, methods of 60 lines or fewer, async I/O.
- Write the test first, and run the suites your change touches: the NUnit suite, `npm test`, `npm run typecheck` and
  `npm run typecheck:test` in `web/` (in a container, like the rest), and `swift test --package-path mac`.
- A new download host for a build goes into the proxy's allowlist with a comment saying why; a new package goes into
  the lock files. Update THIRD_PARTY_NOTICES.md when you add or change a package
  (`bash ops/test/run.sh --out THIRD_PARTY_NOTICES.md 'bash ops/licenses/notices.sh'`).

## Commits and pull requests

- One change per pull request, and one commit per change where you can.
- The commit title is one plain sentence about what changes for the person using Ollo, such as "A settings
  change no longer fails to restart Ollo with 'another app is using the port'". The body is a few lines of prose
  on why and how.
- Add a line to the top section of [CHANGELOG.md](CHANGELOG.md), the one marked Unreleased, for anything a user
  would notice.
- CI runs the server tests, the page's tests and the Mac app's tests on every pull request. A first-time
  contributor's run waits for a maintainer's approval.

By contributing, you agree that your contribution is licensed under the [MIT License](LICENSE), as the rest of
Ollo's own code is. Everyone taking part follows the [Code of Conduct](CODE_OF_CONDUCT.md).
