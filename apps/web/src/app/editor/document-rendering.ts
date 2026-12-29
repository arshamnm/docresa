import { type RenderOptions } from "../../../../../packages/renderer/src/index";
import fontManifest from "../../../../../packages/renderer/fonts/manifest.json";

type FontEntry = { id: string; codePointRanges: [number, number][] };
const fonts = fontManifest.fonts as unknown as FontEntry[];
export const renderOptions: Omit<RenderOptions, "assets"> = {
  supportedFontIds: new Set(fonts.map(font => font.id)),
  fontCodePointRanges: Object.fromEntries(fonts.map(font => [font.id, font.codePointRanges])),
};

export async function resolveOwnedAsset(assetId: string): Promise<{ mediaType: string; dataUrl: string }> {
  const response = await fetch(`/api/v1/assets/${encodeURIComponent(assetId)}`, { credentials: "include", cache: "no-store" });
  if (!response.ok) throw new Error(response.status === 404 ? "دارایی در دسترس نیست." : "بارگیری دارایی انجام نشد.");
  const blob = await response.blob();
  const dataUrl = await new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => typeof reader.result === "string" ? resolve(reader.result) : reject(new Error("خواندن تصویر انجام نشد."));
    reader.onerror = () => reject(new Error("خواندن تصویر انجام نشد."));
    reader.readAsDataURL(blob);
  });
  return { mediaType: response.headers.get("Content-Type")?.split(";")[0] ?? blob.type, dataUrl };
}
