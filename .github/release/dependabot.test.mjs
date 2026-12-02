// Dependabot's side of the supply chain: dependabot_lockfiles.yml's split (a read-only job runs the restore in the SDK
// image the Dockerfile pins and hands over a patch of the four lock files; a job that runs nothing but git checks the
// patch and commits it through the API), dependabot.yml's choices, and CODEOWNERS. The shell steps are run here as
// written in the workflow, against temporary repositories and a fake docker.
import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { chmodSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { describe, it } from 'node:test';
import { fileURLToPath } from 'node:url';
import yaml from 'js-yaml';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const workflow = yaml.load(readFileSync(join(root, '.github', 'workflows', 'dependabot_lockfiles.yml'), 'utf8'));
const { resolve, commit } = workflow.jobs;
const dependabot = yaml.load(readFileSync(join(root, '.github', 'dependabot.yml'), 'utf8'));

const LOCKFILES = [
  'src/Ollo/packages.lock.json',
  'src/Ollo/packages.mac.lock.json',
  'src/Ollo/tests/Ollo.Tests/packages.lock.json',
  'src/Ollo/tests/Ollo.PageTests/packages.lock.json',
];
const PROJECTS = ['src/Ollo/Ollo.csproj', 'src/Ollo/tests/Ollo.Tests/Ollo.Tests.csproj'];

const step = (job, name) => {
  const found = job.steps.find((s) => s.name === name);
  assert.ok(found, `no step named '${name}'`);
  return found;
};

// Runs a step's script with bash, from `cwd`, as Actions would (bash -e).
const runStep = (script, cwd, env) =>
  spawnSync('bash', ['-e', '-c', script], { cwd, env: { ...process.env, ...env }, encoding: 'utf8' });

const git = (cwd, ...args) =>
  execFileSync('git', ['-c', 'user.name=t', '-c', 'user.email=t@t', '-c', 'commit.gpgsign=false', ...args], {
    cwd,
    encoding: 'utf8',
  });

// A repository with the four lock files, the two projects and a source file, committed.
const repo = () => {
  const dir = mkdtempSync(join(tmpdir(), 'ollo-deps-'));
  git(dir, 'init', '-q');
  for (const f of [...LOCKFILES, ...PROJECTS, 'src/Ollo/Program.cs']) {
    mkdirSync(join(dir, dirname(f)), { recursive: true });
    writeFileSync(join(dir, f), `${f}\n`);
  }
  git(dir, 'add', '-A');
  git(dir, 'commit', '-qm', 'base');
  return dir;
};

// A patch made in a copy of `dir` by `edit`, as the resolve job's `git diff --binary` would make it.
const patchFrom = (dir, edit, ...paths) => {
  const copy = mkdtempSync(join(tmpdir(), 'ollo-deps-copy-'));
  git(copy, 'clone', '-q', dir, '.');
  edit(copy);
  return git(copy, 'diff', '--binary', '--', ...paths);
};

const hasTools = spawnSync('bash', ['-c', 'command -v jq && echo | base64 -w0'], { encoding: 'utf8' }).status === 0;

describe('the workflow', () => {
  it('runs on pull requests to main that touch the NuGet manifest, a lock file or a project, with no permissions by default', () => {
    assert.deepEqual(Object.keys(workflow.on), ['pull_request']);
    assert.deepEqual(workflow.on.pull_request.branches, ['main']);
    assert.deepEqual(workflow.on.pull_request.paths, [
      'src/Ollo/Directory.Packages.props',
      'src/Ollo/**/packages*.lock.json',
      'src/Ollo/**/*.csproj',
    ]);
    assert.deepEqual(workflow.permissions, {});
    assert.equal(workflow.concurrency['cancel-in-progress'], true);
  });

  it("acts only on Dependabot's pull requests, by the pull request's author", () => {
    // Any Dependabot branch: the weekly pull request carries every ecosystem and is named after its group. The paths
    // filter above holds the workflow to pull requests that change the NuGet pins or lock files.
    assert.equal(
      resolve.if,
      "github.event.pull_request.user.login == 'dependabot[bot]' && startsWith(github.head_ref, 'dependabot/')",
    );
    assert.equal(commit.needs, 'resolve');
    assert.equal(commit.if, "needs.resolve.outputs.changed == 'true'");
  });

  it('pins every action by its full commit SHA', () => {
    const uses = Object.values(workflow.jobs).flatMap((job) => job.steps.map((s) => s.uses).filter(Boolean));
    assert.ok(uses.length > 0);
    for (const u of uses) assert.match(u, /^[\w.-]+\/[\w.-]+@[0-9a-f]{40}$/, u);
  });

  it('hardens both runners and blocks egress', () => {
    for (const job of [resolve, commit]) {
      const harden = job.steps[0];
      assert.match(harden.uses, /^step-security\/harden-runner@/);
      assert.equal(harden.with['egress-policy'], 'block');
    }
    // The job that holds the write token reaches GitHub and nothing else.
    const allowed = step(commit, 'Harden runner').with['allowed-endpoints'].trim().split(/\s+/);
    for (const host of allowed) assert.match(host, /^([\w-]+\.)*(github\.com|githubusercontent\.com):443$/, host);
  });
});

describe('resolve job: runs the restore, with a read-only token', () => {
  it('has contents: read and nothing else, and no secret', () => {
    assert.deepEqual(resolve.permissions, { contents: 'read' });
    assert.doesNotMatch(JSON.stringify(resolve), /secrets\./);
    assert.equal(step(resolve, 'Checkout the pull request branch').with['persist-credentials'], false);
  });

  it('regenerates all four lock files: the Mac variant first, then the server, the tests and the page scenarios', () => {
    const restore = step(resolve, 'Regenerate the lock files').env.RESTORE;
    assert.deepEqual(
      restore.split(';').map((s) => s.trim()),
      [
        'set -e',
        'dotnet restore src/Ollo -p:OlloMac=true --force-evaluate -p:NuGetAudit=false',
        'dotnet restore src/Ollo --force-evaluate -p:NuGetAudit=false',
        'dotnet restore src/Ollo/tests/Ollo.Tests/Ollo.Tests.csproj --force-evaluate -p:NuGetAudit=false',
        'dotnet restore src/Ollo/tests/Ollo.PageTests/Ollo.PageTests.csproj --force-evaluate -p:NuGetAudit=false',
      ],
    );
  });

  // The restore step, run against a fake docker that records its arguments.
  const restoreWith = (cwd) => {
    const bin = mkdtempSync(join(tmpdir(), 'ollo-docker-'));
    const calls = join(bin, 'calls');
    writeFileSync(join(bin, 'docker'), `#!/bin/bash\nprintf '%s\\n' "$@" >'${calls}'\n`);
    chmodSync(join(bin, 'docker'), 0o755);
    const s = step(resolve, 'Regenerate the lock files');
    const result = runStep(s.run, cwd, { PATH: `${bin}:${process.env.PATH}`, RESTORE: s.env.RESTORE });
    return { result, args: existsSync(calls) ? readFileSync(calls, 'utf8').trimEnd().split('\n') : [] };
  };

  it("restores in the SDK image ops/docker/Dockerfile pins, as the runner's user, with no capabilities", () => {
    const { result, args } = restoreWith(root);
    assert.equal(result.status, 0, result.stderr);
    const sdk = /^ARG SDK=(.+)$/m.exec(readFileSync(join(root, 'ops', 'docker', 'Dockerfile'), 'utf8'))[1];
    assert.match(sdk, /^mcr\.microsoft\.com\/dotnet\/sdk:\S+@sha256:[0-9a-f]{64}$/);
    const image = args.indexOf(sdk);
    assert.ok(image > 0, args.join(' '));
    assert.deepEqual(args.slice(image), [sdk, 'bash', '-c', step(resolve, 'Regenerate the lock files').env.RESTORE]);
    const before = args.slice(0, image).join(' ');
    assert.match(before, /^run --rm --user \d+:\d+ --cap-drop ALL --security-opt no-new-privileges:true /);
    assert.doesNotMatch(before, /--privileged|docker\.sock|--network/);
  });

  it('refuses an SDK image that is not pinned by digest', () => {
    const dir = mkdtempSync(join(tmpdir(), 'ollo-sdk-'));
    mkdirSync(join(dir, 'ops', 'docker'), { recursive: true });
    writeFileSync(join(dir, 'ops', 'docker', 'Dockerfile'), 'ARG SDK=mcr.microsoft.com/dotnet/sdk:10.0\n');
    const { result, args } = restoreWith(dir);
    assert.notEqual(result.status, 0);
    assert.deepEqual(args, []);
  });

  it('hands over a patch of the four lock files alone', () => {
    const dir = repo();
    for (const f of [...LOCKFILES, 'src/Ollo/Program.cs']) writeFileSync(join(dir, f), 'changed\n');
    mkdirSync(join(dir, 'src', 'Ollo', 'obj'));
    writeFileSync(join(dir, 'src', 'Ollo', 'obj', 'project.assets.json'), '{}\n');
    const temp = mkdtempSync(join(tmpdir(), 'ollo-runner-'));
    const output = join(temp, 'output');
    const s = step(resolve, 'Collect the lock-file changes');
    const result = runStep(s.run, dir, { ...s.env, RUNNER_TEMP: temp, GITHUB_OUTPUT: output });
    assert.equal(result.status, 0, result.stderr);
    assert.equal(readFileSync(output, 'utf8'), 'changed=true\n');
    const named = readFileSync(join(temp, 'lockfiles.patch'), 'utf8').match(/^diff --git a\/\S+/gm);
    assert.deepEqual(named.map((l) => l.slice('diff --git a/'.length)).sort(), [...LOCKFILES].sort());
  });

  it('says nothing changed when the lock files already agree', () => {
    const dir = repo();
    const temp = mkdtempSync(join(tmpdir(), 'ollo-runner-'));
    const output = join(temp, 'output');
    const s = step(resolve, 'Collect the lock-file changes');
    assert.equal(runStep(s.run, dir, { ...s.env, RUNNER_TEMP: temp, GITHUB_OUTPUT: output }).status, 0);
    assert.equal(readFileSync(output, 'utf8'), 'changed=false\n');
  });

  it("stops on a branch whose tip is the workflow's own heal commit", () => {
    const dir = repo();
    const output = join(dir, '..', `${Date.now()}-output`);
    const run = () => {
      writeFileSync(output, '');
      runStep(step(resolve, 'Stop if this branch has already been healed').run, dir, {
        HEAL_COMMIT_SUBJECT: workflow.env.HEAL_COMMIT_SUBJECT,
        GITHUB_OUTPUT: output,
      });
      return readFileSync(output, 'utf8');
    };
    assert.equal(run(), 'skip=false\n');
    git(dir, 'commit', '-q', '--allow-empty', '-m', workflow.env.HEAL_COMMIT_SUBJECT);
    assert.equal(run(), 'skip=true\n');
  });
});

describe('commit job: runs nothing but git, and commits through the API', () => {
  it('is the only job with a write scope, and runs no dependency code', () => {
    assert.deepEqual(commit.permissions, { contents: 'write', actions: 'read' });
    const runs = commit.steps.filter((s) => s.run).map((s) => s.run);
    for (const run of runs) assert.doesNotMatch(run, /dotnet|docker|npm|node |swift|git push/);
  });

  it('hands the token only to the step that calls the API, and commits with createCommitOnBranch', () => {
    const withToken = commit.steps.filter((s) => JSON.stringify(s).includes('secrets.'));
    assert.deepEqual(
      withToken.map((s) => s.name),
      ['Commit through the API, so the commit is signed'],
    );
    assert.deepEqual(withToken[0].env, { GH_TOKEN: '${{ secrets.GITHUB_TOKEN }}' });
    assert.match(withToken[0].run, /gh api graphql --input "\$RUNNER_TEMP\/payload\.json"/);
    assert.match(step(commit, 'Build the commit').run, /createCommitOnBranch\(input: \$input\)/);
    assert.match(step(commit, 'Build the commit').run, /expectedHeadOid: \$oid/);
  });

  it('downloads the patch outside the checkout', () => {
    assert.equal(step(commit, 'Download the patch').with.path, '${{ runner.temp }}/lockfiles');
  });

  // The apply step, run against a repository and a patch.
  const apply = (dir, patch) => {
    const temp = mkdtempSync(join(tmpdir(), 'ollo-runner-'));
    mkdirSync(join(temp, 'lockfiles'));
    writeFileSync(join(temp, 'lockfiles', 'lockfiles.patch'), patch);
    const s = step(commit, 'Apply, restricted to the lock files');
    return runStep(s.run, dir, { ...s.env, RUNNER_TEMP: temp });
  };

  it('applies a patch of the lock files', () => {
    const dir = repo();
    const patch = patchFrom(dir, (c) => LOCKFILES.forEach((f) => writeFileSync(join(c, f), 'healed\n')), ...LOCKFILES);
    const result = apply(dir, patch);
    assert.equal(result.status, 0, result.stderr);
    for (const f of LOCKFILES) assert.equal(readFileSync(join(dir, f), 'utf8'), 'healed\n');
  });

  it('refuses a patch that names any other file, before applying any of it', () => {
    const dir = repo();
    const patch = patchFrom(
      dir,
      (c) => {
        writeFileSync(join(c, LOCKFILES[0]), 'healed\n');
        writeFileSync(join(c, 'src/Ollo/Program.cs'), 'evil\n');
      },
      LOCKFILES[0],
      'src/Ollo/Program.cs',
    );
    const result = apply(dir, patch);
    assert.notEqual(result.status, 0);
    assert.match(result.stdout, /src\/Ollo\/Program\.cs/);
    assert.equal(readFileSync(join(dir, LOCKFILES[0]), 'utf8'), `${LOCKFILES[0]}\n`);
    assert.equal(readFileSync(join(dir, 'src/Ollo/Program.cs'), 'utf8'), 'src/Ollo/Program.cs\n');
  });

  it('refuses a patch that changes a mode or adds a file', () => {
    const dir = repo();
    const mode = patchFrom(dir, (c) => chmodSync(join(c, LOCKFILES[0]), 0o755), LOCKFILES[0]);
    assert.match(mode, /^new mode 100755$/m);
    assert.notEqual(apply(dir, mode).status, 0);
    const added = patchFrom(
      dir,
      (c) => {
        writeFileSync(join(c, 'src/Ollo/new.lock.json'), '{}\n');
        git(c, 'add', '-N', 'src/Ollo/new.lock.json');
      },
      'src/Ollo/new.lock.json',
    );
    assert.notEqual(apply(dir, added).status, 0);
    assert.ok(!existsSync(join(dir, 'src/Ollo/new.lock.json')));
  });

  it('accepts an empty patch, when only project files were reverted', () => {
    const dir = repo();
    writeFileSync(join(dir, PROJECTS[0]), 'reverted\n');
    assert.equal(apply(dir, '').status, 0);
  });

  it('refuses to go on when anything but the lock files and the projects changed', () => {
    const dir = repo();
    writeFileSync(join(dir, 'src/Ollo/Program.cs'), 'changed\n');
    const result = apply(dir, '');
    assert.notEqual(result.status, 0);
    assert.match(result.stdout, /src\/Ollo\/Program\.cs/);
  });

  it('builds a commit of the changed lock files and projects, on the tip it checked out', { skip: !hasTools }, () => {
    const dir = repo();
    writeFileSync(join(dir, LOCKFILES[1]), 'healed\n');
    writeFileSync(join(dir, PROJECTS[0]), 'reverted\n');
    git(dir, 'add', PROJECTS[0]); // `git checkout <base> -- '*.csproj'` stages its reverts
    const temp = mkdtempSync(join(tmpdir(), 'ollo-runner-'));
    const output = join(temp, 'output');
    const result = runStep(step(commit, 'Build the commit').run, dir, {
      RUNNER_TEMP: temp,
      GITHUB_OUTPUT: output,
      GITHUB_REPOSITORY: 'TraxSharp/Ollo',
      HEAD_REF: 'dependabot/nuget/src/Ollo/x',
      HEAL_COMMIT_SUBJECT: workflow.env.HEAL_COMMIT_SUBJECT,
    });
    assert.equal(result.status, 0, result.stderr);
    assert.equal(readFileSync(output, 'utf8'), 'commit=true\n');
    const { input } = JSON.parse(readFileSync(join(temp, 'payload.json'), 'utf8')).variables;
    assert.deepEqual(input.branch, {
      repositoryNameWithOwner: 'TraxSharp/Ollo',
      branchName: 'dependabot/nuget/src/Ollo/x',
    });
    assert.equal(input.expectedHeadOid, git(dir, 'rev-parse', 'HEAD').trim());
    assert.equal(input.message.headline, workflow.env.HEAL_COMMIT_SUBJECT);
    assert.deepEqual(
      Object.fromEntries(input.fileChanges.additions.map((a) => [a.path, Buffer.from(a.contents, 'base64').toString()])),
      { [LOCKFILES[1]]: 'healed\n', [PROJECTS[0]]: 'reverted\n' },
    );
    assert.deepEqual(input.fileChanges.deletions, []);
  });
});

describe('dependabot.yml', () => {
  const update = (ecosystem, directory) =>
    dependabot.updates.find(
      (u) => u['package-ecosystem'] === ecosystem && (u.directory === directory || u.directories?.includes(directory)),
    );

  it('covers every ecosystem the repository pins, each waiting a week before proposing a release', () => {
    const covered = [
      ['nuget', '/src/Ollo'],
      ['npm', '/web'],
      ['npm', '/'],
      ['github-actions', '/'],
      ['docker', '/ops/docker'],
      ['docker', '/ops/docker/egress'],
      ['swift', '/mac'],
      ['pip', '/mac'],
    ];
    for (const [ecosystem, directory] of covered) assert.ok(update(ecosystem, directory), `${ecosystem} ${directory}`);
    for (const u of dependabot.updates) {
      if (u['open-pull-requests-limit'] === 0) continue; // security updates only, which no cooldown delays
      assert.deepEqual(u.cooldown, { 'default-days': 7 }, u['package-ecosystem']);
    }
  });

  it('proposes every ecosystem in one weekly pull request, minor and patch updates only', () => {
    assert.deepEqual(Object.keys(dependabot['multi-ecosystem-groups']), ['weekly']);
    assert.equal(dependabot['multi-ecosystem-groups'].weekly.schedule.interval, 'weekly');
    for (const u of dependabot.updates) {
      const name = u['package-ecosystem'];
      if (u['open-pull-requests-limit'] === 0) {
        // Sparkle: security updates only, outside the weekly group.
        assert.equal(u['multi-ecosystem-group'], undefined, name);
        continue;
      }
      assert.equal(u['multi-ecosystem-group'], 'weekly', name);
      assert.deepEqual(u.patterns, ['*'], name);
      assert.equal(u.groups, undefined, `${name}: its own groups would split the weekly pull request`);
      assert.deepEqual(
        u.ignore.find((i) => i['dependency-name'] === '*')['update-types'],
        ['version-update:semver-major'],
        `${name}: a major would hold the weekly pull request back`,
      );
    }
  });

  it('never ignores Trax beyond its majors', () => {
    const nuget = update('nuget', '/src/Ollo');
    assert.ok(nuget.ignore.every((i) => !/^Trax/i.test(i['dependency-name'])));
  });

  it('names the lock files the workflow regenerates, and the workflow regenerates every one in the repository', () => {
    const found = readdirSync(join(root, 'src'), { recursive: true })
      .map((f) => `src/${f}`.replaceAll('\\', '/'))
      .filter((f) => /(^|\/)packages[^/]*\.lock\.json$/.test(f) && !/\/(bin|obj)\//.test(f));
    assert.deepEqual(found.sort(), [...LOCKFILES].sort());
    for (const s of [step(resolve, 'Collect the lock-file changes'), step(commit, 'Apply, restricted to the lock files')]) {
      assert.deepEqual(s.env.LOCKFILES.split(' '), LOCKFILES);
    }
  });
});

describe('CODEOWNERS', () => {
  const lines = readFileSync(join(root, '.github', 'CODEOWNERS'), 'utf8')
    .split('\n')
    .filter((l) => l.trim() && !l.startsWith('#'))
    .map((l) => l.trim().split(/\s+/));

  it('gives every path the maintainer, starting with the catch-all', () => {
    assert.deepEqual(lines[0], ['*', '@Theauxm']);
    for (const l of lines) assert.deepEqual(l.slice(1), ['@Theauxm'], l.join(' '));
  });

  it('names only paths that exist, so a rename never leaves one without its explicit owner', () => {
    for (const [path] of lines.slice(1)) {
      const full = join(root, path.slice(1));
      if (!path.includes('*')) {
        assert.ok(existsSync(full), `${path} does not exist`);
        continue;
      }
      // One wildcard, in the file name: /dir/*.ext.
      const pattern = new RegExp(`^${path.split('/').pop().replace('.', '\\.').replace('*', '[^/]*')}$`);
      assert.ok(readdirSync(dirname(full)).some((f) => pattern.test(f)), `${path} matches nothing`);
    }
  });

  it('lists the release- and supply-chain-critical paths explicitly', () => {
    const paths = lines.map(([p]) => p);
    for (const p of [
      '/.github/',
      '/.releaserc.json',
      '/package-lock.json',
      '/src/Ollo/Directory.Packages.props',
      ...LOCKFILES.map((f) => `/${f}`),
      '/web/package-lock.json',
      '/mac/Package.resolved',
      '/mac/Resources/sparkle-public-key.txt',
      '/mac/Sources/Ollo/SpeechTools.swift',
      '/ops/docker/',
      '/ops/licenses/',
    ]) {
      assert.ok(paths.includes(p), p);
    }
  });
});
