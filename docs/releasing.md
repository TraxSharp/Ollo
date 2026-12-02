# Releasing Ollo

A release is the Mac app as a disk image on a GitHub release, plus the `appcast.xml` its updater reads. A maintainer
starts one by hand from the Actions tab; the Release workflow (`.github/workflows/release.yml`) decides the version,
tags it, builds from the tag and publishes. Nothing is built on your Mac, and nothing is committed back to `main`: the
release notes are written from the commits and the pull requests, and live on the GitHub release.

## Commits decide the version

[semantic-release](https://github.com/semantic-release/semantic-release) reads every commit on `main` since the last
`v*` tag, with its default (angular) preset, and cuts one version at the highest bump they call for. Pull requests are
squash-merged with their title as the commit, so the title's type is what counts ([CONTRIBUTING.md](../CONTRIBUTING.md)):

| Commit | Release |
|---|---|
| `feat:` | minor (0.1.0 → 0.2.0) |
| `fix:`, `perf:` | patch (0.1.0 → 0.1.1) |
| `revert:` | patch, but only with `This reverts commit <sha>.` in the body, which `git revert` writes |
| `refactor:`, `docs:`, `test:`, `build:`, `ci:`, `chore:` | none |
| `BREAKING CHANGE:` in the body or footer | major |
| `feat!:`, `fix!:` without that footer | **none**: the angular preset doesn't read `!`, so the title doesn't parse |

If no commit since the last tag calls for a release, the workflow tags nothing and builds nothing. A real fix merged
as `chore:` or `refactor:` is invisible to it; an empty commit on `main` gives the next release something to cut:

```bash
git commit --allow-empty -m "fix(mac): <what the earlier commit fixed>"
```

To see what is waiting to be released:

```bash
git fetch --tags
git log --oneline "$(git describe --tags --abbrev=0 --match 'v*' origin/main)"..origin/main
```

### Versions stay 0.x

Ollo is 0.x, and stays there until its owner decides otherwise. The baseline tag `v0.0.0` sits on the commit before
the one that brought in this release process, pushed once by whoever merged it:

```bash
git tag -s v0.0.0 <the commit before it> -m "Ollo's baseline: nothing released"
git push origin v0.0.0
```

semantic-release counts from it, so the first `feat:` after it releases 0.1.0, and from then on `feat:` moves the
minor version and `fix:` the patch. Without that tag, semantic-release would start at 1.0.0.

semantic-release has no 0.x mode: a `BREAKING CHANGE:` footer releases **1.0.0** even from 0.x. While Ollo is 0.x,
don't write one; a `feat:` (a minor version, which in 0.x may change what users rely on) is the right type for a
breaking change, and the pull request's release notes say what breaks.

## Cutting a release

1. Make sure `main` is green in CI.
2. If a NuGet or npm package changed since the last release, regenerate the notices the app carries, and merge them
   first:
   ```bash
   bash ops/test/run.sh --out THIRD_PARTY_NOTICES.md 'bash ops/licenses/notices.sh'
   ```
3. Open the repository's **Actions** tab, choose **Release**, and **Run workflow** on `main`.
4. CI runs first, all of it, at that commit. Then the `release` job waits for an approval in the `release`
   environment: approve it from the run's page (**Review deployments**).
5. semantic-release decides the version from the commits since the last tag (`feat` → minor, `fix` → patch), tags
   the commit (`v0.2.0`), and creates the GitHub release as a draft with its notes. If nothing calls for a release,
   it says so and the run ends there.
6. The server and the app are built from the tag, and the last job attaches the disk image and `appcast.xml` to the
   draft and publishes it, which makes it the latest release.

The version (`CFBundleShortVersionString`) is the tag without its `v`; the build number (`CFBundleVersion`, which
Sparkle compares) is the workflow's run number, so it grows with every release.

### Release notes

semantic-release writes one line per commit, grouped by type, and a squash-merged pull request is one commit. A pull
request whose description has a `## Release notes` section gets that section copied into the release, under its
title, above the commit list (`.github/release/pr-release-notes.mjs`). It is published as written, and only from an
author with write access to the repository. Until the app is notarized, the workflow adds the steps for opening it
the first time.

The same notes go into `appcast.xml` itself, as a `<description sparkle:format="markdown">`: the app's update dialog
shows them as text, without loading a page or anything else from GitHub. The release job reads them from the draft
(`gh release view`) and hands them to the `app` job.

### When a job fails

The release stays a draft until the last job has attached its files, because the app's updater reads
`releases/latest/download/appcast.xml`: a published release without one would break every copy's update check. If
the `server`, `app` or `publish` job fails after the tag exists, fix what broke outside the repository (a secret, a
flaky download) and use **Re-run failed jobs**: it builds the same tag again without cutting another version. If the
code itself has to change, delete the draft and merge a `fix:`; the next run cuts the next patch version, and the
tag without a release stays behind as a gap.

## What the workflow does

| Job | Runner | Does |
|---|---|---|
| `build-test` | (CI's) | The whole of `.github/workflows/ci.yml`, called with `workflow_call`, at the commit being released. Read-only. |
| `release` | ubuntu-24.04 | Behind the `release` environment, and only for `main`. `npm ci --ignore-scripts` and `npx semantic-release` (`.releaserc.json`): the tag and the draft release, and the version written to `.release-version` for the jobs below. Its egress is limited to GitHub and npm (harden-runner). It holds the only token that can tag, and builds nothing. |
| `server` | ubuntu-24.04 | From the tag: `bash mac/build-server.sh`, the app's server built in Docker through the egress proxy (GitHub's macOS runners have no Docker). Uploaded as an artifact, packed so its executable stays executable. |
| `app` | macos-15 | From the tag: `mac/build.sh --release --version … --build …`, `codesign --verify --deep --strict`, `mac/make-dmg.sh` (its window laid out by dmgbuild, installed from the hash-pinned wheels in `mac/dmg-requirements.txt` into a venv of the job's own). Then, for each secret that exists: Developer ID signing, notarization and stapling; the Sparkle signature, and `appcast.xml` with the release notes in it, signed too (`sign_update` embeds the signature, then checks it). |
| `publish` | ubuntu-24.04 | `gh release upload` of the disk image and `appcast.xml` (when there is one) to the draft, the first-launch steps added to its notes while the app isn't notarized, and the draft published. It runs no project code. |

Every action is pinned by its commit SHA, and the Sparkle tools archive by its SHA-256 (in the workflow's `env`). When
`mac/Package.swift` moves to a new Sparkle, update `SPARKLE` and `SPARKLE_SHA256` there too: GitHub shows each
release asset's `sha256:` digest, and `shasum -a 256` on a download should match it. The release tooling is
`package.json` and `package-lock.json` at the root (the same versions as Trax's), tested by CI's `Release tooling`
job; `.github/release/release-workflow.test.mjs` checks the workflow's shape and runs its shell steps.

## Secrets

Set them as secrets of the `release` environment (Settings → Environments → release → Environment secrets, or
`gh secret set --env release`), not as repository secrets: only the jobs behind that environment's approval (the
release and the app) can read them. Each step that needs a secret runs only when it exists, so a release works with
none of them: then it is signed ad hoc and has no appcast.

| Secret | For | Now or later |
|---|---|---|
| `SPARKLE_PRIVATE_KEY` | Signing the disk image for Sparkle, and the appcast | Now |
| `MAC_SIGN_IDENTITY` | The Developer ID identity's name, `Developer ID Application: <name> (<team id>)` | Later |
| `MAC_CERT_P12`, `MAC_CERT_PASSWORD` | That certificate and its private key, exported from Keychain Access as .p12, base64-encoded, and the export's password | Later |
| `NOTARY_KEY`, `NOTARY_KEY_ID`, `NOTARY_ISSUER` | An App Store Connect API key for `notarytool` (the .p8 file's text, its key ID and the issuer ID) | Later |

None of these ever goes into a file in the repository; `.gitignore` refuses `*.p8`, `*.p12` and the like.

### The Sparkle key (the owner does this, once)

Sparkle installs an update only if it is signed with the private half of the key whose public half is in the app,
and the app reads only an appcast signed with it too (`SURequireSignedFeed`). Make it on your own Mac, never in CI or by
an agent:

1. Download the Sparkle tools of the version `mac/Package.swift` pins, and check them:
   ```bash
   curl -fLO https://github.com/sparkle-project/Sparkle/releases/download/2.10.1/Sparkle-2.10.1.tar.xz
   echo "1a856d2a9edb8e628de88121d7be04cf0e2167f8641650b78fca00b14244cf27  Sparkle-2.10.1.tar.xz" | shasum -a 256 -c
   mkdir sparkle && tar -xJf Sparkle-2.10.1.tar.xz -C sparkle
   ```
2. Run `./sparkle/bin/generate_keys`. It keeps the private key in your login Keychain and prints the public key.
3. Put the public key, alone on one line, in `mac/Resources/sparkle-public-key.txt`, and commit it. `build.sh
   --release` writes it into the app as `SUPublicEDKey`. Without that file, the app's updater is off and says so.
4. Hand the private key to GitHub straight from the Keychain, so it is never written to a file:
   ```bash
   security find-generic-password -s https://sparkle-project.org -a ed25519 -w |
     gh secret set SPARKLE_PRIVATE_KEY --env release --repo TraxSharp/Ollo
   ```
   This is the same text `generate_keys -x <file>` would export, but `-x` only writes to a new file, so it can't be
   piped.
5. Keep a copy somewhere safe, such as a password manager. If the key is lost, released copies can't be updated any
   more: everyone would have to download the next version by hand.

The private key then lives in two places: the `release` environment's secrets on GitHub, and the owner's own Keychain
(and that copy). Whoever can run an approved release, or takes over the owner's GitHub account, can sign an update
every copy of Ollo will install. Two things stand in the way: the environment's required reviewer (the owner), so
each release waits for an approval, and the account's own protection (a passkey or another second factor). Users who
don't want to trust that can turn the update check off in Settings → General and update by hand.

## What a Developer ID adds, later

Releases are signed ad hoc for now, so the first launch needs the approval the README describes, and every build is a
new code identity to macOS (it asks for the microphone again after an update). With an Apple Developer ID (a paid
Apple Developer Program membership), set the `MAC_*` and `NOTARY_*` secrets and the same workflow:

- signs every Mach-O inside the app with the hardened runtime and a secure timestamp, and the server with its JIT
  entitlement (`mac/build.sh`), and signs the disk image (`mac/make-dmg.sh`);
- submits the disk image to Apple's notary service and waits (`notarytool submit --wait`), prints the notary log, and
  fails unless it's accepted;
- staples the ticket to the disk image, and checks it with `stapler validate` and `spctl` (the image, and the app).

Then macOS opens the app the first time without asking, and keeps its permissions across updates. The server sits in
`Contents/Resources/server` (a .NET publish: one executable and hundreds of data files), which Apple's bundle guidance
would put elsewhere; codesign and the notary service accept it, but read the notary log of the first few releases for
warnings about it.

## Never in a release

- **ffmpeg.** The app downloads a GPL build of ffmpeg and ffprobe at first start. Putting them in the app or the disk
  image would make whoever hands it out a distributor under the GPL, with a duty to offer the source.
- **BlackHole.** It is GPL-3.0, and you install it yourself. Never put its driver in the disk image or an installer.
- **The speech models.** They are downloaded at first start. Bundling them would mean carrying Parakeet's CC BY 4.0
  attribution and the others' notices with the app, and would make it 600 MB larger.

## What the first start downloads

The Mac app's first start (and Settings → Storage → *Re-download*) fetches about 600 MB into
`~/Library/Application Support/Ollo/stt`. The release doesn't mirror any of it: each file comes from its publisher,
and is checked against a hash that ships in the app before anything is used.

| What | From |
|---|---|
| sherpa-onnx 2.0.3's tools for macOS (`sherpa-onnx-v2.0.3-osx-arm64-shared-no-tts.tar.bz2`) | `github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.3/` |
| Parakeet TDT 0.6B v3, int8 (`asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2`) | sherpa-onnx's releases |
| pyannote segmentation 3.0 (`speaker-segmentation-models/sherpa-onnx-pyannote-segmentation-3-0.tar.bz2`) | sherpa-onnx's releases |
| 3D-Speaker CAM++ (`speaker-recongition-models/3dspeaker_speech_campplus_sv_en_voxceleb_16k.onnx`) | sherpa-onnx's releases |
| Silero VAD (`asr-models/silero_vad.onnx`) | sherpa-onnx's releases |
| ffmpeg and ffprobe 9.1 for Apple silicon (`ffmpeg.zip`, `ffprobe.zip`) | `ffmpeg.martin-riedl.de/download/macos/arm64/1795207104_9.1/` |

The URLs are in `mac/Sources/Ollo/SpeechTools.swift`, and the hashes in `ops/docker/models.sha256` and
`mac/Resources/stt-macos.sha256`. Because of the hashes, a file changed upstream can't be installed, only fail; the
risk is that a file disappears (a pruned build, a replaced release asset), and new installs then stop at that step.

**If that happens**, mirror the exact files rather than switching to new ones:

1. Download the missing file from wherever it can still be found (another machine's `stt` folder, the Docker image,
   the Wayback Machine), and check it against the pinned hash. Only a file with that hash will do.
2. Create a release in this repository just for the files, such as `speech-tools-1`, and attach them, with
   `THIRD_PARTY_NOTICES.md` and each model's license and attribution (Parakeet's CC BY 4.0 credit and change note).
3. Point `SpeechTools.swift` at the mirror, keeping the same hashes (and the upstream URL as a fallback), and release
   a new version of the app.
4. For ffmpeg, don't mirror the GPL build: hosting it makes this repository its distributor, with the duty to offer
   its source. Pin another build instead, preferably an LGPL one without x264 or x265 (Ollo only reads audio), or
   mirror it together with its source and license.

## GitHub settings checklist

Settings that live on GitHub, not in the repository. Set them right after the repository goes public:

- [ ] **A ruleset on `main`** (Settings → Rules → Rulesets): block force pushes and deletion, require a pull request,
      and require the CI checks (`Server tests`, `Web page`, `Mac app`, `Release tooling`) to pass. In the pull request
      rule, tick **Require review from Code Owners**: `.github/CODEOWNERS` names the owner for every path. Keep the
      ruleset on `main` only: the lock-file heal commits to Dependabot's branches, without a pull request (it is
      signed by GitHub, so a verified-signatures rule doesn't stop it).
- [ ] **The `release` environment** (Settings → Environments → New environment `release`): required reviewer = the
      owner, and deployment branches = `main` only (*Selected branches and tags*, a rule for `main`). The release
      job waits on it, so no dispatch tags a version or creates a release until the owner approves it.
- [ ] **Squash merging only**, with the pull request title as the commit message (Settings → General → Pull
      Requests: allow squash merging, default commit message *Pull request title*; untick merge commits and
      rebase merging), so the title's Conventional Commit type is what semantic-release reads.
- [ ] **Fork pull requests** (Settings → Actions → General): require approval before running workflows for
      first-time contributors (the default), or for all outside contributors.
- [ ] **Private vulnerability reporting** on (Settings → Code security), so SECURITY.md's *Report a vulnerability*
      button exists. Or: `gh api -X PUT repos/TraxSharp/Ollo/private-vulnerability-reporting`.
- [ ] **Secret scanning** and **push protection** on (Settings → Code security).
- [ ] **Dependency graph**, **Dependabot alerts**, **Dependabot security updates** and **Grouped security updates** on
      (Settings → Code security). Version updates come from `.github/dependabot.yml` (docs/development.md,
      "Dependency updates").
- [ ] **Workflow permissions** (Settings → Actions → General): leave the default token read-only, and leave *Allow
      GitHub Actions to create and approve pull requests* off. `dependabot_lockfiles.yml` raises its own commit job to
      `contents: write`, which a Dependabot run allows when the workflow asks for it; nothing needs to approve or open
      pull requests.
- [ ] **Description**, such as "Private meeting notes: calls transcribed and summarized on your own machine, into Obsidian. Local by default, no account, no telemetry.", and
      **topics**: transcription, meeting-notes, sherpa-onnx, obsidian, aspnetcore, swift, macos, self-hosted,
      local-first.
- [ ] **Automatically delete head branches** after a merge (Settings → General).
- [ ] Optionally, turn off the Wiki and Projects if they stay unused.
