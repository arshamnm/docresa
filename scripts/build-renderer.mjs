import { mkdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const pkg = resolve(root, 'packages/renderer');
const out = resolve(pkg, 'dist');
mkdirSync(out, { recursive: true });
const { buildSync } = createRequire(resolve(pkg, 'package.json'))('esbuild');
for (const [entry, global, output] of [
  ['src/index.ts', 'DocresaRenderer', 'renderer.iife.js'],
  ['src/harness.ts', 'DocresaHarness', 'harness.iife.js'],
]) {
  buildSync({
    entryPoints: [resolve(pkg, entry)], bundle: true, format: 'iife',
    globalName: global, target: 'chrome120', outfile: resolve(out, output),
    logLevel: 'info',
  });
}
