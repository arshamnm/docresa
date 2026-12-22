import assert from "node:assert/strict";
import test from "node:test";
import {
  invert,
  mapPoint,
  multiply,
  rotateAroundCenter,
  screenToDocument,
  translateSelection,
  worldBounds,
  zoomAtPoint,
} from "./geometry.ts";

const near = (actual, expected, epsilon = 1e-8) => assert.ok(Math.abs(actual - expected) <= epsilon, `${actual} is not within ${epsilon} of ${expected}`);
const rectangle = (id, transform) => ({
  kind: "rectangle", id, name: id, visible: true, locked: false, opacity: 1,
  width: 20, height: 10, transform, fill: "#123456", stroke: null, strokeWidth: 0, cornerRadius: 0,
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
