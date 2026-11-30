import { useCallback, useEffect, useState } from "react";

const KEY = "ollo.panelWidth";
const DEFAULT = 460;
const MIN = 340;

/** The meeting panel's width: dragged from its left edge, remembered in this browser, double-click to reset. */
export function usePanelWidth(): [number, (px: number) => void] {
  const [width, setWidth] = useState(() => {
    try {
      const saved = Number(window.localStorage.getItem(KEY));
      return Number.isFinite(saved) && saved >= MIN ? saved : DEFAULT;
    } catch {
      return DEFAULT;
    }
  });
  const set = useCallback((px: number) => {
    // Leaves the sidebar and at least 320px of timeline.
    const max = Math.max(MIN, window.innerWidth - 250 - 320);
    const next = Math.round(Math.min(max, Math.max(MIN, px)));
    setWidth(next);
    try {
      window.localStorage.setItem(KEY, String(next));
    } catch {
      // Not remembered; it holds for this visit.
    }
  }, []);
  return [width, set];
}

export function PanelResizer({ onResize }: { onResize: (px: number) => void }) {
  const [dragging, setDragging] = useState(false);

  useEffect(() => {
    if (!dragging) return;
    const move = (e: PointerEvent) => onResize(window.innerWidth - e.clientX);
    const up = () => setDragging(false);
    window.addEventListener("pointermove", move);
    window.addEventListener("pointerup", up);
    document.body.classList.add("resizing");
    return () => {
      window.removeEventListener("pointermove", move);
      window.removeEventListener("pointerup", up);
      document.body.classList.remove("resizing");
    };
  }, [dragging, onResize]);

  return (
    <div
      className={`panel-resizer${dragging ? " on" : ""}`}
      role="separator"
      aria-orientation="vertical"
      aria-label="Resize the meeting panel (double-click to reset)"
      tabIndex={0}
      onPointerDown={(e) => {
        e.preventDefault();
        setDragging(true);
      }}
      onDoubleClick={() => onResize(DEFAULT)}
      onKeyDown={(e) => {
        const panel = (e.currentTarget.parentElement?.getBoundingClientRect().width ?? DEFAULT);
        if (e.key === "ArrowLeft") onResize(panel + 40);
        if (e.key === "ArrowRight") onResize(panel - 40);
      }}
    />
  );
}

const SIDEBAR_KEY = "ollo.sidebarWidth";
export const SIDEBAR_DEFAULT = 250;
const SIDEBAR_MIN = 200;
const SIDEBAR_MAX = 440;

/** The sidebar's width: dragged from its right edge, remembered in this browser, double-click to reset. */
export function useSidebarWidth(): [number, (px: number) => void] {
  const [width, setWidth] = useState(() => {
    try {
      const saved = Number(window.localStorage.getItem(SIDEBAR_KEY));
      return Number.isFinite(saved) && saved >= SIDEBAR_MIN && saved <= SIDEBAR_MAX ? saved : SIDEBAR_DEFAULT;
    } catch {
      return SIDEBAR_DEFAULT;
    }
  });
  const set = useCallback((px: number) => {
    const next = Math.round(Math.min(SIDEBAR_MAX, Math.max(SIDEBAR_MIN, px)));
    setWidth(next);
    try {
      window.localStorage.setItem(SIDEBAR_KEY, String(next));
    } catch {
      // Not remembered; it holds for this visit.
    }
  }, []);
  return [width, set];
}

/** The sidebar's right edge, fixed to the window so it stays put while the sidebar scrolls. */
export function SidebarResizer({ width, onResize }: { width: number; onResize: (px: number) => void }) {
  const [dragging, setDragging] = useState(false);

  useEffect(() => {
    if (!dragging) return;
    const move = (e: PointerEvent) => onResize(e.clientX);
    const up = () => setDragging(false);
    window.addEventListener("pointermove", move);
    window.addEventListener("pointerup", up);
    document.body.classList.add("resizing");
    return () => {
      window.removeEventListener("pointermove", move);
      window.removeEventListener("pointerup", up);
      document.body.classList.remove("resizing");
    };
  }, [dragging, onResize]);

  return (
    <div
      className={`panel-resizer sidebar-resizer${dragging ? " on" : ""}`}
      role="separator"
      aria-orientation="vertical"
      aria-label="Resize the sidebar (double-click to reset)"
      tabIndex={0}
      onPointerDown={(e) => {
        e.preventDefault();
        setDragging(true);
      }}
      onDoubleClick={() => onResize(SIDEBAR_DEFAULT)}
      onKeyDown={(e) => {
        if (e.key === "ArrowLeft") onResize(width - 20);
        if (e.key === "ArrowRight") onResize(width + 20);
      }}
    />
  );
}
