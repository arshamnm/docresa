import assert from "node:assert/strict";
import test from "node:test";
import { renderDocument } from "../src/index.ts";

class Element {
  constructor(tag) { this.tag = tag; this.attributes = {}; this.children = []; }
  setAttribute(name, value) { this.attributes[name] = value; }
  append(...children) { this.children.push(...children); }
}

test("page clips shapes and borders render solid, dashed and dotted strokes", async () => {
  const previous = globalThis.document;
  globalThis.document = { createElementNS: (_, tag) => new Element(tag) };
  try {
    const base = { id: "a", name: "shape", visible: true, locked: false, opacity: 1, width: 80, height: 40, transform: [1, 0, 0, 1, 0, 0], fill: null, stroke: "#123456", strokeWidth: 2 };
    const source = { schemaVersion: 1, page: { width: 200, height: 100, unit: "px", background: { kind: "transparent" } }, variables: [], guides: [],
      elements: [{ ...base, kind: "rectangle", cornerRadius: 0 }, { ...base, id: "b", kind: "ellipse", strokeStyle: "dashed" }, { ...base, id: "c", kind: "triangle", strokeStyle: "dotted" }] };
    const { svg } = await renderDocument(source, {}, { supportedFontIds: new Set(), fontCodePointRanges: {}, assets: { resolve: async () => { throw Error("unexpected asset"); } } });
    assert.equal(svg.attributes.overflow, "hidden");
    const [rectangle, ellipse, triangle] = svg.children.slice(1).map(group => group.children[0]);
    assert.equal(rectangle.attributes["stroke-dasharray"], undefined);
    assert.equal(ellipse.attributes["stroke-dasharray"], "6 4");
    assert.equal(triangle.attributes["stroke-dasharray"], "0 4");
    assert.equal(triangle.attributes["stroke-linecap"], "round");
    assert.equal(triangle.attributes.points, "40,0 80,40 0,40");
  } finally { globalThis.document = previous; }
});
