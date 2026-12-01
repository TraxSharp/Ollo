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
