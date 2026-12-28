import assert from "node:assert/strict";
import test from "node:test";
import { mapPoint } from "./geometry.ts";
import { moveSplinePart, removeSplinePoint, snapSplinePosition, splineLocal, splitSpline } from "./spline-editing.ts";

const spline = () => ({
  kind: "spline", id: "s", name: "curve", visible: true, locked: false, opacity: 1,
  width: 100, height: 80, transform: [1, 0, 0, 1, 10, 20], stroke: "#123456", strokeWidth: 2,
  points: [{ x: 0, y: 1, out: { x: 0.25, y: 1 } }, { x: 1, y: 0, in: { x: 0.75, y: 0 } }],
});
const near = (a, b) => assert.ok(Math.abs(a - b) < 1e-8, `${a} != ${b}`);

test("splitting retains the cubic curve and deletion retains at least two points", () => {
  const original = spline(), split = splitSpline(original, 0);
  assert.equal(split.points.length, 3);
  assert.deepEqual(split.points[1].x, 0.5);
  assert.deepEqual(split.points[1].y, 0.5);
  assert.equal(removeSplinePoint(original, 0), original);
  assert.equal(removeSplinePoint(split, 1).points.length, 2);
  const cubic = (a, b, c, d, t) => (1-t)**3*a + 3*(1-t)**2*t*b + 3*(1-t)*t*t*c + t**3*d;
  for (const t of [0.1, 0.3, 0.7, 0.9]) {
    const a = split.points[t < 0.5 ? 0 : 1], b = split.points[t < 0.5 ? 1 : 2];
    const local = t < 0.5 ? t * 2 : t * 2 - 1;
    near(cubic(a.x, a.out.x, b.in.x, b.x, local), cubic(0, 0.25, 0.75, 1, t));
  }
});

test("moving a point expands the bounds and preserves other world positions", () => {
  const original = spline();
  const moved = moveSplinePart(original, 0, "point", { x: -20, y: 100 }, { x: 0, y: 0 });
  assert.equal(moved.width, 120);
  assert.equal(moved.height, 100);
  const before = mapPoint(original.transform, splineLocal(original, original.points[1]));
  const after = mapPoint(moved.transform, splineLocal(moved, moved.points[1]));
  near(before.x, after.x); near(before.y, after.y);
  const anchor = mapPoint(moved.transform, splineLocal(moved, moved.points[0]));
  near(anchor.x, -10); near(anchor.y, 120);
});

test("snapping aligns anchors in document axes even when rotated", () => {
  const original = spline();
  const world = [0, 1, -1, 0, 100, 20];
  const snapped = snapSplinePosition(original, 0, { x: 94, y: 2 }, world, { x: 1, y: 1 });
  const point = mapPoint(world, snapped);
  const other = mapPoint(world, splineLocal(original, original.points[1]));
  near(point.x, other.x); near(point.y, other.y);
});

test("axis-locked snapping leaves the perpendicular document coordinate unchanged", () => {
  const original = spline(), world = [0, 1, -1, 0, 100, 20];
  const position = { x: 94, y: 2 };
  const before = mapPoint(world, position);
  const horizontal = mapPoint(world, snapSplinePosition(original, 0, position, world, { x: 1, y: 1 }, "x"));
  const vertical = mapPoint(world, snapSplinePosition(original, 0, position, world, { x: 1, y: 1 }, "y"));
  near(horizontal.x, 100); near(horizontal.y, before.y);
  near(vertical.x, before.x); near(vertical.y, 120);
});

test("dragging a missing control creates it", () => {
  const original = spline();
  delete original.points[0].out;
  const moved = moveSplinePart(original, 0, "out", { x: 30, y: 40 }, { x: 0, y: 0 });
  assert.deepEqual(moved.points[0].out, { x: 0.3, y: 0.5 });
});

test("interior tangent handles mirror each other around the anchor", () => {
  const original = splitSpline(spline(), 0);
  for (const part of ["in", "out"]) {
    const moved = moveSplinePart(original, 1, part, { x: 65, y: -15 }, { x: 0, y: 0 });
    const point = moved.points[1];
    near(point.in.x + point.out.x, 2 * point.x);
    near(point.in.y + point.out.y, 2 * point.y);
  }
});
