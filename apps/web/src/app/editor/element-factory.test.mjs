import assert from "node:assert/strict";
import test from "node:test";
import { validateDocumentV1 } from "../../../../../packages/document-schema/src/validate.ts";
import { createAssetElement, createElement } from "./element-factory.ts";

test("element factories produce schema and server-semantic valid v1 elements", () => {
  const assetId = "8e93772a-7f46-4a28-8537-5111ff6dbd1d";
  const elements = [
    createElement("text"),
    createElement("rectangle"),
    createElement("ellipse"),
    createElement("triangle"),
    createElement("spline"),
    createElement("line"),
    createElement("group"),
    createAssetElement(assetId, "image"),
    createAssetElement(assetId, "svg"),
  ];
  const design = {
    schemaVersion: 1,
    page: { width: 210, height: 297, unit: "mm", background: { kind: "color", color: "#ffffff" } },
    elements,
    variables: [],
    guides: [],
  };

  assert.deepEqual(validateDocumentV1(design, new Set(["vazirmatn", "noto-sans"]), new Set([assetId])), {
    valid: true,
    code: null,
    errors: [],
  });
});

test("a new spline is a horizontal two-point segment", () => {
  const spline = createElement("spline");
  assert.equal(spline.kind, "spline");
  assert.equal(spline.points.length, 2);
  assert.equal(spline.points[0].y, spline.points[1].y);
  assert.notEqual(spline.points[0].x, spline.points[1].x);
});
