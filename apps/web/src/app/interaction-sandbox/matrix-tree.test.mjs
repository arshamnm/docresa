import assert from "node:assert/strict";
import test from "node:test";
import { clampZoom, groupAtRoot, multiply, translate, ungroupToWorld } from "./matrix-tree.ts";

const rectangle = (id, transform, width = 20, height = 10) => ({
  kind: "rectangle", id, name: id, visible: true, locked: false, opacity: 1,
  width, height, transform, fill: "#123456", stroke: null, strokeWidth: 0, cornerRadius: 0,
});

test("matrix multiplication composes parent before local without RTL mirroring", () => {
  assert.deepEqual(multiply([1, 0, 0, 1, 10, 20], [0, 1, -1, 0, 5, 6]), [0, 1, -1, 0, 15, 26]);
});

test("translation changes world position while preserving linear matrix terms", () => {
  assert.deepEqual(translate([0, 1, -1, 0, 8, 12], 4, -3), [0, 1, -1, 0, 12, 9]);
});

test("zoom stays within the experiment's tested range", () => {
  assert.equal(clampZoom(1, 0.25), 1.25);
  assert.equal(clampZoom(1.875, 0.25), 2);
  assert.equal(clampZoom(0.625, -0.25), 0.5);
  assert.equal(clampZoom(2, 0.25), 2);
});

test("group and ungroup preserve selected world transforms with a nonzero group origin", () => {
  const original = [
    rectangle("a", [1, 0, 0, 1, 50, 20], 40, 20),
    rectangle("b", [0, 1, -1, 0, 120, 45], 30, 12),
    rectangle("outside", [1, 0, 0, 1, 300, 80]),
  ];
  const grouped = groupAtRoot(original, new Set(["a", "b"]), "g1");
  assert.equal(grouped.length, 2);
  assert.equal(grouped[0].kind, "group");
  assert.notDeepEqual(grouped[0].transform, [1, 0, 0, 1, 0, 0]);
  const flattened = ungroupToWorld(grouped);
  assert.deepEqual(flattened.map(item => [item.id, item.transform]), original.map(item => [item.id, item.transform]));
});

test("nested groups flatten by composing every ancestor matrix", () => {
  const child = rectangle("nested", [1.5, 0, 0, 1, 9, 4], 12, 8);
  const nestedGroup = { kind: "group", id: "inner", name: "inner", visible: true, locked: false, opacity: 1, width: 30, height: 20, transform: [0, 1, -1, 0, 40, 15], children: [child] };
  const outerGroup = { kind: "group", id: "outer", name: "outer", visible: true, locked: false, opacity: 1, width: 50, height: 40, transform: [1, 0.25, 0, 1, 100, 200], children: [nestedGroup] };
  const flattened = ungroupToWorld([outerGroup]);
  assert.deepEqual(flattened, [{ ...child, transform: multiply(outerGroup.transform, multiply(nestedGroup.transform, child.transform)) }]);
});
