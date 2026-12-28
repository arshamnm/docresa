import assert from "node:assert/strict";
import test from "node:test";
import {
  invert,
  movementAxis,
  constrainMovement,
  alignSelection,
  distributeSiblings,
  mapPoint,
  multiply,
  rotateAroundCenter,
  resizeElement,
  screenToDocument,
  snapTranslation,
  translateSelection,
  worldBounds,
  zoomAtPoint,
} from "./geometry.ts";

const near = (actual, expected, epsilon = 1e-8) => assert.ok(Math.abs(actual - expected) <= epsilon, `${actual} is not within ${epsilon} of ${expected}`);
const rectangle = (id, transform) => ({
  kind: "rectangle", id, name: id, visible: true, locked: false, opacity: 1,
  width: 20, height: 10, transform, fill: "#123456", stroke: null, strokeWidth: 0, cornerRadius: 0,
});

test("Shift constrains movement to the dominant document axis", () => {
  assert.equal(movementAxis({ x: -12, y: 4 }, true), "x");
  assert.equal(movementAxis({ x: 3, y: -15 }, true), "y");
  assert.equal(movementAxis({ x: 4, y: 4 }, true), "x");
  assert.equal(movementAxis({ x: 3, y: 9 }, false), null);
  assert.deepEqual(constrainMovement({ x: -12, y: 4 }, "x"), { x: -12, y: 0 });
  assert.deepEqual(constrainMovement({ x: 3, y: -15 }, "y"), { x: 0, y: -15 });
  assert.deepEqual(constrainMovement({ x: 3, y: 9 }, null), { x: 3, y: 9 });
});

test("resize handles preserve the opposite edge under rotation and scale groups", () => {
  const shape = rectangle("r", [0, 1, -1, 0, 100, 20]);
  const resized = resizeElement(shape, "nw", { x: -5, y: -3 });
  assert.equal(resized.width, 25);
  assert.equal(resized.height, 13);
  assert.deepEqual(mapPoint(resized.transform, { x: 25, y: 13 }), mapPoint(shape.transform, { x: 20, y: 10 }));
  const group = { ...shape, kind: "group", children: [shape] };
  const scaled = resizeElement(group, "se", { x: 20, y: 10 });
  assert.deepEqual(mapPoint(scaled.transform, { x: 20, y: 10 }), mapPoint(shape.transform, { x: 40, y: 20 }));
  assert.equal(resizeElement(shape, "e", { x: Number.NaN, y: 0 }), shape);
  assert.equal(resizeElement(shape, "e", { x: -1000, y: 0 }).width, 1);
});

test("Alt resizes around the center in the element's local axes", () => {
  const shape = rectangle("r", [0, 1, -1, 0, 100, 20]);
  const resized = resizeElement(shape, "nw", { x: -5, y: -3 }, { fromCenter: true });
  assert.equal(resized.width, 30);
  assert.equal(resized.height, 16);
  assert.deepEqual(mapPoint(resized.transform, { x: 15, y: 8 }), mapPoint(shape.transform, { x: 10, y: 5 }));
  const group = { ...shape, kind: "group", children: [shape] };
  const scaled = resizeElement(group, "e", { x: 5, y: 0 }, { fromCenter: true });
  assert.deepEqual(mapPoint(scaled.transform, { x: 10, y: 5 }), mapPoint(group.transform, { x: 10, y: 5 }));
});

test("Shift preserves the original ratio and anchors the opposite corner or edge center", () => {
  const shape = rectangle("r", [1, 0, 0, 1, 10, 20]);
  const corner = resizeElement(shape, "nw", { x: -10, y: -1 }, { proportional: true });
  assert.equal(corner.width, 30);
  assert.equal(corner.height, 15);
  assert.deepEqual(mapPoint(corner.transform, { x: 30, y: 15 }), mapPoint(shape.transform, { x: 20, y: 10 }));
  const edge = resizeElement(shape, "e", { x: 10, y: 0 }, { proportional: true });
  assert.equal(edge.width, 30);
  assert.equal(edge.height, 15);
  assert.deepEqual(mapPoint(edge.transform, { x: 0, y: 7.5 }), mapPoint(shape.transform, { x: 0, y: 5 }));
});

test("Alt and Shift combine and proportional limits retain the ratio", () => {
  const shape = rectangle("r", [1, 0.2, 0, 1, 10, 20]);
  const resized = resizeElement(shape, "se", { x: 5, y: 0 }, { fromCenter: true, proportional: true });
  assert.equal(resized.width, 30);
  assert.equal(resized.height, 15);
  const center = mapPoint(resized.transform, { x: 15, y: 7.5 });
  const original = mapPoint(shape.transform, { x: 10, y: 5 });
  near(center.x, original.x); near(center.y, original.y);
  const limited = resizeElement(shape, "e", { x: -1000, y: 0 }, { proportional: true });
  assert.equal(limited.height, 1);
  assert.equal(limited.width, 2);
});

test("affine composition is parent-world multiplied by local and inverse maps round-trip", () => {
  const parent = [1, 0.25, 0, 1, 100, 200];
  const local = [0, 1.5, -2, 0, 9, 4];
  const point = { x: 13, y: -5 };
  const composed = multiply(parent, local);
  const fromNested = mapPoint(parent, mapPoint(local, point));
  const fromComposed = mapPoint(composed, point);
  near(fromNested.x, fromComposed.x);
  near(fromNested.y, fromComposed.y);
  const inverse = invert(composed);
  assert.ok(inverse);
  const roundTrip = mapPoint(inverse, fromComposed);
  near(roundTrip.x, point.x);
  near(roundTrip.y, point.y);
});

