export type GenerationBinding = { variableId: string; source: "column"; columnId: string } | { variableId: string; source: "default" };
export type GenerationValidationRequest = {
  documentRevisionId: string;
  datasetRevisionId: string;
  rowSelection: { kind: "all" } | { kind: "indices"; indices: number[] };
  bindings: GenerationBinding[];
  output: { format: "pdf" | "png" | "jpeg"; dpi: number | null; jpegBackground: string | null; filenameColumnId: string | null };
  acknowledgedWarningCodes: string[];
};
export type GenerationValidation = {
  canGenerate: boolean;
  selectedRows: number;
  validRows: number;
  errorCount: number;
  warningCodes: string[];
  diagnostics: Array<{ code: string; rowIndex: number | null; variableId: string | null; columnId: string | null }>;
  diagnosticsTruncated: boolean;
  aggregateCounts: Array<{ code: string; count: number }>;
  layoutValidation: "previewed_rows_only";
};

export async function validateGeneration(request: GenerationValidationRequest): Promise<GenerationValidation> {
  const response = await csrfFetch("/api/v1/generation/validate", {
    method: "POST",
    headers: { "Content-Type": "application/json" }, body: JSON.stringify(request),
  });
  if (!response.ok) throw new Error("اعتبارسنجی تنظیمات تولید انجام نشد.");
  return await response.json() as GenerationValidation;
}
import { csrfFetch } from "../../api/csrf";

