import { createReadStream, existsSync } from 'node:fs';
import { createServer } from 'node:http';
import { extname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(fileURLToPath(new URL('..', import.meta.url)));
const packageRoot = resolve(root, 'packages/renderer');
const routes = new Map([
  ['/', resolve(packageRoot, 'harness/index.html')],
  ['/renderer.iife.js', resolve(packageRoot, 'dist/renderer.iife.js')],
  ['/harness.iife.js', resolve(packageRoot, 'dist/harness.iife.js')],
  ['/fonts/vazirmatn/Vazirmatn-VF.ttf', resolve(packageRoot, 'fonts/vazirmatn/Vazirmatn-VF.ttf')],
  ['/fonts/noto-sans/NotoSans-VF.ttf', resolve(packageRoot, 'fonts/noto-sans/NotoSans-VF.ttf')],
]);
const types = new Map([['.html', 'text/html; charset=utf-8'], ['.js', 'text/javascript; charset=utf-8'], ['.ttf', 'font/ttf']]);
const port = Number(process.env.DOCRESA_RENDERER_HARNESS_PORT ?? 4178);
if (!Number.isInteger(port) || port < 1024 || port > 65535) throw new Error('invalid_harness_port');

const server = createServer((request, response) => {
  const path = new URL(request.url ?? '/', 'http://127.0.0.1').pathname;
  if (request.method !== 'GET' || !routes.has(path)) {
    response.writeHead(404, { 'Cache-Control': 'no-store' }).end();
    return;
  }
  const file = routes.get(path);
  if (!file || !existsSync(file)) {
    response.writeHead(503, { 'Cache-Control': 'no-store' }).end('Build renderer assets first.');
    return;
  }
  response.writeHead(200, {
    'Content-Type': types.get(extname(file)) ?? 'application/octet-stream',
    'Cache-Control': 'no-store',
    'X-Content-Type-Options': 'nosniff',
    'Content-Security-Policy': "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; img-src 'self' data:; connect-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'",
  });
  createReadStream(file).pipe(response);
});
server.listen(port, '127.0.0.1', () => console.log(`Renderer harness: http://127.0.0.1:${port}/`));
