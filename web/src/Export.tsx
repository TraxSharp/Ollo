// Taking a meeting out of Ollo, each on a press: export it as a file, draft a follow-up email, send its action items
// to a task app. Nothing is sent anywhere by itself: files go to Downloads, the email opens in your mail app (or the
// Mac's share picker) for you to send, and a task app shows the task before it's added.
import { useEffect, useRef, useState } from "react";
import { summary as readSummary, transcript as readTranscript, type SummaryResult, type TranscriptResult } from "./trax/index.g";
import { withoutDismissed } from "./Review";
import { hasTranscript, speakerName, title, type Meeting } from "./format";
import { copyText, meetingNote, meetingWhen, turnsOf } from "./copy";
import { noteMarkdown } from "./richText";
import { DOCX_TYPE, docxBytes } from "./docx";
import { toSrt, toText, toVtt } from "./transcriptFiles";
import { followUpBody, followUpSubject, mailtoFor } from "./followUp";
import { inApp } from "./key";
import { addReminders, printPage, remindersText, share } from "./appBridge";
import { meetingLink, readTaskApp, saveTaskApp, takesSeveral, TASK_APP_EVENT, TASK_APPS, taskNotes, taskUrl, type Task, type TaskApp } from "./taskApps";

/** Saves bytes or text as a file through a Blob link: the browser's Downloads, or the Mac app's ~/Downloads. */
export function download(name: string, type: string, data: BlobPart): void {
  const url = URL.createObjectURL(new Blob([data], { type }));
  const a = document.createElement("a");
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 60_000);
}

/** Opens a mailto:, things:, omnifocus: or todoist: link: the browser hands it to the app, and so does the Mac app. */
export function openLink(url: string): void {
  const a = document.createElement("a");
  a.href = url;
  a.rel = "noreferrer";
  document.body.appendChild(a);
  a.click();
  a.remove();
}

