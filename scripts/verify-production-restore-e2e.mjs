import { randomUUID } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import process from 'node:process';

const origin = process.env.DOCRESA_SMOKE_ORIGIN;
const host = process.env.DOCRESA_PUBLIC_HOST;
const stateFile = process.env.DOCRESA_SMOKE_STATE_FILE;
if (!origin || !host || !stateFile) throw new Error('Production restore smoke-test settings must be set.');
const state = JSON.parse(await readFile(stateFile, 'utf8'));
const cookies = new Map();
let csrfToken = '';

async function request(path, { method = 'GET', body, extraHeaders = {} } = {}) {
  const headers = new Headers({ host, origin: `https://${host}`, ...extraHeaders });
  if (cookies.size) headers.set('cookie', [...cookies].map(([name, value]) => `${name}=${value}`).join('; '));
  if (body !== undefined) {
    headers.set('content-type', 'application/json');
    headers.set('x-csrf-token', csrfToken);
  }
  const response = await fetch(`${origin}${path}`, {
    method,
    headers,
    body: body === undefined ? undefined : JSON.stringify(body)
  });
  for (const value of response.headers.getSetCookie()) {
    const pair = value.split(';', 1)[0];
    const separator = pair.indexOf('=');
    if (separator > 0) cookies.set(pair.slice(0, separator), pair.slice(separator + 1));
  }
  return response;
}

async function bootstrap() {
  const response = await request('/auth/csrf');
  if (!response.ok) throw new Error(`Restored CSRF bootstrap returned ${response.status}`);
  csrfToken = (await response.json()).requestToken;
}

async function send(path, body, extraHeaders = {}) {
  await bootstrap();
  return await request(path, { method: 'POST', body, extraHeaders });
}

async function requireStatus(response, expected, label) {
  if (response.status !== expected) {
    let code = 'no problem code';
    try { code = (await response.json()).code || code; } catch {}
    throw new Error(`${label} returned ${response.status} (${code})`);
  }
  return await response.json().catch(() => null);
}

async function download(batchId, label) {
  const response = await request(`/api/v1/batches/${batchId}/artifact`);
  if (!response.ok || response.headers.get('content-type')?.split(';')[0] !== 'application/zip') {
    const detail = await response.text();
    throw new Error(`${label} returned ${response.status} or was not a ZIP: ${detail.slice(0, 1000)}`);
  }
  const bytes = Buffer.from(await response.arrayBuffer());
  if (bytes.length < 4 || bytes[0] !== 0x50 || bytes[1] !== 0x4b)
    throw new Error(`${label} did not contain a ZIP archive.`);
  return bytes.length;
}

async function waitForBatch(batchId) {
  let lastStatus = null;
  for (let attempt = 0; attempt < 180; attempt++) {
    const status = await requireStatus(await request(`/api/v1/batches/${batchId}`), 200, 'Restored batch status');
    lastStatus = status;
    if (status.status === 'completed' && status.succeededCount === 1 && status.failedCount === 0
      && status.artifactExpiresAt) return status;
    if (status.failedCount > 0 || status.canceledCount > 0)
      throw new Error(`Restored generation ended with status ${status.status}: ${JSON.stringify(status)}`);
    await new Promise(resolve => setTimeout(resolve, 1000));
  }
  throw new Error(`Worker did not finish the restored generation in 180 seconds: ${JSON.stringify(lastStatus)}`);
}

await requireStatus(await send('/auth/login', {
  email: state.email,
  password: state.password,
  returnTo: '/workspace'
}), 200, 'Login after isolated restore');
const previousArtifactBytes = await download(state.batchId, 'Restored pre-backup artifact');

const newBatch = await requireStatus(await send('/api/v1/batches', {
    documentRevisionId: state.documentRevisionId,
    datasetRevisionId: state.datasetRevisionId,
    rowSelection: { kind: 'all' },
    bindings: [{ variableId: state.variableId, source: 'column', columnId: state.columnId }],
    output: { format: 'png', dpi: 96, jpegBackground: null, filenameColumnId: null },
    acknowledgedWarningCodes: []
  }, { 'idempotency-key': randomUUID() }), 202, 'Post-restore batch submission');
const restoredBatch = await waitForBatch(newBatch.id);
console.log(`Post-restore batch reached terminal status: ${JSON.stringify(restoredBatch)}`);
const restoredArtifactBytes = await download(newBatch.id, 'Post-restore generation download');

await bootstrap();
const deletion = await request('/api/v1/account', { method: 'DELETE', body: { password: state.password } });
await requireStatus(deletion, 202, 'Post-restore account deletion');
const denied = await request('/api/v1/account');
if (denied.status !== 401) throw new Error(`Post-restore deleted account access returned ${denied.status}`);

console.log(`Isolated restore reopened a ${previousArtifactBytes}-byte backup artifact and generated/downloaded a new ${restoredArtifactBytes}-byte PNG ZIP.`);
