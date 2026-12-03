import { test } from "node:test";
import assert from "node:assert/strict";
import { askNote, cloudOn, leftOutNote, LOCAL_ONLY_WAITING, modelKey, modelRowLabel, modelStatusLabel, waitsForLocal, writtenBy, writtenWhere, type ModelRow } from "../src/cloud.ts";

const local = (role: string, connected = true): ModelRow => ({ role, name: `local-${role}`, connected, cloud: false, provider: null });
const cloud = (role: string, provider = "Claude"): ModelRow => ({ role, name: `cloud-${role}`, connected: true, cloud: true, provider });

test("with no cloud model the sidebar names the roles as before", () => {
  const models = [local("summaries"), local("decisions")];
  assert.equal(cloudOn(models), false);
  assert.equal(modelRowLabel(models[0]!, models), "Summaries");
  assert.equal(modelRowLabel(models[1]!, models), "Double-checks");
});

test("a cloud model says so plainly, and the local one beside it is for Keep-local projects", () => {
  const models = [cloud("summaries"), cloud("decisions"), local("summaries")];
  assert.equal(cloudOn(models), true);
  assert.equal(modelRowLabel(models[0]!, models), "Summaries: Claude (cloud)");
  assert.equal(modelRowLabel(models[1]!, models), "Double-checks: Claude (cloud)");
  assert.equal(modelRowLabel(models[2]!, models), "Summaries (Keep local)");
  assert.notEqual(modelKey(models[0]!), modelKey(models[2]!));
});

test("a Keep-local meeting waits, and says so, only with a cloud model on and no local model connected", () => {
  assert.equal(waitsForLocal(true, [cloud("summaries"), local("summaries", false)]), true);
  assert.equal(waitsForLocal(true, [cloud("summaries")]), true);
  assert.equal(waitsForLocal(true, [cloud("summaries"), local("summaries")]), false);
  assert.equal(waitsForLocal(false, [cloud("summaries")]), false);
  assert.equal(waitsForLocal(true, [local("summaries", false)]), false);
  assert.equal(LOCAL_ONLY_WAITING, "Local only: no local model connected");
});

test("the summary line says which model wrote it, and whether in the cloud", () => {
  assert.equal(writtenBy("claude-opus-5-5", "cloud", "Claude"), "Written by claude-opus-5-5 in the cloud (Claude)");
  assert.equal(writtenBy("qwen3.6-35b-a3b", "local", null), "Written by qwen3.6-35b-a3b on your own model server (local)");
  assert.equal(writtenBy("imported from your notes", "local", null), "imported from your notes");
  assert.equal(writtenBy(null, null, null), "");
});

test("Ask says how many Keep-local meetings the cloud model didn't see", () => {
  assert.equal(leftOutNote(0), null);
  assert.match(leftOutNote(1) ?? "", /^1 meeting of Keep-local projects left out/);
  assert.match(leftOutNote(3) ?? "", /^3 meetings/);
});

test("Ask's note says where answers come from: never 'nothing leaves' while the cloud model answers", () => {
  assert.match(askNote([local("summaries")], null), /your own model server .*Nothing leaves your machine or your own network\.$/);
  const on = [cloud("summaries"), local("summaries")];
  assert.match(askNote(on, null), /^Answered by Claude \(cloud\).*Keep-local projects are left out\.$/);
  assert.doesNotMatch(askNote(on, null), /Nothing leaves/);
  assert.match(askNote(on, { name: "Legal", keepLocal: true }), /your own model server .* in Legal\. Nothing leaves/);
  assert.match(askNote(on, { name: "Sales", keepLocal: false }), /^Answered by Claude \(cloud\) .* in Sales: your question and their notes and passages go to it\.$/);
});

test("the sidebar's status names the cloud provider (its pill says cloud), and the local model beside it as Keep local", () => {
  const models = [cloud("summaries"), local("summaries"), local("search")];
  assert.equal(modelStatusLabel(models[0]!, models), "Summaries: Claude");
  assert.equal(modelStatusLabel(models[1]!, models), "Summaries (Keep local)");
  assert.equal(modelStatusLabel(models[2]!, models), roleOf(models[2]!, models));
  assert.equal(writtenWhere("claude-opus-5-5", "cloud", "Claude"), "claude-opus-5-5 in the cloud (Claude)");
  assert.equal(writtenWhere("qwen3", null, null), "qwen3 on your own model server (local)");
});

const roleOf = (m: ModelRow, models: readonly ModelRow[]) => modelRowLabel(m, models);
