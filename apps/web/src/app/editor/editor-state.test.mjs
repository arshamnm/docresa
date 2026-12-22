import assert from "node:assert/strict";
import test from "node:test";
import {
  createEditorState,
  redoTransaction,
  reopenEditorState,
  transactDocument,
  undoTransaction,
  updateEditorSession,
} from "./editor-state.ts";

const design = () => ({
  schemaVersion: 1,
  page: { width: 210, height: 297, unit: "mm", background: { kind: "color", color: "#ffffff" } },
  elements: [],
  variables: [],
  guides: [],
});

test("document transactions undo and redo without storing editor session state", () => {
  const initial = createEditorState(design(), { eTag: '"doc-v1"' });
  const selected = updateEditorSession(initial, session => ({ ...session, zoom: 1.5, selectedElementIds: ["shape-1"] }));
  const edited = transactDocument(selected, draft => { draft.page.background.color = "#123456"; });

  assert.equal(edited.document.page.background.color, "#123456");
  assert.equal(edited.session.zoom, 1.5);
  assert.deepEqual(edited.session.selectedElementIds, ["shape-1"]);
  assert.equal(undoTransaction(edited).document.page.background.color, "#ffffff");
  assert.equal(redoTransaction(undoTransaction(edited)).document.page.background.color, "#123456");
});

test("new document transactions after undo clear redo history", () => {
  const first = transactDocument(createEditorState(design()), draft => { draft.page.width = 220; });
  const undone = undoTransaction(first);
  const branched = transactDocument(undone, draft => { draft.page.height = 300; });

  assert.equal(branched.document.page.width, 210);
  assert.equal(branched.document.page.height, 300);
  assert.deepEqual(branched.history.redo, []);
  assert.equal(redoTransaction(branched), branched);
});

test("reopen starts a fresh session and history while save metadata does not alter history", () => {
  const edited = transactDocument(createEditorState(design()), draft => { draft.page.width = 220; });
  const saved = { ...edited, remote: { ...edited.remote, saveState: "clean", eTag: '"doc-v2"' } };
  assert.equal(saved.history.undo.length, 1);

  const reopened = reopenEditorState(saved.document, { eTag: saved.remote.eTag });
  assert.equal(reopened.history.undo.length, 0);
  assert.equal(reopened.session.zoom, 1);
  assert.equal(reopened.remote.eTag, '"doc-v2"');
});

test("history retains at most 100 transactions", () => {
  let state = createEditorState(design());
  for (let index = 0; index < 105; index += 1) {
    state = transactDocument(state, draft => { draft.page.width = 210 + index; });
  }
  assert.equal(state.history.undo.length, 100);
});
