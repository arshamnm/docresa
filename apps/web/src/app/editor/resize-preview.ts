import type { Element as DocumentElement } from "../../../../../packages/document-schema/src/generated/document-v1";
import { splinePath } from "../../../../../packages/renderer/src/spline.ts";

export function applyResizePreview(target: SVGElement, element: DocumentElement): void {
  target.setAttribute("transform", `matrix(${element.transform.join(" ")})`);
  if (element.kind === "group") return;
  const shape = target.firstElementChild;
  if (!shape) return;
  const width = String(element.width), height = String(element.height);
  switch (element.kind) {
    case "text":
    case "rectangle":
    case "image":
    case "svg":
      shape.setAttribute("width", width); shape.setAttribute("height", height);
      break;
    case "ellipse":
      shape.setAttribute("cx", String(element.width / 2)); shape.setAttribute("rx", String(element.width / 2));
      shape.setAttribute("cy", String(element.height / 2)); shape.setAttribute("ry", String(element.height / 2));
      break;
    case "triangle":
      shape.setAttribute("points", `${element.width / 2},0 ${width},${height} 0,${height}`);
      break;
    case "line":
      shape.setAttribute("x2", width); shape.setAttribute("y2", height);
      break;
    case "spline":
      shape.setAttribute("d", splinePath(element));
      break;
  }
}
