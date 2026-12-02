// Sending action items to a task app, one press at a time: Apple Reminders through the Mac app, or Things, OmniFocus
// or Todoist through their URL schemes, which open the app with the task filled in. Nothing goes anywhere else.
// Pure but for the remembered choice, so node --test reads it as it is.

export type TaskApp = "none" | "reminders" | "things" | "omnifocus" | "todoist";

export const TASK_APPS: readonly { app: TaskApp; name: string; appOnly?: boolean }[] = [
  { app: "none", name: "None" },
  { app: "reminders", name: "Apple Reminders", appOnly: true },
  { app: "things", name: "Things" },
  { app: "omnifocus", name: "OmniFocus" },
  { app: "todoist", name: "Todoist" },
];

/** An action item to send: its task, who owns it, and the meeting it came from with a link back to it. */
export type Task = { title: string; owner: string; meeting: string; link: string };

/** The page's address that opens this meeting. */
export function meetingLink(origin: string, sha256: string): string {
  return `${origin}/?meeting=${encodeURIComponent(sha256)}`;
}

/** The task's notes: who owns it, the meeting, and the link back. */
export function taskNotes(t: Task): string {
  return `Owner: ${t.owner}\nFrom: ${t.meeting}\n${t.link}`;
}

const q = encodeURIComponent;
const cut = (s: string, n: number) => (s.length > n ? s.slice(0, n - 1) + "…" : s);

/** Whether the app takes several tasks in one link. Todoist's Quick Add takes one. */
export function takesSeveral(app: TaskApp): boolean {
  return app === "reminders" || app === "things" || app === "omnifocus";
}

/**
 * The link that opens the app with these tasks filled in; null for Reminders (the Mac app adds those), for none, and
 * for several tasks to an app that takes one at a time.
 * - Things: things:///add (title, notes), or things:///json for several (culturedcode.com/things/support/articles/2803573).
 * - OmniFocus: omnifocus:///add (name, note), or omnifocus:///paste with TaskPaper text for several
 *   (inside.omnifocus.com/url-schemes).
 * - Todoist: todoist://openquickadd (content, description), the desktop app's Quick Add (developer.todoist.com, URL schemes).
 */
export function taskUrl(app: TaskApp, tasks: readonly Task[]): string | null {
  if (tasks.length === 0) return null;
  const one = tasks.length === 1 ? tasks[0] : null;
  switch (app) {
    case "things":
      if (one) return `things:///add?title=${q(cut(one.title, 4000))}&notes=${q(cut(taskNotes(one), 10000))}`;
      return `things:///json?data=${q(JSON.stringify(tasks.map((t) => ({ type: "to-do", attributes: { title: cut(t.title, 4000), notes: cut(taskNotes(t), 10000) } }))))}`;
    case "omnifocus":
      if (one) return `omnifocus:///add?name=${q(one.title)}&note=${q(taskNotes(one))}`;
      return `omnifocus:///paste?target=inbox&content=${q(taskPaper(tasks))}`;
    case "todoist":
      return one ? `todoist://openquickadd?content=${q(one.title)}&description=${q(taskNotes(one))}` : null;
    default:
      return null;
  }
}

/** Tasks as TaskPaper, which OmniFocus pastes: "- task", its notes indented below it. */
export function taskPaper(tasks: readonly Task[]): string {
  return tasks.map((t) => `- ${t.title.replace(/\s+/g, " ")}\n${taskNotes(t).split("\n").map((l) => `\t${l}`).join("\n")}`).join("\n");
}

const STORAGE = "ollo.taskApp";

/** The app chosen in Settings: in the Mac app, Reminders until you choose; in a browser, none. */
export function readTaskApp(app: boolean): TaskApp {
  let kept: string | null = null;
  try {
    kept = window.localStorage.getItem(STORAGE);
  } catch {
    // Not available: the default.
  }
  const known = TASK_APPS.find((t) => t.app === kept && (!t.appOnly || app));
  return known ? known.app : app ? "reminders" : "none";
}

export function saveTaskApp(app: TaskApp): void {
  try {
    window.localStorage.setItem(STORAGE, app);
    window.dispatchEvent(new Event(STORAGE));
  } catch {
    // Not remembered.
  }
}

export const TASK_APP_EVENT = STORAGE;
