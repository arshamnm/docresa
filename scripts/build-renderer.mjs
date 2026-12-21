import { mkdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const pkg = resolve(root, 'packages/renderer');
const out = resolve(pkg, 'dist');
mkdirSync(out, { recursive: true });
const esbuild = process.platform === 'win32'
  ? resolve(pkg, 'node_modules/.bin/esbuild.cmd')
  : resolve(pkg, 'node_modules/.bin/esbuild');
for (const [entry, global, output] of [
  ['src/index.ts', 'DocresaRenderer', 'renderer.iife.js'],
  ['src/harness.ts', 'DocresaHarness', 'harness.iife.js'],
]) {
  const result = spawnSync(esbuild, [resolve(pkg, entry), '--bundle', '--format=iife', `--global-name=${global}`, '--target=chrome120', `--outfile=${resolve(out, output)}`], { cwd: root, stdio: 'inherit' });
  if (result.error) throw result.error;
  if (result.status !== 0) process.exit(result.status ?? 1);
}
