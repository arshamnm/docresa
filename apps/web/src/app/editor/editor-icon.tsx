import type { ButtonHTMLAttributes } from "react";
import styles from "./editor.module.css";

const paths = {
  save: "M4 3h13l4 4v14H3V3h1zM7 3v7h10V3M7 21v-8h10v8",
  select: "m5 3 14 10-7 1-3 7z",
  pan: "M8 12V6a2 2 0 0 1 4 0v5-2a2 2 0 0 1 4 0v2a2 2 0 0 1 4 0v4c0 4-3 6-7 6h-1c-3 0-5-2-7-5l-2-3a2 2 0 0 1 3-2l2 2",
  text: "M4 6V4h16v2M12 4v16m-4 0h8",
  textAdd: "M3 6V4h13v2M9.5 4v16m-4 0h8M19 12v8m-4-4h8",
  rectangle: "M4 5h16v14H4z",
  triangle: "M12 3 22 20H2z",
  ellipse: "M21 12a9 7 0 1 1-18 0 9 7 0 0 1 18 0z",
  line: "M5 19 19 5",
  spline: "M3 18C8 18 7 6 13 6s4 11 8 8M2 17h2v2H2zM20 13h2v2h-2z",
  group: "M3 3h18v18H3zM7 7h6v6H7zM11 11h6v6h-6z",
  image: "M3 4h18v16H3zM3 16l5-5 4 4 3-3 6 6M15 8h.01",
  minus: "M5 12h14",
  plus: "M5 12h14M12 5v14",
  fit: "M9 3H3v6m12-6h6v6m0 6v6h-6m-6 0H3v-6",
  help: "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20zM9 9a3 3 0 1 1 5 2c-2 1-2 2-2 4m0 3h.01",
  undo: "M9 7 4 12l5 5M4 12h10a6 6 0 0 1 6 6",
  redo: "m15 7 5 5-5 5m5-5H10a6 6 0 0 0-6 6",
  edit: "m4 20 4-1L20 7l-3-3L5 16zM14 7l3 3",
  check: "m4 12 5 5L20 6",
  close: "M6 6l12 12M18 6 6 18",
  trash: "M3 6h18M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7m4-7v7",
  copy: "M8 8h12v13H8zM4 16V3h12v2",
  ungroup: "M3 3h7v7H3zM14 14h7v7h-7zM14 10l6-6m-5 0h5v5M10 14l-6 6m0-5v5h5",
  eye: "M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12zM15 12a3 3 0 1 1-6 0 3 3 0 0 1 6 0z",
  hidden: "M3 3l18 18M10 5a12 12 0 0 1 2 0c6 0 10 7 10 7a17 17 0 0 1-3 4M6 7a19 19 0 0 0-4 5s4 7 10 7a12 12 0 0 0 4-1",
  lock: "M6 10h12v11H6zM8 10V7a4 4 0 0 1 8 0v3",
  unlock: "M6 10h12v11H6zM8 10V7a4 4 0 0 1 7-3",
  up: "m6 15 6-6 6 6",
  down: "m6 9 6 6 6-6",
  chevron: "m9 6 6 6-6 6",
  guideX: "M4 3h16v18H4zM12 3v18",
  guideY: "M4 3h16v18H4zM4 12h16",
  magnet: "M4 4v9a8 8 0 0 0 16 0V4h-5v9a3 3 0 0 1-6 0V4zM4 9h5m6 0h5",
  left: "M4 3v18M8 7h12v4H8zM8 14h8v4H8z",
  centerX: "M12 2v20M4 7h16v4H4zM7 14h10v4H7z",
  right: "M20 3v18M4 7h12v4H4zM8 14h8v4H8z",
  top: "M3 4h18M7 8v12h4V8zM14 8v8h4V8z",
  centerY: "M2 12h20M7 4v16h4V4zM14 7v10h4V7z",
  bottom: "M3 20h18M7 4v12h4V4zM14 8v8h4V8z",
  distributeX: "M3 4v16m18-16v16M7 7h3v10H7zM14 7h3v10h-3z",
  distributeY: "M4 3h16M4 21h16M7 7h10v3H7zM7 14h10v3H7z",
  link: "M10 13a4 4 0 0 0 6 0l3-3a4 4 0 0 0-6-6l-2 2m3 5a4 4 0 0 0-6 0l-3 3a4 4 0 0 0 6 6l2-2",
  unlink: "M3 3l18 18M9 9l-4 4a4 4 0 0 0 6 6l2-2m-2-10 2-3a4 4 0 0 1 6 6l-3 3",
} as const;

export type EditorIconName = keyof typeof paths;

export function EditorIcon({ name }: { name: EditorIconName }) {
  return <svg className={styles.icon} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={paths[name]} /></svg>;
}

export function IconButton({ icon, label, className = "", ...props }: ButtonHTMLAttributes<HTMLButtonElement> & { icon: EditorIconName; label: string }) {
  return <button type="button" className={`${styles.iconButton} ${className}`} aria-label={label} title={label} {...props}><EditorIcon name={icon} /></button>;
}
