// release.yml's split: build-test runs the whole of CI; the release job, behind the release environment and on main
// only, runs nothing but the release tooling and tags; the server and app jobs build from the tag with a read-only
// token; publish runs no project code, attaches the files to the draft semantic-release made and publishes it. The
// shell steps are run here as written in the workflow, against fake folders and a fake gh.
import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { chmodSync, existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { describe, it } from 'node:test';
import { fileURLToPath } from 'node:url';
import yaml from 'js-yaml';

const workflowPath = join(dirname(fileURLToPath(import.meta.url)), '..', 'workflows', 'release.yml');
const workflow = yaml.load(readFileSync(workflowPath, 'utf8'));
const { release, server, app, publish } = workflow.jobs;
const releaseConfig = JSON.parse(
  readFileSync(join(dirname(fileURLToPath(import.meta.url)), '..', '..', '.releaserc.json'), 'utf8'),
);

const step = (job, name) => {
  const found = job.steps.find((s) => s.name === name);
  assert.ok(found, `no step named '${name}'`);
  return found;
};
const indexOf = (job, name) => job.steps.findIndex((s) => s.name === name);

// Runs a step's script with bash, from `cwd`, as Actions would (bash -e).
const runStep = (script, cwd, env) =>
  spawnSync('bash', ['-e', '-c', script], { cwd, env: { ...process.env, ...env }, encoding: 'utf8' });

describe('the workflow', () => {
  it('runs only when dispatched by hand, one release at a time, with no permissions by default', () => {
    assert.deepEqual(Object.keys(workflow.on), ['workflow_dispatch']);
    assert.deepEqual(workflow.concurrency, { group: 'release', 'cancel-in-progress': false });
    assert.deepEqual(workflow.permissions, {});
  });

  it('pins every action by its full commit SHA', () => {
    const uses = Object.values(workflow.jobs).flatMap((job) => (job.steps ?? []).map((s) => s.uses).filter(Boolean));
    assert.ok(uses.length > 0);
    for (const u of uses) assert.match(u, /^[\w.-]+\/[\w.-]+@[0-9a-f]{40}$/, u);
  });
});

describe('release job', () => {
  it('runs only after the full CI passed at the same commit', () => {
    assert.equal(release.needs, 'build-test');
    assert.equal(workflow.jobs['build-test'].uses, './.github/workflows/ci.yml');
    assert.deepEqual(workflow.jobs['build-test'].permissions, { contents: 'read' });
  });

  it('waits for an approval in the release environment, and releases only main', () => {
    assert.equal(release.environment, 'release');
    assert.equal(release.if, "github.ref == 'refs/heads/main'");
  });

  it('holds the write token and runs only the release tooling: it builds nothing', () => {
    assert.equal(release.permissions.contents, 'write');
    const runs = release.steps.filter((s) => s.run).map((s) => s.run.trim());
    assert.deepEqual(runs.slice(0, 2), ['npm ci --ignore-scripts', 'npx semantic-release']);
    for (const run of runs) assert.doesNotMatch(run, /build|swift|docker|npm (pack|test|run)/);
    assert.ok(release.steps.every((s) => !s['working-directory']));
    assert.ok(release.steps.every((s) => !(s.uses ?? '').startsWith('actions/upload-artifact')));
  });

  it('blocks egress but for GitHub and npm', () => {
    const harden = step(release, 'Harden runner');
    assert.equal(harden.with['egress-policy'], 'block');
    assert.deepEqual(harden.with['allowed-endpoints'].trim().split(/\s+/).sort(), [
      'api.github.com:443',
      'github.com:443',
      'objects.githubusercontent.com:443',
      'registry.npmjs.org:443',
      'release-assets.githubusercontent.com:443',
      'uploads.github.com:443',
    ]);
  });

  it('hands on the version semantic-release wrote, or says nothing was released', () => {
    const resolve = step(release, 'Resolve released version').run;
    const run = (version) => {
      const root = mkdtempSync(join(tmpdir(), 'ollo-release-'));
      if (version) writeFileSync(join(root, '.release-version'), `${version}\n`);
      const output = join(root, 'output');
      const result = runStep(resolve, root, { GITHUB_OUTPUT: output });
      assert.equal(result.status, 0, result.stderr);
      return readFileSync(output, 'utf8');
    };
    assert.equal(run('0.1.0'), 'version=0.1.0\nreleased=true\n');
    assert.equal(run(null), 'released=false\n');
    assert.equal(release.outputs.version, '${{ steps.version.outputs.version }}');
    assert.equal(release.outputs.released, '${{ steps.version.outputs.released }}');
  });

  it('writes .release-version, and leaves the GitHub release a draft until publish', () => {
    const exec = releaseConfig.plugins.find((p) => Array.isArray(p) && p[0] === '@semantic-release/exec');
    assert.equal(exec[1].prepareCmd, 'echo ${nextRelease.version} > .release-version');
    const github = releaseConfig.plugins.find((p) => Array.isArray(p) && p[0] === '@semantic-release/github');
    assert.equal(github[1].draftRelease, true);
    assert.ok(releaseConfig.plugins.includes('./.github/release/pr-release-notes.mjs'));
  });
});

describe('the release notes in the appcast', () => {
  it('the release job reads the notes of the draft and hands them on, whatever they contain', () => {
    const read = step(release, 'Read the release notes');
    assert.equal(read.if, "steps.version.outputs.released == 'true'");
    assert.equal(release.outputs.notes, '${{ steps.notes.outputs.notes }}');
    const root = mkdtempSync(join(tmpdir(), 'ollo-notes-'));
    mkdirSync(join(root, 'bin'));
    // A body with a line that would end a fixed delimiter early.
    const body = '## Features\n\n* the update dialog shows these\nEOF\nnotes<<EOF\n';
    writeFileSync(join(root, 'body'), body);
    writeFileSync(
      join(root, 'bin', 'gh'),
      `#!/bin/bash\n[ "$*" = "release view v0.1.0 --json body --jq .body" ] || exit 2\ncat '${join(root, 'body')}'\n`,
    );
    chmodSync(join(root, 'bin', 'gh'), 0o755);
    const output = join(root, 'output');
    const result = runStep(read.run, root, {
      PATH: `${join(root, 'bin')}:${process.env.PATH}`,
      VERSION: '0.1.0',
      GITHUB_OUTPUT: output,
    });
    assert.equal(result.status, 0, result.stderr);
    const written = readFileSync(output, 'utf8');
    const [, end] = /^notes<<(\S+)\n/.exec(written);
    assert.match(end, /^NOTES_[0-9a-f]{32}$/);
    assert.equal(written, `notes<<${end}\n${body}${end}\n`);
  });

  // The Sparkle step, run as written against fake downloads and a fake sign_update that checks the key comes on stdin.
  const sparkle = (notes, { verify = 0 } = {}) => {
    const root = mkdtempSync(join(tmpdir(), 'ollo-sparkle-'));
    const bin = join(root, 'bin');
    const fake = join(root, 'fake');
    mkdirSync(bin);
    mkdirSync(fake);
    mkdirSync(join(root, 'mac', 'build'), { recursive: true });
    mkdirSync(join(root, 'tmp'));
    writeFileSync(join(root, 'mac', 'build', 'Ollo-0.1.0.dmg'), 'a disk image');
    const script = (name, body) => {
      writeFileSync(join(name.startsWith('/') ? name : join(bin, name)), `#!/bin/bash\n${body}\n`);
      chmodSync(name.startsWith('/') ? name : join(bin, name), 0o755);
    };
    script('curl', 'for ((i = 1; i <= $#; i++)); do [ "${!i}" = -o ] && { j=$((i + 1)); echo tarball >"${!j}"; }; done; exit 0');
    script('shasum', 'cat >/dev/null; exit 0');
    script('tar', `for a; do case "$a" in -C) next=1 ;; *) [ "\${next:-}" = 1 ] && dir=$a; next= ;; esac; done
mkdir -p "$dir/bin" && cp '${join(fake, 'sign_update')}' "$dir/bin/sign_update"`);
    script('stat', '[ "$1 $2" = "-f %z" ] && wc -c <"$3" | tr -d " "');
    script('xmllint', 'exit 0');
    script(
      join(fake, 'sign_update'),
      `key=$(cat)
printf '%s\\n' "$*" >>'${join(root, 'calls')}'
[ "$key" = "the-private-key" ] || { echo "sign_update: the key did not come on stdin" >&2; exit 1; }
case "$*" in
  *--verify*) grep -q '^<!-- sparkle-signatures:$' "\${@: -1}" || exit 1; exit ${verify} ;;
  *.xml) printf '<!-- sparkle-signatures:\\nedSignature: c2lnbmVk\\nlength: %s\\n-->\\n' "$(wc -c <"\${@: -1}" | tr -d ' ')" >>"\${@: -1}" ;;
  *) echo 'ZmFrZXNpZ25hdHVyZQ==' ;;
esac`,
    );
    const result = runStep(step(app, 'Sign for Sparkle and write the appcast').run, root, {
      PATH: `${bin}:${process.env.PATH}`,
      SPARKLE: '2.10.1',
      SPARKLE_SHA256: '0'.repeat(64),
      REPO_URL: 'https://github.com/TraxSharp/Ollo',
      VERSION: '0.1.0',
      TAG: 'v0.1.0',
      BUILD: '7',
      RUNNER_TEMP: join(root, 'tmp'),
      SPARKLE_PRIVATE_KEY: 'the-private-key',
      RELEASE_NOTES: notes,
    });
    const appcast = join(root, 'mac', 'build', 'appcast.xml');
    return {
      result,
      appcast: existsSync(appcast) ? readFileSync(appcast, 'utf8') : '',
      calls: existsSync(join(root, 'calls')) ? readFileSync(join(root, 'calls'), 'utf8') : '',
    };
  };
  const unescape = (s) => s.replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&');

  it('the app job gets the notes from the release job', () => {
    assert.equal(step(app, 'Sign for Sparkle and write the appcast').env.RELEASE_NOTES, '${{ needs.release.outputs.notes }}');
  });

  it('puts the notes in the appcast as Markdown, and links to no page', () => {
    const notes = '## Fixes\n\n* <b>bold</b> & ]]> stay text\n* [#12](https://github.com/TraxSharp/Ollo/pull/12)';
    const { result, appcast } = sparkle(notes);
    assert.equal(result.status, 0, result.stdout + result.stderr);
    const description = /<description sparkle:format="markdown">([\s\S]*?)<\/description>/.exec(appcast);
    assert.ok(description, appcast);
    assert.equal(unescape(description[1]), notes);
    assert.doesNotMatch(description[1], /<b>/);
    assert.doesNotMatch(appcast, /releaseNotesLink|fullReleaseNotesLink/);
    const item = /<item>[\s\S]*<\/item>/.exec(appcast)[0].replace(/<description[\s\S]*<\/description>/, '');
    assert.deepEqual(item.match(/https?:\/\/[^"<\s]+/g), [
      'https://github.com/TraxSharp/Ollo/releases/download/v0.1.0/Ollo-0.1.0.dmg',
    ]);
  });

  it('says only the version when there are no notes', () => {
    const { result, appcast } = sparkle('');
    assert.equal(result.status, 0, result.stderr);
    assert.match(appcast, /<description sparkle:format="markdown">Ollo 0\.1\.0<\/description>/);
  });

  it('signs the appcast with the key on stdin, checks the signature, and fails when it does not hold', () => {
    const { result, appcast, calls } = sparkle('* a fix');
    assert.equal(result.status, 0, result.stderr);
    assert.match(appcast, /<\/rss>\n<!-- sparkle-signatures:\nedSignature: c2lnbmVk\nlength: \d+\n-->\n$/);
    assert.deepEqual(calls.trim().split('\n'), [
      '--ed-key-file - -p mac/build/Ollo-0.1.0.dmg',
      '--ed-key-file - mac/build/appcast.xml',
      '--verify --ed-key-file - mac/build/appcast.xml',
    ]);
    assert.doesNotMatch(calls, /the-private-key/);
    assert.notEqual(sparkle('* a fix', { verify: 1 }).result.status, 0);
  });
});

describe('server and app jobs', () => {
  for (const [name, job] of [
    ['server', server],
    ['app', app],
  ]) {
    it(`${name} builds the tag with a read-only token, only when something was released`, () => {
      assert.deepEqual(job.permissions, { contents: 'read' });
      assert.equal(job.environment, name === 'app' ? 'release' : undefined);
      assert.equal(job.if, "needs.release.outputs.released == 'true'");
      const checkout = step(job, 'Checkout the tag');
      assert.equal(checkout.with.ref, 'refs/tags/v${{ needs.release.outputs.version }}');
      assert.equal(checkout.with['persist-credentials'], false);
      assert.ok(indexOf(job, 'Checkout the tag') < indexOf(job, 'The tag is the commit build-test validated'));
    });

    it(`${name} refuses a tag that is not the commit CI validated`, () => {
      const check = step(job, 'The tag is the commit build-test validated').run;
      const root = mkdtempSync(join(tmpdir(), 'ollo-tag-'));
      const git = (...args) => execFileSync('git', args, { cwd: root, encoding: 'utf8' }).trim();
      git('init', '-q');
      git('-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-q', '--allow-empty', '-m', 'x');
      const head = git('rev-parse', 'HEAD');
      assert.equal(runStep(check, root, { GITHUB_SHA: head }).status, 0);
      assert.notEqual(runStep(check, root, { GITHUB_SHA: '0'.repeat(40) }).status, 0);
    });
  }

  it('server builds with mac/build-server.sh, on Linux', () => {
    assert.equal(server.needs, 'release');
    assert.equal(server['runs-on'], 'ubuntu-24.04');
    assert.equal(step(server, 'Build').run, 'bash mac/build-server.sh');
  });

  it('app builds a release at the released version, numbered by the run, and makes the disk image', () => {
    assert.deepEqual(app.needs, ['release', 'server']);
    assert.equal(app['runs-on'], 'macos-15');
    assert.equal(app.env.VERSION, '${{ needs.release.outputs.version }}');
    assert.equal(app.env.TAG, 'v${{ needs.release.outputs.version }}');
    assert.equal(app.env.BUILD, '${{ github.run_number }}');
    assert.equal(step(app, 'Build the app').run, 'bash mac/build.sh --release --version "$VERSION" --build "$BUILD"');
    assert.equal(step(app, 'Make the disk image').run, 'bash mac/make-dmg.sh');
    // dmgbuild comes only from the hash-pinned wheels, into the job's own venv, before the image is made.
    const dmgbuild = step(app, 'Set up dmgbuild').run;
    assert.match(dmgbuild, /--require-hashes --no-deps --only-binary :all: -r mac\/dmg-requirements\.txt/);
    assert.ok(indexOf(app, 'Set up dmgbuild') < indexOf(app, 'Make the disk image'));
    assert.equal(step(app, 'Make the disk image').env.DMGBUILD_PYTHON, '${{ runner.temp }}/dmgbuild/bin/python');
    assert.ok(indexOf(app, 'Build the app') < indexOf(app, 'Make the disk image'));
  });

  it('app notarizes and signs for Sparkle only with their secrets, and says whether it notarized', () => {
    assert.equal(step(app, 'Import the Developer ID certificate').if, "env.HAS_DEVELOPER_ID == 'true'");
    const notarize = step(app, 'Notarize and staple');
    assert.equal(notarize.if, "env.HAS_DEVELOPER_ID == 'true' && env.HAS_NOTARY == 'true'");
    assert.match(notarize.run, /notarized=true" >>"\$GITHUB_OUTPUT"$/m);
    assert.equal(app.outputs.notarized, '${{ steps.notarize.outputs.notarized }}');
    assert.equal(step(app, 'Sign for Sparkle and write the appcast').if, "env.HAS_SPARKLE_KEY == 'true'");
  });
});

describe('publish job', () => {
  it('runs no project code: it checks nothing out, and installs nothing', () => {
    assert.deepEqual(publish.permissions, { contents: 'write' });
    assert.deepEqual(publish.needs, ['release', 'app']);
    assert.equal(publish.if, "needs.release.outputs.released == 'true'");
    assert.ok(publish.steps.every((s) => !(s.uses ?? '').startsWith('actions/checkout')));
    for (const s of publish.steps.filter((s) => s.run)) assert.doesNotMatch(s.run, /npm|npx|bash |\.sh\b/);
  });

  it('adds the first-launch steps unless the disk image was notarized', () => {
    assert.equal(step(publish, 'Add the first-launch steps to the notes').if, "needs.app.outputs.notarized != 'true'");
  });

  // A fake gh that records its arguments and serves the release's body from a file.
  const sandbox = (files, body) => {
    const root = mkdtempSync(join(tmpdir(), 'ollo-publish-'));
    const bin = join(root, 'bin');
    mkdirSync(bin);
    mkdirSync(join(root, 'release'));
    mkdirSync(join(root, 'tmp'));
    for (const f of files) writeFileSync(join(root, 'release', f), f);
    writeFileSync(join(root, 'body'), body);
    writeFileSync(
      join(bin, 'gh'),
      `#!/bin/bash
printf '%s\\n' "$*" >> '${join(root, 'calls')}'
if [ "$1 $2" = "release view" ]; then cat '${join(root, 'body')}'; fi
for ((i = 1; i <= $#; i++)); do
  if [ "\${!i}" = --notes-file ]; then j=$((i + 1)); cp "\${!j}" '${join(root, 'body')}'; fi
done
`,
    );
    chmodSync(join(bin, 'gh'), 0o755);
    const run = (name) => {
      const result = runStep(step(publish, name).run, root, {
        PATH: `${bin}:${process.env.PATH}`,
        VERSION: '0.1.0',
        RUNNER_TEMP: join(root, 'tmp'),
      });
      assert.equal(result.status, 0, result.stdout + result.stderr);
    };
    const calls = () => (existsSync(join(root, 'calls')) ? readFileSync(join(root, 'calls'), 'utf8') : '');
    return { run, calls, body: () => readFileSync(join(root, 'body'), 'utf8') };
  };

  it('attaches the disk image and the appcast to the release semantic-release made', () => {
    const s = sandbox(['Ollo-0.1.0.dmg', 'appcast.xml'], '');
    s.run('Attach the disk image and the appcast');
    assert.equal(s.calls(), 'release upload v0.1.0 release/Ollo-0.1.0.dmg release/appcast.xml --clobber\n');
  });

  it('attaches the disk image alone when there is no appcast', () => {
    const s = sandbox(['Ollo-0.1.0.dmg'], '');
    s.run('Attach the disk image and the appcast');
    assert.equal(s.calls(), 'release upload v0.1.0 release/Ollo-0.1.0.dmg --clobber\n');
  });

  it('appends the first-launch steps to the notes once, however often it runs', () => {
    const s = sandbox([], '## Features\n\n* record from the menu bar\n');
    s.run('Add the first-launch steps to the notes');
    s.run('Add the first-launch steps to the notes');
    const body = s.body();
    assert.ok(body.startsWith('## Features\n\n* record from the menu bar\n'));
    assert.equal(body.match(/^### Opening it the first time$/gm).length, 1);
    assert.match(body, /macOS 14, right-click/);
    assert.match(body, /Open Anyway\*\* in System Settings → Privacy & Security/);
  });

  it('publishes the draft as the latest release only after the files are attached', () => {
    assert.ok(indexOf(publish, 'Attach the disk image and the appcast') < indexOf(publish, 'Publish'));
    assert.ok(indexOf(publish, 'Add the first-launch steps to the notes') < indexOf(publish, 'Publish'));
    const s = sandbox([], '');
    s.run('Publish');
    assert.equal(s.calls(), 'release edit v0.1.0 --title Ollo 0.1.0 --draft=false --latest\n');
  });
});
