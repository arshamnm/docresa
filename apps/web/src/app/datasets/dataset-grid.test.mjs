import test from "node:test";
import assert from "node:assert/strict";
import { parseClipboardTable, pasteRectangle } from "./dataset-grid.ts";

test("parses rectangular clipboard text while keeping quoted tabs and newlines inside cells", () => {
  const rows = parseClipboardTable('00017\t"سارا\tمحمدی"\r\n00018\t"خط اول\nخط دوم"\r\n');
  assert.deepEqual(rows, [["00017", "سارا\tمحمدی"], ["00018", "خط اول\nخط دوم"]]);
});

test("pastes a rectangle, grows only the needed dimensions and preserves existing values", () => {
  const current = { schemaVersion: 1, columns: [{ id: "a", header: "شناسه" }], rows: [["00017"]] };
  const pasted = pasteRectangle(current, 1, 0, [["00018", "لیلا"], ["00019", "مینا"]]);
  assert.ok(pasted);
  assert.equal(pasted.columns.length, 2);
  assert.deepEqual(pasted.rows, [["00017", ""], ["00018", "لیلا"], ["00019", "مینا"]]);
  assert.equal(current.rows.length, 1);
});

test("rejects an oversized rectangular paste without returning a truncated table", () => {
  const current = { schemaVersion: 1, columns: [{ id: "a", header: "شناسه" }], rows: [] };
  assert.equal(pasteRectangle(current, 499, 0, [["one"], ["two"]]), null);
  assert.deepEqual(current.rows, []);
});
