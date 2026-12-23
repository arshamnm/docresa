import type { components } from "../../api/generated";
import { csrfFetch } from "../../api/csrf";

export type GenerationBinding = components["schemas"]["GenerationBindingV1"];
export type GenerationValidationRequest = components["schemas"]["GenerationRequestV1"];
export type GenerationValidation = components["schemas"]["GenerationValidationResponse"];

export async function validateGeneration(request: GenerationValidationRequest): Promise<GenerationValidation> {
  const response = await csrfFetch("/api/v1/generation/validate", {
    method: "POST",
    headers: { "Content-Type": "application/json" }, body: JSON.stringify(request),
  });
  if (!response.ok) throw new Error("اعتبارسنجی تنظیمات تولید انجام نشد.");
  return await response.json() as GenerationValidation;
}
