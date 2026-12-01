# Releasing Ollo

A release is the Mac app as a disk image on a GitHub release, plus the `appcast.xml` its updater reads. Pushing a
version tag builds and publishes it (`.github/workflows/release.yml`). Nothing is built on your Mac.

## Cutting a release

1. Make sure `main` is green in CI.
2. If a NuGet or npm package changed since the last release, regenerate the notices the app carries, and commit them:
   ```bash
   bash ops/test/run.sh --out THIRD_PARTY_NOTICES.md 'bash ops/licenses/notices.sh'
   ```
3. In `CHANGELOG.md`, give the top section its version and date (`## [0.2.0] - 2027-01-15`) and start a new
   `## [0.3.0] - Unreleased` above it if you like. The workflow uses that version's section as the release notes, and
   fails if there isn't one.
4. Tag the commit and push the tag:
   ```bash
   git tag -s v0.2.0 -m "Ollo 0.2.0"
   git push origin v0.2.0
   ```

The tag must look like `v1.2.3`. The version (`CFBundleShortVersionString`) is the tag without its `v`; the build
number (`CFBundleVersion`, which Sparkle compares) is the workflow's run number, so it grows with every release.

## What the workflow does

| Job | Runner | Does |
|---|---|---|
| `server` | ubuntu-24.04 | `bash mac/build-server.sh`: the app's server, built in Docker through the egress proxy (GitHub's macOS runners have no Docker). Uploaded as an artifact, packed so its executable stays executable. |
| `app` | macos-15 | `mac/build.sh --release --version … --build …`, `codesign --verify --deep --strict`, `mac/make-dmg.sh`. Then, for each secret that exists: Developer ID signing, notarization and stapling; the Sparkle signature and `appcast.xml`. Writes the release notes from `CHANGELOG.md`. |
| `publish` | ubuntu-24.04 | `gh release create` with the disk image, `appcast.xml` (when there is one) and the notes. The only job that may write to the repository, and it runs no project code. |

Every action is pinned by its commit SHA, and the Sparkle tools archive by its SHA-256 (in the workflow's `env`). When
`mac/Package.swift` moves to a new Sparkle, update `SPARKLE` and `SPARKLE_SHA256` there too: GitHub shows each
release asset's `sha256:` digest, and `shasum -a 256` on a download should match it.

## Secrets

Set in the repository's Settings → Secrets and variables → Actions (or with `gh secret set`). Each step that needs a
secret runs only when it exists, so a release works with none of them: then it is signed ad hoc and has no appcast.

| Secret | For | Now or later |
|---|---|---|
| `SPARKLE_PRIVATE_KEY` | Signing the disk image for Sparkle, and the appcast | Now |
| `MAC_SIGN_IDENTITY` | The Developer ID identity's name, `Developer ID Application: <name> (<team id>)` | Later |
| `MAC_CERT_P12`, `MAC_CERT_PASSWORD` | That certificate and its private key, exported from Keychain Access as .p12, base64-encoded, and the export's password | Later |
| `NOTARY_KEY`, `NOTARY_KEY_ID`, `NOTARY_ISSUER` | An App Store Connect API key for `notarytool` (the .p8 file's text, its key ID and the issuer ID) | Later |

None of these ever goes into a file in the repository; `.gitignore` refuses `*.p8`, `*.p12` and the like.

### The Sparkle key (the owner does this, once)

Sparkle installs an update only if it is signed with the private half of the key whose public half is in the app.
Make it on your own Mac, never in CI or by an agent:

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
     gh secret set SPARKLE_PRIVATE_KEY --repo TraxSharp/Ollo
   ```
   This is the same text `generate_keys -x <file>` would export, but `-x` only writes to a new file, so it can't be
   piped.
5. Keep a copy somewhere safe, such as a password manager. If the key is lost, released copies can't be updated any
   more: everyone would have to download the next version by hand.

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
  attribution and the others' notices with the app, and would make it 700 MB larger.

## What the first start downloads

The Mac app's first start (and Settings → Storage → *Re-download*) fetches about 700 MB into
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
      and require the CI checks (`Server tests`, `Web page`, `Mac app`) to pass.
- [ ] **Fork pull requests** (Settings → Actions → General): require approval before running workflows for
      first-time contributors (the default), or for all outside contributors.
- [ ] **Private vulnerability reporting** on (Settings → Code security), so SECURITY.md's *Report a vulnerability*
      button exists. Or: `gh api -X PUT repos/TraxSharp/Ollo/private-vulnerability-reporting`.
- [ ] **Secret scanning** and **push protection** on (Settings → Code security).
- [ ] **Dependabot alerts** and **Dependabot security updates** on (Settings → Code security). Version updates come
      from `.github/dependabot.yml`.
- [ ] **Description**, such as "Private, local meeting transcripts and notes: a Mac app, a web page and a server", and
      **topics**: transcription, meeting-notes, sherpa-onnx, obsidian, aspnetcore, swift, macos, self-hosted,
      local-first.
- [ ] **Automatically delete head branches** after a merge (Settings → General).
- [ ] Optionally, turn off the Wiki and Projects if they stay unused.
