// The recorder's three network steps. Each runs in one state of the recorder machine and answers with the event
// that moves it on; each is safe to run again after a reload.
//   Announcing  startRecording: the app's Meeting machine starts in Announced (or already has this audio)
//   Uploading   PUT /recordings/<sha256>: the app takes the bytes only while that meeting is Announced
//   Confirming  recordingUploaded: the app hashes what landed and the meeting moves to Transcribing
import type { Snapshot } from "@traxsharp/state-machine";
import { recordingUploaded, saveMarks, setMeetingType, startRecording, TraxOperationError } from "../trax/index.g";
import { problemText } from "../format";
import { sessionKey } from "../key";
import { sha256OfBlob } from "../sha256";
import { audioOf } from "./store";
import { context, stateOf, type RecContext, type RecTrigger } from "./machine";

export type StepResult = { trigger: RecTrigger; input?: Partial<RecContext> };

const fail = (error: string): StepResult => ({ trigger: "Fail", input: { error } });

export async function runStep(snapshot: Snapshot): Promise<StepResult | null> {
  const ctx = context(snapshot);
  try {
    switch (stateOf(snapshot)) {
      case "Announcing":
        return await announce(ctx);
      case "Uploading":
        return await upload(ctx);
      case "Confirming":
        return await confirm(ctx);
      default:
        return null;
    }
  } catch (e) {
    if (e instanceof TraxOperationError) return fail(e.code ? problemText(e.code) : e.message);
    return fail(e instanceof Error ? `Couldn't reach the app (${e.message}).` : String(e));
  }
}

async function announce(ctx: RecContext): Promise<StepResult> {
  const audio = await audioOf(ctx.id, ctx.mime);
  if (audio.size === 0) return fail("The recording's audio is missing from this browser.");
  const sha256 = await sha256OfBlob(audio);
  const answer = await startRecording({
    fileName: ctx.fileName,
    sizeBytes: audio.size,
    sha256,
    recordedAt: ctx.startedAt,
    imported: ctx.imported ?? false,
  });
  const { state, problem } = answer?.output ?? {};
  // The notes made while recording go to the meeting now that it exists (merged, so sending them twice is harmless).
  if ((!problem || problem === "DUPLICATE") && ctx.marks?.length) {
    const saved = (await saveMarks({ sha256, marks: ctx.marks, merge: true }))?.output?.problem;
    if (saved) return fail(problemText(saved));
  }
  // So is the type picked in the brief. A type deleted since is no reason to hold the recording back: it is left out.
  if ((!problem || problem === "DUPLICATE") && ctx.meetingType) await setMeetingType({ sha256, type: ctx.meetingType });
  if (!problem) return { trigger: "Announced", input: { sha256, sizeBytes: audio.size } };
  // The same audio again: upload it if the app is still waiting for it, otherwise it is already there.
  if (problem === "DUPLICATE")
    return state === "Announced"
      ? { trigger: "Announced", input: { sha256, sizeBytes: audio.size } }
      : { trigger: "AlreadyThere", input: { sha256 } };
  return fail(problemText(problem));
}

async function upload(ctx: RecContext): Promise<StepResult> {
  const key = sessionKey();
  if (!key || !ctx.sha256) return fail("Sign in again to upload.");
  const audio = await audioOf(ctx.id, ctx.mime);
  const response = await fetch(`/recordings/${ctx.sha256}`, {
    method: "PUT",
    headers: { "X-Api-Key": key, "Content-Type": ctx.mime || "application/octet-stream" },
    body: audio,
  });
  if (response.status === 204) return { trigger: "Uploaded" };
  const body = (await response.json().catch(() => ({}))) as { problem?: string; state?: string };
  // Already past Announced: an earlier upload landed and was confirmed; the confirm step sorts it out.
  if (response.status === 409 && body.problem === "NOT_ANNOUNCED") return { trigger: "Uploaded" };
  if (response.status === 401 || response.status === 403) return fail("The app refused the key. Sign in again.");
  return fail(body.problem ? problemText(body.problem) : `The upload failed (HTTP ${response.status}).`);
}

async function confirm(ctx: RecContext): Promise<StepResult> {
  const answer = await recordingUploaded({ sha256: ctx.sha256 ?? "" });
  const { state, problem } = answer?.output ?? {};
  if (!problem) return { trigger: "Confirmed" };
  // Arrived was already fired (a reload between the call and its answer): the meeting has moved on.
  if (problem === "NO_TRANSITION" && state && state !== "Announced") return { trigger: "Confirmed" };
  return fail(problemText(problem));
}
