export type EditorShortcut =
  | { action: "save" | "undo" | "redo" | "duplicate" | "delete" | "select-all" | "escape" | "group" | "ungroup" | "zoom-in" | "zoom-out" }
  | { action: "nudge" | "pan"; dx: number; dy: number };

export interface ShortcutInput {
  key: string;
  ctrlKey?: boolean;
  metaKey?: boolean;
  shiftKey?: boolean;
  altKey?: boolean;
}

export function editorShortcut(input: ShortcutInput, selectionCount: number): EditorShortcut | null {
  const key = input.key.toLowerCase();
  const command = Boolean(input.ctrlKey || input.metaKey);
  if (command && !input.altKey) {
    if (key === "s") return { action: "save" };
    if (key === "z") return { action: input.shiftKey ? "redo" : "undo" };
    if (key === "y") return { action: "redo" };
    if (key === "d" && !input.shiftKey) return { action: "duplicate" };
    if (key === "a" && !input.shiftKey) return { action: "select-all" };
    if (key === "g") return { action: input.shiftKey ? "ungroup" : "group" };
  }
  if (command || input.altKey) return null;
  if (key === "escape") return { action: "escape" };
  if (key === "delete" || key === "backspace") return selectionCount ? { action: "delete" } : null;
  if (key === "+" || key === "=") return { action: "zoom-in" };
  if (key === "-") return { action: "zoom-out" };
  const step = input.shiftKey ? 10 : 1;
  if (key === "arrowleft") return selectionCount ? { action: "nudge", dx: -step, dy: 0 } : { action: "pan", dx: 50, dy: 0 };
  if (key === "arrowright") return selectionCount ? { action: "nudge", dx: step, dy: 0 } : { action: "pan", dx: -50, dy: 0 };
  if (key === "arrowup") return selectionCount ? { action: "nudge", dx: 0, dy: -step } : { action: "pan", dx: 0, dy: 50 };
  if (key === "arrowdown") return selectionCount ? { action: "nudge", dx: 0, dy: step } : { action: "pan", dx: 0, dy: -50 };
  return null;
}

export function isEditableShortcutTarget(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  return target.isContentEditable || target.matches("input, textarea, select, [role='textbox']");
}
