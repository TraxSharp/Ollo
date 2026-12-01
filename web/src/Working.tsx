/**
 * Ollo's mark, moving: the three sound bars bounce like a level meter while the two note lines write and erase,
 * as if it's taking notes. Shown wherever Ollo is busy (loading, transcribing, summarizing, answering). With
 * `progress` (0–1) the note lines fill up instead. The Mac app's startup screen draws the same thing
 * (mac/Sources/Ollo/MainWindow.swift).
 */
export function Working({ size = 18, tile = false, progress, label }: { size?: number; tile?: boolean; progress?: number; label?: string }) {
  const p = progress == null ? null : Math.max(0, Math.min(1, progress));
  const first = p == null ? 34 : 34 * Math.min(1, p * 2);
  const second = p == null ? 24 : 24 * Math.max(0, Math.min(1, p * 2 - 1));
  return (
    <svg
      className={`working${tile ? " tile" : ""}`}
      viewBox="0 0 100 100"
      width={size}
      height={size}
      role={label ? "img" : undefined}
      aria-label={label}
      aria-hidden={label ? undefined : true}
    >
      {tile && <rect width="100" height="100" rx="22" className="working-tile" />}
      <g transform={tile ? "translate(14 14) scale(0.72)" : undefined}>
        <rect className="eq" style={{ animationDelay: "-0.5s" }} x="6" y="33" width="11" height="34" rx="5.5" />
        <rect className="eq" style={{ animationDelay: "-0.2s" }} x="23" y="18" width="11" height="64" rx="5.5" />
        <rect className="eq" style={{ animationDelay: "-0.8s" }} x="40" y="27" width="11" height="46" rx="5.5" />
        <rect className="faint" x="60" y="34" width="34" height="11" rx="5.5" />
        <rect className="faint" x="60" y="55" width="24" height="11" rx="5.5" />
        <rect className={p == null ? "write" : "fill"} x="60" y="34" width={first} height="11" rx="5.5" />
        <rect className={p == null ? "write" : "fill"} style={{ animationDelay: "0.3s" }} x="60" y="55" width={second} height="11" rx="5.5" />
      </g>
    </svg>
  );
}

/** A line of text with the moving mark before it: "Transcribing…", "Reading your meetings…". */
export function WorkingLine({ children, className = "muted" }: { children: React.ReactNode; className?: string }) {
  return (
    <p className={`working-line ${className}`}>
      <Working />
      <span>{children}</span>
    </p>
  );
}
