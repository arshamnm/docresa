import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const manifestPath = resolve(root, 'packages/renderer/fonts/manifest.json');
const manifest = JSON.parse(readFileSync(manifestPath, 'utf8'));
const fixture = JSON.parse(readFileSync(resolve(root, 'packages/renderer/fixtures/reference-layouts.json'), 'utf8'));
const sectionFixtures = JSON.parse(readFileSync(resolve(root, 'packages/renderer/fixtures/section-6-3.json'), 'utf8'));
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
const requiredFixtures = ['bidi-mixed-line', 'paragraph-directions-overflow', 'variables-braces-empty', 'font-weights-missing-glyph', 'assets-transforms-opacity', 'page-sizes-dpi', 'editable-import-boundary', 'editor-interaction-boundary'];
const sectionIds = new Set(sectionFixtures.fixtures.map(item => item.id));
for (const id of requiredFixtures) if (!sectionIds.has(id)) throw new Error(`Missing mandatory section 6.3 fixture: ${id}`);
if (sectionFixtures.comparison.maximumPixelsOverChannelDelta16 !== 0.005 || sectionFixtures.comparison.pdfPhysicalSizeToleranceMm !== 0.1 || sectionFixtures.comparison.goldensMayBeUpdatedAutomatically !== false) {
  throw new Error('Section 6.3 comparison policy does not match the implementation plan.');
}
console.log(`Verified ${ids.size} font files/licenses, ${fixture.layouts.length} reference layouts and ${sectionIds.size} section 6.3 fixture records.`);
