import { applyPatches, enablePatches, produceWithPatches, type Draft, type Patch } from "immer";
import type { DocresaDocumentV1 } from "../../../../../packages/document-schema/src/generated/document-v1";

enablePatches();

export type DocumentDesign = DocresaDocumentV1;
export type SaveState = "loading" | "clean" | "dirty" | "saving" | "error" | "conflict" | "reauthentication_required";
export type EditorTool = "select" | "text" | "image" | "rectangle" | "ellipse" | "line" | "svg" | "pan";

export type EditorSession = {
  selectedElementIds: string[];
  activeTool: EditorTool;
  zoom: number;
  pan: { x: number; y: number };
  guidesVisible: boolean;
  snappingEnabled: boolean;
  focusedInput: string | null;
  hoverElementId: string | null;
  sampleValues: Record<string, string>;
  previewRowId: string | null;
};

export type EditorRemoteState = {
  saveState: SaveState;
  revisionId: string | null;
  eTag: string | null;
  savedAt: string | null;
  error: string | null;
};

export type EditorTransaction = {
  forward: Patch[];
  inverse: Patch[];
  bytes: number;
};

export type TransactionHistory = {
  undo: EditorTransaction[];
  redo: EditorTransaction[];
  bytes: number;
};

export type EditorState = {
  document: DocumentDesign;
  session: EditorSession;
  remote: EditorRemoteState;
  history: TransactionHistory;
};

export const MAX_HISTORY_TRANSACTIONS = 100;
export const MAX_HISTORY_BYTES = 32 * 1024 * 1024;

export function createEditorState(
  document: DocumentDesign,
  remote: Partial<EditorRemoteState> = {},
): EditorState {
  return {
    document,
    session: {
      selectedElementIds: [],
      activeTool: "select",
      zoom: 1,
      pan: { x: 0, y: 0 },
      guidesVisible: true,
      snappingEnabled: true,
      focusedInput: null,
      hoverElementId: null,
      sampleValues: {},
      previewRowId: null,
    },
    remote: {
      saveState: "clean",
      revisionId: null,
      eTag: null,
      savedAt: null,
      error: null,
      ...remote,
    },
    history: { undo: [], redo: [], bytes: 0 },
  };
}

function patchBytes(patches: Patch[]): number {
  return new TextEncoder().encode(JSON.stringify(patches)).byteLength;
}

export function transactDocument(
  state: EditorState,
  recipe: (document: Draft<DocumentDesign>) => void,
): EditorState {
  const [document, forward, inverse] = produceWithPatches(state.document, recipe);
  if (forward.length === 0) return state;

  const bytes = patchBytes(forward) + patchBytes(inverse);
  if (bytes > MAX_HISTORY_BYTES) return state;

  const undo = [...state.history.undo, { forward, inverse, bytes }];
  let retainedBytes = state.history.bytes + bytes;
  while (undo.length > MAX_HISTORY_TRANSACTIONS || retainedBytes > MAX_HISTORY_BYTES) {
    retainedBytes -= undo.shift()!.bytes;
  }

  return {
    ...state,
    document,
    history: { undo, redo: [], bytes: retainedBytes },
    remote: { ...state.remote, saveState: "dirty", error: null },
  };
}

export function undoTransaction(state: EditorState): EditorState {
  const transaction = state.history.undo.at(-1);
  if (!transaction) return state;
  return {
    ...state,
    document: applyPatches(state.document, transaction.inverse),
    history: {
      undo: state.history.undo.slice(0, -1),
      redo: [...state.history.redo, transaction],
      bytes: state.history.bytes - transaction.bytes,
    },
    remote: { ...state.remote, saveState: "dirty", error: null },
  };
}

export function redoTransaction(state: EditorState): EditorState {
  const transaction = state.history.redo.at(-1);
  if (!transaction) return state;
  const undo = [...state.history.undo, transaction];
  let bytes = state.history.bytes + transaction.bytes;
  while (undo.length > MAX_HISTORY_TRANSACTIONS || bytes > MAX_HISTORY_BYTES) {
    bytes -= undo.shift()!.bytes;
  }
  return {
    ...state,
    document: applyPatches(state.document, transaction.forward),
    history: {
      undo,
      redo: state.history.redo.slice(0, -1),
      bytes,
    },
    remote: { ...state.remote, saveState: "dirty", error: null },
  };
}

export function updateEditorSession(
  state: EditorState,
  update: (session: EditorSession) => EditorSession,
): EditorState {
  const session = update(state.session);
  return session === state.session ? state : { ...state, session };
}

export function updateRemoteState(
  state: EditorState,
  remote: Partial<EditorRemoteState>,
): EditorState {
  return { ...state, remote: { ...state.remote, ...remote } };
}

export function reopenEditorState(
  document: DocumentDesign,
  remote: Partial<EditorRemoteState> = {},
): EditorState {
  return createEditorState(document, remote);
}
