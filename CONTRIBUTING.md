# Contributing to Ollo

Thanks for looking. Ollo is early (0.x) and built by one person, so the way in is small and simple.

## Before you start

- **Bugs:** open an issue with the bug form. Say which setup (the Mac app on This Mac or with a server, Docker-only,
  or a server), the version, and what the logs say.
- **Ideas and bigger changes:** open an issue first, before writing code, so we can agree the change fits. Ollo's
  scope is recording, transcribing and summarizing conversations on your own machine, with nothing leaving it that
  you didn't send. Features that need an account, a cloud service or analytics won't be taken. The one cloud service
  Ollo can use is a model provider you opt into (SECURITY.md, "The opt-in cloud model"): everything must keep working
  without it, it stays off by default, and nothing else may reach the internet because it is on.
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

Commit and pull request titles follow [Conventional Commits](https://www.conventionalcommits.org), as in Trax, because
the release is cut from them ([docs/releasing.md](docs/releasing.md)):

```
type(scope): what changes, in lower case
```

- **Types:** `feat` (something new a user can do: a minor release), `fix` (a bug fixed: a patch), `perf` (faster:
  a patch), and `refactor`, `docs`, `test`, `build`, `ci`, `chore`, which release nothing.
- **Scopes:** `server`, `web`, `mac`, `sync`, `ops`, `docs`; several are separated by commas (`fix(server,web): …`),
  and the scope can be left out.
- **A breaking change** is marked with `!` after the type or scope (`feat(mac)!: …`) and a `BREAKING CHANGE:`
  footer saying what breaks. The release reads only the footer, and it makes a major version, so while Ollo is 0.x,
  ask before writing one (docs/releasing.md says why).
- Pick the type for what a user gets, not for how the code changed: a bug fixed by a refactor is a `fix`, or it is
  never released.

Then:

- One change per pull request. A pull request is **squash-merged with its title as the commit**, so its title is the
  commit `main` gets, and follows the same rules. The body is a few lines of prose on why and how.
- A pull request can carry a **`## Release notes`** section in its description: what someone using Ollo will
  notice, in a few sentences, with `###` sub-headings if it needs them. The release copies it, under the pull
  request's title, above the list of commits; one without it is one line in that list. Write one for every `feat`.
  It is published as written, and only when its author has write access to the repository.
- CI runs the server tests, the page's tests, the Mac app's tests and the release tooling's tests on every pull
  request. A first-time contributor's run waits for a maintainer's approval.

By contributing, you agree that your contribution is licensed under the [MIT License](LICENSE), as the rest of
Ollo's own code is. Everyone taking part follows the [Code of Conduct](CODE_OF_CONDUCT.md).
