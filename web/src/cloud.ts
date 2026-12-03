// The opt-in cloud model, as the page shows it: which models are in the cloud, which project keeps its meetings
// local, and what wrote a summary. Off by default; when on, the page says so plainly on every view (the sidebar).

/** One model as the health check last saw it (timeline.models). */
export type ModelRow = {
  role: string;
  name: string;
  connected: boolean;
  cloud: boolean;
  provider: string | null;
};

const roleLabel: Record<string, string> = { summaries: "Summaries", decisions: "Double-checks", search: "Search by meaning" };

/**
 * The model that answers the live checks on this Mac or network, for Settings → Models: one set apart for them (a
 * decision chat model, or a decision model, as the health check lists it), else the summaries model, which answers them
 * when none is (Decisions/Deciders.cs). Null only when no model is set at all.
 */
export function liveChecksModel(
  models: readonly ModelRow[],
  value: (name: string) => string | null,
): { name: string; connected: boolean | undefined } | null {
  const local = (role: string) => models.find((m) => m.role === role && !m.cloud);
  const own = value("DecisionChatModel") ?? local("decisions")?.name ?? value("DecisionModel");
  if (own) return { name: own, connected: local("decisions")?.connected };
  const summaries = local("summaries")?.name ?? value("Model");
  return summaries ? { name: `${summaries} (the summaries model)`, connected: local("summaries")?.connected } : null;
}

/** Whether any model in use is the cloud one. */
export function cloudOn(models: readonly ModelRow[]): boolean {
  return models.some((m) => m.cloud);
}

/**
 * The sidebar's label for a model: "Summaries: Claude (cloud)" for a cloud one; "Summaries (Keep local)" for the local
 * one beside it, which only Keep-local projects use; else just the role.
 */
export function modelRowLabel(m: ModelRow, models: readonly ModelRow[]): string {
  const role = roleLabel[m.role] ?? m.role;
  if (m.cloud) return `${role}: ${m.provider ?? "cloud model"} (cloud)`;
  return models.some((o) => o.cloud && o.role === m.role) ? `${role} (Keep local)` : role;
}

/**
 * The sidebar's status line for a model, beside a "cloud" pill for a cloud one: "Summaries: Claude"; "Summaries (Keep
 * local)" for the local one beside it; else just the role.
 */
export function modelStatusLabel(m: ModelRow, models: readonly ModelRow[]): string {
  const role = roleLabel[m.role] ?? m.role;
  if (m.cloud) return `${role}: ${m.provider ?? "cloud model"}`;
  return models.some((o) => o.cloud && o.role === m.role) ? `${role} (Keep local)` : role;
}

/** A stable key for a model row: a role can have a cloud and a local model. */
export function modelKey(m: ModelRow): string {
  return `${m.role}-${m.cloud ? "cloud" : "local"}`;
}

/** The local summaries model is connected: Keep-local meetings can be summarized. */
export function localReady(models: readonly ModelRow[]): boolean {
  return models.some((m) => !m.cloud && m.role === "summaries" && m.connected);
}

/** What a waiting Keep-local meeting or recording says while no local model is connected (with a cloud model on). */
export const LOCAL_ONLY_WAITING = "Local only: no local model connected";

/**
 * The line under a summary saying what wrote it: the model, and whether in the cloud (with the provider) or on your
 * own model server. Notes imported from your vault say so.
 */
export function writtenBy(model: string | null, where: string | null, provider: string | null): string {
  if (!model) return "";
  if (model.startsWith("imported")) return model;
  return `Written by ${writtenWhere(model, where, provider)}`;
}

/** The model and where it ran, for the meeting's "Written by" line: "qwen3 on your own model server (local)". */
export function writtenWhere(model: string, where: string | null, provider: string | null): string {
  if (model.startsWith("imported")) return model;
  if (where === "cloud") return `${model} in the cloud (${provider ?? "cloud model"})`;
  return `${model} on your own model server (local)`;
}

/** Whether a meeting of this project waits for the local model: Keep local, a cloud model on, and no local model. */
export function waitsForLocal(keepLocal: boolean, models: readonly ModelRow[]): boolean {
  return keepLocal && cloudOn(models) && !localReady(models);
}

/**
 * Where Ask's answers come from, said under the question: your own model, or the cloud model (and what it leaves out).
 * `project` is the project asked within, if any.
 */
export function askNote(models: readonly ModelRow[], project: { name: string; keepLocal: boolean } | null): string {
  const scope = project ? ` in ${project.name}` : "";
  const cloud = models.find((m) => m.cloud && m.role === "summaries");
  if (!cloud || project?.keepLocal)
    return `Answered by your own model server from the meetings that match best${scope}. Nothing leaves your machine or your own network.`;
  return `Answered by ${cloud.provider ?? "the cloud model"} (cloud) from the meetings that match best${scope}: your question and their notes and passages go to it.${project ? "" : " Meetings of Keep-local projects are left out."}`;
}

/** The note under an Ask answer when meetings of Keep-local projects were left out of the cloud model's question. */
export function leftOutNote(leftOut: number): string | null {
  if (leftOut <= 0) return null;
  return `${leftOut} ${leftOut === 1 ? "meeting" : "meetings"} of Keep-local projects left out: the cloud model doesn't see them. Ask within such a project to use your local model.`;
}