/** A file name from the meeting's title and date: "2026-03-04 Weekly sync.docx". */
export function fileName(m: Meeting, ext: string): string {
  const d = new Date(m.recordedAt ?? m.announcedAt);
  const p = (n: number) => String(n).padStart(2, "0");
  const safe = title(m).replace(/[\\/:*?"<>|\u0000-\u001F]+/g, " ").replace(/\s+/g, " ").trim().slice(0, 80) || "Meeting";
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${safe}.${ext}`;
}

/** The meeting's summary as you left it (without what you dismissed), or null before there is one. */
async function summaryOf(m: Meeting): Promise<SummaryResult | null> {
  if (m.state !== "Summarized") return null;
  const s = await readSummary({ sha256: m.sha256 });
  return s?.ready ? withoutDismissed(s) : null;
}

async function transcriptOf(m: Meeting): Promise<TranscriptResult | null> {
  return hasTranscript(m.state) ? readTranscript({ sha256: m.sha256 }) : null;
}

type Format = "md" | "docx" | "txt" | "srt" | "vtt" | "pdf";

const FORMATS: [Format, string][] = [
  ["md", "Markdown (.md)"],
  ["docx", "Word (.docx)"],
  ["txt", "Transcript (.txt)"],
  ["srt", "Subtitles (.srt)"],
  ["vtt", "Subtitles (.vtt)"],
  ["pdf", "PDF (print)…"],
];

async function exportAs(m: Meeting, format: Format): Promise<string> {
  if (format === "pdf") {
    printPage(title(m));
    return "For a PDF, choose Save as PDF in the print dialog";
  }
  const transcript = await transcriptOf(m);
  if (format === "txt" || format === "srt" || format === "vtt") {
    if (!transcript?.lines.length) return "This meeting has no transcript yet.";
    if (format === "txt") download(fileName(m, "txt"), "text/plain;charset=utf-8", toText(title(m), meetingWhen(m), turnsOf(m, transcript)));
    else {
      const cues = transcript.lines.map((l) => ({ start: l.start, end: l.end, speaker: speakerName(m, l.speaker), text: l.text }));
      if (format === "srt") download(fileName(m, "srt"), "application/x-subrip;charset=utf-8", toSrt(cues));
      else download(fileName(m, "vtt"), "text/vtt;charset=utf-8", toVtt(cues));
    }
    return `Saved ${fileName(m, format)} to Downloads`;
  }
  const note = meetingNote(m, await summaryOf(m), transcript);
  if (format === "md") download(fileName(m, "md"), "text/markdown;charset=utf-8", noteMarkdown(note));
  else download(fileName(m, "docx"), DOCX_TYPE, docxBytes(title(m), note));
  return `Saved ${fileName(m, format)} to Downloads`;
}

/** The meeting panel's Export menu. */
export function ExportMenu({ meeting, onStatus }: { meeting: Meeting; onStatus: (text: string) => void }) {
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const box = useRef<HTMLSpanElement>(null);
  useEffect(() => {
    if (!open) return;
    const away = (e: MouseEvent) => !box.current?.contains(e.target as Node) && setOpen(false);
    document.addEventListener("mousedown", away);
    return () => document.removeEventListener("mousedown", away);
  }, [open]);
  const run = async (f: Format) => {
    setOpen(false);
    setBusy(true);
    try {
      onStatus(await exportAs(meeting, f));
    } catch (e) {
      onStatus(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };
  return (
    <span className="menu-anchor" ref={box}>
      <button disabled={busy} aria-haspopup="menu" aria-expanded={open} onClick={() => setOpen((o) => !o)}>
        Export ▾
      </button>
      {open && (
        <span className="menu" role="menu" onKeyDown={(e) => e.key === "Escape" && (e.stopPropagation(), setOpen(false))}>
          {FORMATS.map(([f, label]) => (
            <button key={f} role="menuitem" disabled={f !== "md" && f !== "docx" && f !== "pdf" && !hasTranscript(meeting.state)} onClick={() => void run(f)}>
              {label}
            </button>
          ))}
        </span>
      )}
    </span>
  );
}

/** Drafts a follow-up email from the summary: your mail app in a browser, the share picker in the Mac app. */
export function FollowUpButton({ meeting, onStatus }: { meeting: Meeting; onStatus: (text: string) => void }) {
  const [busy, setBusy] = useState(false);
  if (meeting.state !== "Summarized") return null;
  const draft = async () => {
    setBusy(true);
    try {
      const s = await summaryOf(meeting);
      if (!s) return onStatus("The summary isn't ready yet.");
      const done = new Set(meeting.done.map((d) => d.toLowerCase()));
      const subject = followUpSubject(title(meeting));
      const body = followUpBody({
        title: title(meeting),
        gist: s.gist ?? "",
        decisions: s.decisions,
        actions: s.actionItems.map((a) => ({ owner: speakerName(meeting, a.owner), task: a.task, done: done.has(a.task.toLowerCase()) })),
        questions: s.questions,
      });
      if (share(subject, body)) return onStatus("Pick where to send it, then read it over before sending");
      const mail = mailtoFor(subject, body);
      if (!mail.bodyFits) {
        const copied = await copyText(body);
        openLink(mail.url);
        return onStatus(copied ? "The notes are too long for a mail link: the body is on the clipboard, paste it into the email" : "The notes are too long for a mail link, and the browser didn't allow copying them");
      }
      openLink(mail.url);
      onStatus("Opened in your mail app: read it over before sending");
    } catch (e) {
      onStatus(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };
  return (
    <button disabled={busy} onClick={() => void draft()} title={inApp() ? "Share the notes through Mail, Messages, Notes…" : "Open a draft in your mail app"}>
      Draft email
    </button>
  );
}

/** The task app chosen in Settings, kept in step across the page. */
export function useTaskApp(): [TaskApp, (app: TaskApp) => void] {
  const [app, setApp] = useState<TaskApp>(() => readTaskApp(inApp()));
  useEffect(() => {
    const reread = () => setApp(readTaskApp(inApp()));
    window.addEventListener(TASK_APP_EVENT, reread);
    return () => window.removeEventListener(TASK_APP_EVENT, reread);
  }, []);
  return [
    app,
    (next) => {
      setApp(next);
      saveTaskApp(next);
    },
  ];
}

export function taskAppName(app: TaskApp): string {
  return TASK_APPS.find((t) => t.app === app)?.name ?? app;
}

/** The picker for Settings (and, in the Mac app, the Action items view, since its Settings is a window of its own). */
export function TaskAppPicker() {
  const [app, setApp] = useTaskApp();
  return (
    <label className="task-app-picker">
      <span>Send action items to</span>{" "}
      <select value={app} onChange={(e) => setApp(e.target.value as TaskApp)}>
        {TASK_APPS.filter((t) => !t.appOnly || inApp()).map((t) => (
          <option key={t.app} value={t.app}>
            {t.name}
          </option>
        ))}
      </select>
    </label>
  );
}

/** An action item with what it needs to be sent: the meeting it's from, its owner by name. */
export function taskOf(m: Meeting, owner: string, task: string): Task {
  return { title: task, owner: speakerName(m, owner), meeting: `${title(m)}, ${meetingWhen(m)}`, link: meetingLink(window.location.origin, m.sha256) };
}

/** Adds tasks to Apple Reminders within what the Mac app accepts (mac/Sources/Ollo/PageBridge.swift): a title that
 *  isn't blank, at most 1,000 characters of title and 10,000 of notes, and 100 items to a request. */
async function sendToReminders(tasks: Task[]): Promise<string> {
  const items = tasks
    .map((t) => ({ title: t.title.trim().slice(0, 1000), notes: taskNotes(t).slice(0, 10_000) }))
    .filter((r) => r.title.length > 0);
  if (items.length === 0) return "Nothing open to send.";
  let added = 0;
  for (let i = 0; i < items.length; i += 100) {
    const r = await addReminders(items.slice(i, i + 100));
    if ("error" in r) return remindersText(added ? { error: `${r.error} (${added} added before that)` } : r);
    added += r.added;
  }
  return remindersText({ added });
}

/** Sends tasks to the chosen app, and says what happened. */
export async function sendTasks(app: TaskApp, tasks: Task[]): Promise<string> {
  if (tasks.length === 0) return "Nothing open to send.";
  if (app === "reminders") return sendToReminders(tasks);
  const url = taskUrl(app, tasks);
  if (!url) return `${taskAppName(app)} takes one task at a time: send them one by one.`;
  openLink(url);
  return `Opened ${taskAppName(app)}: check the ${tasks.length === 1 ? "task" : "tasks"} there`;
}

/** A button that sends one task, or several, to the chosen app; nothing when none is chosen. */
export function SendTasks({
  tasks,
  label,
  onStatus,
  className = "link small",
}: {
  tasks: () => Task[];
  label?: (app: string) => string;
  onStatus: (text: string) => void;
  className?: string;
}) {
  const [app] = useTaskApp();
  const [busy, setBusy] = useState(false);
  if (app === "none" || (app === "reminders" && !inApp())) return null;
  // Todoist's Quick Add takes one task: its items are sent one by one.
  if (!takesSeveral(app) && tasks().length > 1) return null;
  const name = taskAppName(app);
  return (
    <button
      className={className}
      disabled={busy}
      title={`Send to ${name}`}
      onClick={() => {
        setBusy(true);
        void sendTasks(app, tasks())
          .then(onStatus, (e: unknown) => onStatus(e instanceof Error ? e.message : String(e)))
          .finally(() => setBusy(false));
      }}
    >
      {label ? label(name) : `→ ${name}`}
    </button>
  );
}
