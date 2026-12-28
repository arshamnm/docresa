import assert from "node:assert/strict";
import test from "node:test";
import { deleteElements, duplicateSiblings, findElement, groupElementsInTree, moveLayerRelative, reorderLayer, ungroupElementInTree, updateElementInTree } from "./layer-tree.ts";

const rect = (id, transform = [1, 0, 0, 1, 0, 0], extra = {}) => ({
  kind: "rectangle", id, name: id, visible: true, locked: false, opacity: 1,
  width: 20, height: 10, transform, fill: "#123456", stroke: null, strokeWidth: 0, cornerRadius: 0, ...extra,
});
const group = (id, children, transform = [1, 0, 0, 1, 0, 0], extra = {}) => ({
  kind: "group", id, name: id, visible: true, locked: false, opacity: 1,
  width: 100, height: 100, transform, children, ...extra,
});

test("tree lookup, update, deletion and reorder reach nested layers", () => {
  const tree = [group("g", [rect("a"), rect("b")]), rect("c")];
  assert.equal(findElement(tree, "b")?.name, "b");
  const renamed = updateElementInTree(tree, "b", item => ({ ...item, name: "Renamed" }));
  assert.equal(findElement(renamed, "b")?.name, "Renamed");
  assert.deepEqual(reorderLayer(renamed, "a", 1)[0].children.map(item => item.id), ["b", "a"]);
  assert.deepEqual(deleteElements(renamed, new Set(["b"]))[0].children.map(item => item.id), ["a"]);
});

test("drag ordering moves siblings relative to the target without changing their group", () => {
  const tree = [group("g", [rect("a"), rect("b"), rect("c")]), rect("outside")];
  const moved = moveLayerRelative(tree, "a", "c", "after");
  assert.deepEqual(moved[0].children.map(item => item.id), ["b", "c", "a"]);
  assert.deepEqual(moveLayerRelative(moved, "a", "b", "before")[0].children.map(item => item.id), ["a", "b", "c"]);
  assert.equal(moveLayerRelative(tree, "a", "outside", "before"), null);
  assert.equal(moveLayerRelative(tree, "g", "a", "after"), null);
  assert.deepEqual(tree[0].children.map(item => item.id), ["a", "b", "c"]);
});

test("group inserts at highest selected paint position and preserves world matrices", () => {
  const a = rect("a", [1, 0.2, 0, 1, 10, 20]);
  const between = rect("between", [1, 0, 0, 1, 4, 5]);
  const b = rect("b", [0, 1, -1, 0, 50, 60]);
  const result = groupElementsInTree([a, between, b], new Set(["a", "b"]), "g");
  assert.equal(result.ok, true);
  assert.deepEqual(result.value.elements.map(item => item.id), ["between", "g"]);
  const grouped = result.value.elements[1];
  assert.deepEqual(grouped.children.map(item => item.id), ["a", "b"]);
  for (const child of grouped.children) {
    const world = child.transform.map((value, index) => index < 4 ? value : value + grouped.transform[index]);
    assert.deepEqual(world, child.id === "a" ? a.transform : b.transform);
  }
});

test("nested grouping edits only the common sibling list", () => {
  const tree = [group("outer", [rect("a"), rect("b"), rect("c")]), rect("outside")];
  const result = groupElementsInTree(tree, new Set(["a", "c"]), "inner");
  assert.equal(result.ok, true);
  assert.deepEqual(result.value.elements.map(item => item.id), ["outer", "outside"]);
  assert.deepEqual(result.value.elements[0].children.map(item => item.id), ["b", "inner"]);
});

test("ungroup restores world matrices and carries hidden and locked inheritance", () => {
  const child = rect("a", [1, 0, 0, 1, 3, 4]);
  const tree = [group("g", [child], [1, 0, 0, 1, 30, 40], { visible: false, locked: true })];
  const result = ungroupElementInTree(tree, "g");
  assert.equal(result.ok, true);
  assert.deepEqual(result.value[0].transform, [1, 0, 0, 1, 33, 44]);
  assert.equal(result.value[0].visible, false);
  assert.equal(result.value[0].locked, true);
});

test("ungroup refuses opacity loss", () => {
  const result = ungroupElementInTree([group("g", [rect("a")], undefined, { opacity: 0.5 })], "g");
  assert.deepEqual(result, { ok: false, reason: "reset_group_opacity_before_ungroup" });
});

test("duplicate regenerates nested element IDs, retains references and offsets the root", () => {
  const image = { kind: "image", id: "img", name: "image", visible: true, locked: false, opacity: 1, width: 10, height: 10, transform: [1, 0, 0, 1, 1, 2], assetId: "asset-kept", fit: "contain" };
  const source = group("g", [image], [1, 0, 0, 1, 20, 30]);
  const ids = ["g2", "img2"];
  const result = duplicateSiblings([source], new Set(["g"]), () => ids.shift());
  assert.equal(result.ok, true);
  const copy = result.value.elements[1];
  assert.equal(copy.id, "g2");
  assert.equal(copy.children[0].id, "img2");
  assert.equal(copy.children[0].assetId, "asset-kept");
  assert.deepEqual(copy.transform, [1, 0, 0, 1, 30, 40]);
});
