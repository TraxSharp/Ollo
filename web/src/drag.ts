// Dragging a meeting (a timeline stop or a notes card) onto a project in the sidebar files it there.
import type { DragEvent } from "react";

const TYPE = "application/x-meeting";

export function draggable(sha256: string) {
  return {
    draggable: true,
    onDragStart: (e: DragEvent) => {
      e.dataTransfer.setData(TYPE, sha256);
      e.dataTransfer.setData("text/plain", sha256);
      e.dataTransfer.effectAllowed = "move";
      document.body.classList.add("dragging-meeting");
    },
    onDragEnd: () => document.body.classList.remove("dragging-meeting"),
  };
}

/** Handlers for a drop target; `over` toggles its highlight. */
export function dropTarget(onMeeting: (sha256: string) => void, over: (on: boolean) => void) {
  const carries = (e: DragEvent) => e.dataTransfer.types.includes(TYPE);
  return {
    onDragOver: (e: DragEvent) => {
      if (!carries(e)) return;
      e.preventDefault();
      e.dataTransfer.dropEffect = "move";
      over(true);
    },
    onDragLeave: () => over(false),
    onDrop: (e: DragEvent) => {
      over(false);
      document.body.classList.remove("dragging-meeting");
      const sha = e.dataTransfer.getData(TYPE);
      if (sha) {
        e.preventDefault();
        onMeeting(sha);
      }
    },
  };
}