test("inverse rejects non-finite and near-singular affine matrices", () => {
  assert.equal(invert([1, 0, 0, 0, 0, 0]), null);
  assert.equal(invert([1, 0, 0, 1e-10, 0, 0]), null);
  assert.equal(invert([1, 0, 0, 1, Number.NaN, 0]), null);
});

test("rotation preserves the transformed center and existing affine skew", () => {
  const matrix = [1.4, 0.3, -0.2, 0.8, 45, 60];
  const center = mapPoint(matrix, { x: 25, y: 15 });
  const rotated = rotateAroundCenter(matrix, 50, 30, Math.PI / 3);
  const rotatedCenter = mapPoint(rotated, { x: 25, y: 15 });
  near(rotatedCenter.x, center.x);
  near(rotatedCenter.y, center.y);
  near(rotated[0] * rotated[3] - rotated[1] * rotated[2], matrix[0] * matrix[3] - matrix[1] * matrix[2]);
});

test("world bounds include rotation and group parent transforms", () => {
  const item = rectangle("r", [0, 1, -1, 0, 40, 20]);
  const bounds = worldBounds(item);
  assert.deepEqual(bounds, { left: 30, top: 20, right: 40, bottom: 40 });
  const nested = worldBounds(item, [1, 0, 0, 1, 100, 50]);
  assert.deepEqual(nested, { left: 130, top: 70, right: 140, bottom: 90 });
});

test("multi-selection translation preserves each linear transform and unrelated elements", () => {
  const elements = [rectangle("a", [1, 0.25, 0, 1, 10, 20]), rectangle("b", [0, 1, -1, 0, 70, 80])];
  const translated = translateSelection(elements, new Set(["a", "b"]), 4, -6);
  assert.deepEqual(translated.map(element => element.transform.slice(0, 4)), elements.map(element => element.transform.slice(0, 4)));
  assert.deepEqual(translated.map(element => element.transform.slice(4)), [[14, 14], [74, 74]]);
  assert.deepEqual(translateSelection(elements, new Set(["missing"]), 2, 3), elements);
});

test("screen conversion respects viewport origin, pan and zoom", () => {
  const point = screenToDocument({ x: 230, y: 170 }, { x: 20, y: 10 }, { zoom: 2, pan: { x: 10, y: 20 } });
  assert.deepEqual(point, { x: 100, y: 70 });
});

test("zoom keeps the document point under the pointer fixed and clamps to bounds", () => {
  const original = { zoom: 1, pan: { x: 12, y: -4 } };
  const origin = { x: 50, y: 20 };
  const pointer = { x: 330, y: 220 };
  const before = screenToDocument(pointer, origin, original);
  const zoomed = zoomAtPoint(original, 2.5, pointer, origin);
  const after = screenToDocument(pointer, origin, zoomed);
  near(before.x, after.x);
  near(before.y, after.y);
  assert.equal(zoomAtPoint(original, 20, pointer, origin).zoom, 8);
  assert.equal(zoomAtPoint(original, 0.01, pointer, origin).zoom, 0.1);
});

test("alignment uses world bounds and preserves local affine components", () => {
  const group = { kind: "group", id: "g", name: "g", visible: true, locked: false, opacity: 1, width: 100, height: 100, transform: [0, 1, -1, 0, 200, 20], children: [rectangle("a", [1, 0.25, 0, 1, 10, 0]), rectangle("b", [1, 0, 0, 1, 40, 20])] };
  const before = worldBounds(group.children[1], group.transform);
  const afterTree = alignSelection([group], new Set(["a", "b"]), "left", { left: 50, top: 0, right: 500, bottom: 500 });
  const afterGroup = afterTree[0];
  const after = worldBounds(afterGroup.children[1], afterGroup.transform);
  near(after.left, 50);
  assert.deepEqual(afterGroup.children[1].transform.slice(0, 4), group.children[1].transform.slice(0, 4));
  assert.notDeepEqual(after, before);
});

test("distribution spaces three siblings evenly and rejects non-sibling selections", () => {
  const items = [rectangle("a", [1, 0, 0, 1, 0, 0]), rectangle("b", [1, 0, 0, 1, 30, 0]), rectangle("c", [1, 0, 0, 1, 100, 0])];
  const result = distributeSiblings(items, new Set(["a", "b", "c"]), "x");
  assert.ok(result);
  assert.deepEqual(result.map(item => item.transform[4]), [0, 50, 100]);
  assert.equal(distributeSiblings(items, new Set(["a", "missing", "c"]), "x"), null);
  const parent = { kind: "group", id: "g", name: "g", visible: true, locked: false, opacity: 1, width: 200, height: 100, transform: [1, 0, 0, 1, 90, 20], children: [rectangle("n1", [1, 0, 0, 1, 0, 0]), rectangle("n2", [1, 0, 0, 1, 30, 0]), rectangle("n3", [1, 0, 0, 1, 100, 0])] };
  const nested = distributeSiblings([parent], new Set(["n1", "n2", "n3"]), "x");
  assert.ok(nested);
  assert.deepEqual(nested[0].children.map(item => item.transform[4]), [0, 50, 100]);
});

test("snapping uses a zoom-aware six-screen-pixel tolerance and category tie priority", () => {
  const bounds = { left: 10, top: 20, right: 30, bottom: 40 };
  const targets = [
    { category: "sibling", axis: "x", position: 33 },
    { category: "page", axis: "x", position: 32 },
    { category: "guide", axis: "x", position: 31 },
  ];
  const result = snapTranslation(bounds, 0, 0, targets, 2);
  assert.deepEqual(result, { dx: 1, dy: 0, snappedX: true, snappedY: false });
  assert.equal(snapTranslation(bounds, 0, 0, [{ category: "page", axis: "x", position: 34 }], 2).snappedX, false);
});
