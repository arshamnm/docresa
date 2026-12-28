import assert from "node:assert/strict";
import test from "node:test";
import { applyResizePreview } from "./resize-preview.ts";

class Node {
  attributes = {};
  constructor(child = null) { this.firstElementChild = child; }
  setAttribute(key, value) { this.attributes[key] = value; }
}

const base = { width: 180, height: 60, transform: [0, 1, -1, 0, 25, 30] };

test("text and image previews change the viewport without scaling their contents", () => {
  for (const kind of ["text", "image", "svg", "rectangle"]) {
    const shape = new Node(), group = new Node(shape);
    applyResizePreview(group, { ...base, kind });
    assert.equal(group.attributes.transform, "matrix(0 1 -1 0 25 30)");
    assert.deepEqual(shape.attributes, { width: "180", height: "60" });
  }
});

test("shape previews update their native geometry and group scaling leaves children alone", () => {
  for (const [kind, expected] of [
    ["ellipse", { cx: "90", rx: "90", cy: "30", ry: "30" }],
    ["triangle", { points: "90,0 180,60 0,60" }],
    ["line", { x2: "180", y2: "60" }],
    ["group", {}],
  ]) {
    const shape = new Node(), group = new Node(shape);
    applyResizePreview(group, { ...base, kind });
    assert.deepEqual(shape.attributes, expected);
  }
});
