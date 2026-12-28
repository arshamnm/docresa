import type { Element } from "../../../../../packages/document-schema/src/generated/document-v1";

const identity = (x = 40, y = 40): [number, number, number, number, number, number] => [1, 0, 0, 1, x, y];
const shared = (id: string, name: string, width: number, height: number) => ({
  id,
  name,
  visible: true,
  locked: false,
  opacity: 1,
  width,
  height,
  transform: identity(),
});

export function createElement(kind: "text" | "rectangle" | "ellipse" | "triangle" | "line" | "spline" | "group", id = crypto.randomUUID()): Element {
  switch (kind) {
    case "text":
      return {
        kind,
        ...shared(id, "متن تازه", 240, 56),
        segments: [{ kind: "literal", text: "متن نمونهٔ فارسی" }],
        fontId: "vazirmatn",
        fontSize: 28,
        fontWeight: 400,
        color: "#202938",
        alignment: "start",
        direction: "rtl",
        lineHeight: 1.35,
        wrap: "word",
        overflow: "clip",
      };
    case "rectangle":
      return { kind, ...shared(id, "مستطیل", 120, 80), fill: "#dcefeb", stroke: "#16877b", strokeWidth: 2, cornerRadius: 8 };
    case "ellipse":
      return { kind, ...shared(id, "بیضی", 100, 100), fill: "#dcefeb", stroke: "#16877b", strokeWidth: 2 };
    case "triangle":
      return { kind, ...shared(id, "مثلث", 120, 100), fill: "#dcefeb", stroke: "#16877b", strokeWidth: 2 };
    case "line":
      return { kind, ...shared(id, "خط", 120, 0.01), stroke: "#16877b", strokeWidth: 2 };
    case "spline":
      return { kind, ...shared(id, "منحنی", 160, 90), stroke: "#16877b", strokeWidth: 2, points: [
        { x: 0, y: 1, out: { x: 0.25, y: 1 } },
        { x: 0.5, y: 0.5, in: { x: 0.3, y: 0.5 }, out: { x: 0.7, y: 0.5 } },
        { x: 1, y: 0, in: { x: 0.75, y: 0 } },
      ] };
    case "group": {
      const child = createElement("rectangle");
      return {
        kind,
        ...shared(id, "گروه", 120, 80),
        children: [{ ...child, name: "شکل در گروه", width: 80, height: 50, transform: [1, 0, 0, 1, 0, 0] }],
      };
    }
  }
}

export function createAssetElement(assetId: string, kind: "image" | "svg", id = crypto.randomUUID()): Element {
  const name = kind === "image" ? "تصویر" : "دارایی SVG";
  return kind === "image"
    ? { kind, ...shared(id, name, 160, 120), assetId, fit: "contain" }
    : { kind, ...shared(id, name, 160, 120), assetId, fit: "contain" };
}
