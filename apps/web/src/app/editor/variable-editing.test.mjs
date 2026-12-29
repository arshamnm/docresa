import assert from "node:assert/strict";
import test from "node:test";
import { insertVariableAt, nextVariableKey, replaceVariableTokens, resolveDefaultPreview, resolveVariablePreview, textLayerName, validateVariableKey } from "./variable-editing.ts";

const variable = (id, key = id, defaultValue = null) => ({ id, key, label: key, required: false, defaultValue });

test("document preview uses defaults and falls back to keys for empty values", () => {
  assert.deepEqual(resolveDefaultPreview([
    variable("a", "name", "آوا"), variable("b", "city", ""), variable("c", "code", null), variable("d", "date", "  "),
  ]), { a: "آوا", b: "city", c: "code", d: "date" });
});

test("variable keys use the specified syntax and case-insensitive uniqueness with Farsi messages", () => {
  const variables = [variable("id-one", "first")];
  assert.match(validateVariableKey("bad-key", variables), /حروف انگلیسی/);
  assert.match(validateVariableKey("FIRST", variables), /همین سند/);
  assert.equal(validateVariableKey("Second_2", variables), null);
  assert.equal(validateVariableKey("first", variables, "id-one"), null);
});

test("auto key suggestion skips existing field numbers", () => {
  assert.equal(nextVariableKey([variable("a", "field_1"), variable("b", "field_3")]), "field_2");
});

test("insertion splits literal segments and replaces a selected token atomically", () => {
  const source = [{ kind: "literal", text: "سلام، " }, { kind: "variable", variableId: "old" }, { kind: "literal", text: "!" }];
  const first = insertVariableAt(source, 2, 2, "new");
  assert.deepEqual(first.segments, [{ kind: "literal", text: "سل" }, { kind: "variable", variableId: "new" }, { kind: "literal", text: "ام، " }, { kind: "variable", variableId: "old" }, { kind: "literal", text: "!" }]);
  const tokenStart = "سلام، ".length;
  const replaced = insertVariableAt(source, tokenStart + 2, tokenStart + 3, "new");
  assert.deepEqual(replaced.segments, [{ kind: "literal", text: "سلام، " }, { kind: "variable", variableId: "new" }, { kind: "literal", text: "!" }]);
});

test("deleting an in-use variable substitutes its default and preview values stay session-only", () => {
  const segments = [{ kind: "variable", variableId: "name" }, { kind: "literal", text: " / " }, { kind: "variable", variableId: "name" }];
  assert.deepEqual(replaceVariableTokens(segments, "name", "دوست"), [{ kind: "literal", text: "دوست" }, { kind: "literal", text: " / " }, { kind: "literal", text: "دوست" }]);
  assert.deepEqual(resolveVariablePreview([variable("name", "name", "پیش‌فرض")], { name: "نمونه" }, true), { name: "نمونه" });
  assert.deepEqual(resolveVariablePreview([variable("name")], {}, false), { name: "‹name›" });
});

test("editor samples fall back to readable labels and text layers use their content", () => {
  const field = { ...variable("id", "field_1"), label: "نام گیرنده" };
  assert.deepEqual(resolveVariablePreview([field], {}, true), { id: "‹نام گیرنده›" });
  assert.deepEqual(resolveVariablePreview([field], { id: "سارا" }, true), { id: "سارا" });
  assert.equal(textLayerName([{ kind: "literal", text: "گواهی حضور " }, { kind: "variable", variableId: "id" }], [field]), "گواهی حضور نام گیرنده");
});
