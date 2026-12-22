import assert from "node:assert/strict";
import test from "node:test";
import { editorShortcut } from "./editor-shortcuts.ts";

test("save, undo, redo and macOS command modifiers map to editor actions", () => {
  assert.deepEqual(editorShortcut({ key: "s", ctrlKey: true }, 0), { action: "save" });
  assert.deepEqual(editorShortcut({ key: "z", metaKey: true }, 0), { action: "undo" });
  assert.deepEqual(editorShortcut({ key: "z", metaKey: true, shiftKey: true }, 0), { action: "redo" });
  assert.deepEqual(editorShortcut({ key: "y", ctrlKey: true }, 0), { action: "redo" });
});

test("selection and layer commands require their documented modifiers", () => {
  assert.deepEqual(editorShortcut({ key: "a", ctrlKey: true }, 0), { action: "select-all" });
  assert.deepEqual(editorShortcut({ key: "d", ctrlKey: true }, 1), { action: "duplicate" });
  assert.deepEqual(editorShortcut({ key: "g", ctrlKey: true }, 2), { action: "group" });
  assert.deepEqual(editorShortcut({ key: "g", ctrlKey: true, shiftKey: true }, 1), { action: "ungroup" });
  assert.equal(editorShortcut({ key: "d", ctrlKey: true, shiftKey: true }, 1), null);
});

test("arrow keys nudge selected layers by one or ten document pixels", () => {
  assert.deepEqual(editorShortcut({ key: "ArrowLeft" }, 1), { action: "nudge", dx: -1, dy: 0 });
  assert.deepEqual(editorShortcut({ key: "ArrowDown", shiftKey: true }, 2), { action: "nudge", dx: 0, dy: 10 });
  assert.equal(editorShortcut({ key: "Backspace" }, 0), null);
  assert.deepEqual(editorShortcut({ key: "Delete" }, 1), { action: "delete" });
});

test("without a selection arrows pan and plus/minus zoom", () => {
  assert.deepEqual(editorShortcut({ key: "ArrowRight" }, 0), { action: "pan", dx: -50, dy: 0 });
  assert.deepEqual(editorShortcut({ key: "+" }, 0), { action: "zoom-in" });
  assert.deepEqual(editorShortcut({ key: "-" }, 0), { action: "zoom-out" });
  assert.deepEqual(editorShortcut({ key: "Escape" }, 1), { action: "escape" });
});

test("browser and Alt-modified shortcuts are not intercepted", () => {
  assert.equal(editorShortcut({ key: "r", ctrlKey: true }, 1), null);
  assert.equal(editorShortcut({ key: "ArrowLeft", altKey: true }, 1), null);
});
