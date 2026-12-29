export type PageUnit = "mm" | "cm" | "in";
export const unitFactor: Record<PageUnit, number> = { mm: 1, cm: 10, in: 25.4 };

export function parseDimension(value: string): number | null {
  const normalized = value.trim().replace(/[۰-۹٠-٩]/g, digit => String(digit.charCodeAt(0) >= 0x6f0 ? digit.charCodeAt(0) - 0x6f0 : digit.charCodeAt(0) - 0x660))
    .replace(/[٫,]/g, ".");
  if (!/^\d+(?:\.\d*)?$|^\.\d+$/.test(normalized)) return null;
  const number = Number(normalized);
  return Number.isFinite(number) ? number : null;
}

export function displayDimension(mm: number | null, unit: PageUnit) {
  return mm === null ? "" : String(Number((mm / unitFactor[unit]).toFixed(10)));
}
