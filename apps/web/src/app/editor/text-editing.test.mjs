import assert from "node:assert/strict";
import test from "node:test";
import { expandSelectionOverTokens, parseTextProjection, projectTextSegments } from "./text-editing.ts";

const variable = id => ({ kind: "variable", variableId: id });

test("text projection preserves multiple variable segments when literals change around them", () => {
  const source = [{ kind: "literal", text: "سلام " }, variable("first"), { kind: "literal", text: "، کد " }, variable("second")];
  const projected = projectTextSegments(source);
  assert.equal(projected.value, "سلام ⟦first⟧، کد ⟦second⟧");
  assert.deepEqual(parseTextProjection("سلام دوست ⟦first⟧، کد تازه ⟦second⟧", projected.tokens), [
    { kind: "literal", text: "سلام دوست " }, variable("first"), { kind: "literal", text: "، کد تازه " }, variable("second"),
  ]);
});

test("partial selections touching a token expand to the complete atomic token", () => {
  const projected = projectTextSegments([{ kind: "literal", text: "A" }, variable("name"), { kind: "literal", text: "B" }]);
  const token = projected.tokens[0];
  assert.deepEqual(expandSelectionOverTokens(token.start + 2, token.start + 3, projected.tokens), { start: token.start, end: token.end });
  assert.deepEqual(expandSelectionOverTokens(token.start, token.start, projected.tokens), { start: token.start, end: token.start });
});

test("removing a complete token omits only that structured segment", () => {
  const projected = projectTextSegments([{ kind: "literal", text: "Before " }, variable("name"), { kind: "literal", text: " after" }]);
  assert.deepEqual(parseTextProjection("Before  after", projected.tokens), [{ kind: "literal", text: "Before  after" }]);
});
