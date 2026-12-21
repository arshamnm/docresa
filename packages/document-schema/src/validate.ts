import { Ajv2020, type ErrorObject } from "ajv/dist/2020.js";
import schema from "../v1/document.schema.json" with { type: "json" };
import type { DocresaDocumentV1, Element } from "./generated/document-v1.js";

export type ValidationResult = {
  valid: boolean;
  code: "unsupported_schema_version" | "schema_invalid" | "semantic_invalid" | null;
  errors: string[];
};

const ajv = new Ajv2020({ allErrors: true, strict: true, allowUnionTypes: true });
const validateSchema = ajv.compile(schema);

type JsonObject = Record<string, unknown>;
const isObject = (value: unknown): value is JsonObject =>
  typeof value === "object" && value !== null && !Array.isArray(value);

export function validateDocumentV1(
  input: string | unknown,
  supportedFontIds: ReadonlySet<string>,
  readyAssetIds: ReadonlySet<string>,
  maxGroupDepth = 8,
): ValidationResult {
  let value: unknown = input;
  if (typeof input === "string") {
    try {
      value = JSON.parse(input) as unknown;
    } catch {
      return { valid: false, code: "schema_invalid", errors: ["invalid_json"] };
    }
  }
  if (isObject(value) && Object.hasOwn(value, "schemaVersion")
    && typeof value.schemaVersion === "number" && value.schemaVersion !== 1) {
    return { valid: false, code: "unsupported_schema_version", errors: ["unsupported_schema_version"] };
  }
  const schemaValid = validateSchema(value);
  if (!schemaValid) {
    return { valid: false, code: "schema_invalid", errors: (validateSchema.errors ?? []).map(formatError) };
  }

  const document = value as DocresaDocumentV1;
  const errors: string[] = [];
  const ids = new Set<string>();
  const variables = new Set<string>();
  const variableKeys = new Set<string>();
  for (const variable of document.variables) {
    if (ids.has(variable.id)) errors.push("duplicate_id");
    ids.add(variable.id);
    variables.add(variable.id);
    if (variableKeys.has(variable.key.toLocaleLowerCase("en-US"))) errors.push("duplicate_variable_key");
    variableKeys.add(variable.key.toLocaleLowerCase("en-US"));
  }

  const checkAsset = (assetId: string) => {
    if (!readyAssetIds.has(assetId)) errors.push("asset_not_ready");
  };
  if (document.page.background.kind === "image") checkAsset(document.page.background.assetId!);

  const visit = (elements: Element[], depth: number): void => {
    if (depth > maxGroupDepth) {
      errors.push("group_depth_exceeded");
      return;
    }
    for (const raw of elements) {
      const element = raw;
      const id = element.id;
      if (ids.has(id)) errors.push("duplicate_id");
      ids.add(id);
      const transform = element.transform;
      if (Math.abs(transform[0]! * transform[3]! - transform[1]! * transform[2]!) < 1e-12) errors.push("singular_transform");
      if (element.kind === "line" && element.width === 0 && element.height === 0) errors.push("zero_length_line");
      if (element.kind === "text") {
        if (!supportedFontIds.has(element.fontId)) errors.push("unsupported_font");
        for (const segment of element.segments) {
          if (segment.kind === "variable" && !variables.has(segment.variableId)) errors.push("unknown_variable");
        }
      }
      if (element.kind === "image" || element.kind === "svg") checkAsset(element.assetId);
      if (element.kind === "group") visit(element.children, depth + 1);
    }
  };
  visit(document.elements, 0);
  return errors.length === 0
    ? { valid: true, code: null, errors: [] }
    : { valid: false, code: "semantic_invalid", errors: [...new Set(errors)] };
}

function formatError(error: ErrorObject): string {
  return `${error.instancePath || "/"}:${error.keyword}`;
}
