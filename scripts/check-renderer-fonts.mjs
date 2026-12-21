import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const manifestPath = resolve(root, 'packages/renderer/fonts/manifest.json');
const manifest = JSON.parse(readFileSync(manifestPath, 'utf8'));
const fixture = JSON.parse(readFileSync(resolve(root, 'packages/renderer/fixtures/reference-layouts.json'), 'utf8'));
const ids = new Set();
for (const font of manifest.fonts) {
  if (ids.has(font.id)) throw new Error(`duplicate font id: ${font.id}`);
  ids.add(font.id);
  if (font.licenseId !== 'OFL-1.1') throw new Error(`${font.id}: expected recorded OFL-1.1 license`);
  if (font.supportedWeights.join(',') !== '400,700') throw new Error(`${font.id}: schema weights must be 400 and 700`);
  const bytes = readFileSync(resolve(root, 'packages/renderer/fonts', font.file));
  const digest = createHash('sha256').update(bytes).digest('hex');
  if (digest !== font.sha256) throw new Error(`${font.id}: SHA-256 mismatch`);
  readFileSync(resolve(root, 'packages/renderer/fonts', font.license));
  if (!font.coverageNote) throw new Error(`${font.id}: missing coverage note`);
}
for (const layout of fixture.layouts) {
  if (!ids.has(layout.fontId)) throw new Error(`${layout.id}: unknown font ${layout.fontId}`);
  if (![400, 700].includes(layout.weight)) throw new Error(`${layout.id}: unsupported weight`);
  if (!layout.text || !layout.purpose) throw new Error(`${layout.id}: missing text/purpose`);
}
console.log(`Verified ${ids.size} font files/licenses and ${fixture.layouts.length} reference layouts.`);
