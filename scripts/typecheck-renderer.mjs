import { spawnSync } from 'node:child_process';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const tsc = process.platform === 'win32'
  ? resolve(root, 'apps/web/node_modules/typescript/bin/tsc')
  : resolve(root, 'apps/web/node_modules/.bin/tsc');
const result = spawnSync(tsc, ['--noEmit', '-p', resolve(root, 'packages/renderer/tsconfig.json')], { cwd: root, stdio: 'inherit', shell: process.platform === 'win32' });
if (result.error) throw result.error;
process.exit(result.status ?? 1);
