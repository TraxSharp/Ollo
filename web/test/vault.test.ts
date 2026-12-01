import { test } from "node:test";
import assert from "node:assert/strict";
import { askForSync, shortRemote } from "../src/vault.ts";

test("shows any git server's remote as host/path", () => {
  assert.equal(shortRemote("git@github.com:me/notes.git"), "github.com/me/notes");
  assert.equal(shortRemote("git@gitea.example.org:team/vault"), "gitea.example.org/team/vault");
  assert.equal(shortRemote("forgejo@git.home.lan:/srv/notes.git"), "git.home.lan/srv/notes");
  assert.equal(shortRemote("git.example.org:me/notes.git"), "git.example.org/me/notes");
  assert.equal(shortRemote("ssh://git@git.example.org:2222/me/notes.git"), "git.example.org:2222/me/notes");
  assert.equal(shortRemote("https://gitea.example.org/me/notes.git/"), "gitea.example.org/me/notes");
  assert.equal(shortRemote("http://10.0.0.5:3000/me/notes"), "10.0.0.5:3000/me/notes");
});

test("never shows a user name or token from an https remote", () => {
  assert.equal(shortRemote("https://me:ghp_secret@github.com/me/notes.git"), "github.com/me/notes");
  assert.equal(shortRemote("https://oauth2:tok@gitlab.example.com/me/notes"), "gitlab.example.com/me/notes");
});

test("leaves a local path as it is", () => {
  assert.equal(shortRemote("/Volumes/Backup/notes.git"), "/Volumes/Backup/notes");
});

test("tells the app only once a sync request has landed without a problem", async () => {
  let told = 0;
  assert.equal(await askForSync(async () => null, () => void told++), null);
  assert.equal(told, 1);
  assert.equal(await askForSync(async () => "SYNCING", () => void told++), "SYNCING");
  assert.equal(told, 1);
  await assert.rejects(
    askForSync(
      async () => {
        throw new Error("offline");
      },
      () => void told++,
    ),
  );
  assert.equal(told, 1);
});
