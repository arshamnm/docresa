import { randomUUID } from 'node:crypto';
import { readFile, readdir, writeFile } from 'node:fs/promises';
import process from 'node:process';

const origin = process.env.DOCRESA_SMOKE_ORIGIN;
const host = process.env.DOCRESA_PUBLIC_HOST;
const messageDirectory = process.env.DOCRESA_SMTP_MESSAGE_DIRECTORY;
const stateFile = process.env.DOCRESA_SMOKE_STATE_FILE;
if (!origin || !host || !messageDirectory || !stateFile)
  throw new Error('Production generation smoke-test settings must be set.');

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
  if (!response.ok) throw new Error(`CSRF bootstrap returned ${response.status}`);
  csrfToken = (await response.json()).requestToken;
  if (!csrfToken) throw new Error('CSRF bootstrap returned no request token.');
}

async function send(path, body, extraHeaders = {}) {
  await bootstrap();
  return await request(path, { method: 'POST', body, extraHeaders });
}

async function expect(response, accepted, label) {
  if (response.status !== accepted) {
    let problem = {};
    try { problem = await response.json(); } catch {}
    throw new Error(`${label} returned ${response.status} (${problem.code || 'no problem code'}); current ETag: ${problem.currentEtag || 'unavailable'}`);
  }
  return await response.json().catch(() => null);
}

async function latestMessage(previousCount) {
  for (let attempt = 0; attempt < 30; attempt++) {
    const files = (await readdir(messageDirectory)).filter(file => file.endsWith('.txt')).sort();
    if (files.length > previousCount) return await readFile(`${messageDirectory}/${files.at(-1)}`, 'utf8');
    await new Promise(resolve => setTimeout(resolve, 500));
  }
  throw new Error('Authenticated TLS SMTP relay did not receive the confirmation message.');
}

function tokenFromMessage(message) {
  const link = message.match(/https:\/\/[^\s<>]+/u)?.[0]?.replace(/[),.;]+$/u, '');
  if (!link) throw new Error('SMTP confirmation message did not contain an account link.');
  const token = new URL(link).searchParams.get('token');
  if (!token) throw new Error('SMTP confirmation link did not contain a token.');
  return token;
}

async function waitForBatch(batchId) {
  let lastStatus = null;
  for (let attempt = 0; attempt < 180; attempt++) {
    const response = await request(`/api/v1/batches/${batchId}`);
    const status = await expect(response, 200, 'Batch status');
    lastStatus = status;
    if (status.succeededCount === 1 && status.failedCount === 0) return status;
    if (status.failedCount > 0 || status.canceledCount > 0)
      throw new Error(`Batch ended with status ${status.status}`);
    await new Promise(resolve => setTimeout(resolve, 1000));
  }
  throw new Error(`Worker did not finish the production generation smoke batch in 180 seconds: ${JSON.stringify(lastStatus)}`);
}

async function assertZip(response, label) {
  if (!response.ok || response.headers.get('content-type')?.split(';')[0] !== 'application/zip')
    throw new Error(`${label} returned ${response.status} or was not a ZIP.`);
  const bytes = Buffer.from(await response.arrayBuffer());
  if (bytes.length < 4 || bytes[0] !== 0x50 || bytes[1] !== 0x4b)
    throw new Error(`${label} did not contain a ZIP archive.`);
  return bytes.length;
}

const email = `restore-smoke-${randomUUID()}@example.invalid`;
const password = 'InitialPassword123';
const messageCount = (await readdir(messageDirectory)).filter(file => file.endsWith('.txt')).length;
const registration = await send('/auth/register', {
  email,
  password,
  displayName: 'Restore drill',
  returnTo: '/workspace'
});
await expect(registration, 202, 'Confirmed-email registration');
const confirmation = await send('/auth/confirmation/complete', {
  email,
  token: tokenFromMessage(await latestMessage(messageCount))
});
if (confirmation.status !== 204) throw new Error(`Email confirmation returned ${confirmation.status}`);
const login = await send('/auth/login', { email, password, returnTo: '/workspace' });
await expect(login, 200, 'Login for generation smoke');

const variableId = randomUUID();
const createdDocument = await expect(await send('/api/v1/documents', {
  title: 'Restore drill card',
  widthMm: 120,
  heightMm: 80,
  backgroundColor: '#ffffff'
}), 201, 'Document creation');
const currentDocumentResponse = await request(`/api/v1/documents/${createdDocument.id}`);
const currentDocument = await expect(currentDocumentResponse, 200, 'Document reload before revision save');
const currentDocumentEtag = currentDocumentResponse.headers.get('etag');
if (!currentDocumentEtag) throw new Error('Document reload returned no HTTP ETag.');
const design = {
  schemaVersion: 1,
  page: { width: 120, height: 80, unit: 'mm', background: { kind: 'color', color: '#ffffff' } },
  elements: [{
    kind: 'text', id: randomUUID(), name: 'Name', visible: true, locked: false, opacity: 1,
    width: 100, height: 24, transform: [1, 0, 0, 1, 0, 0],
    segments: [{ kind: 'variable', variableId }], fontId: 'vazirmatn', fontSize: 18,
    fontWeight: 400, color: '#000000', alignment: 'start', direction: 'rtl', lineHeight: 1.2,
    wrap: 'word', overflow: 'error'
  }],
  variables: [{ id: variableId, key: 'name', label: 'نام', required: true, defaultValue: null }],
  guides: []
};
const savedDocument = await expect(await send(`/api/v1/documents/${createdDocument.id}/revisions`, {
  clientSaveId: randomUUID(),
  design
}, { 'if-match': currentDocumentEtag }), 200, 'Document revision save');

const createdDataset = await expect(await send('/api/v1/datasets', {
  name: 'Restore drill data',
  sourceDocumentId: createdDocument.id
}), 201, 'Dataset creation');
const columnId = createdDataset.data.columns[0].id;
const currentDatasetResponse = await request(`/api/v1/datasets/${createdDataset.id}`);
const currentDataset = await expect(currentDatasetResponse, 200, 'Dataset reload before revision save');
const currentDatasetEtag = currentDatasetResponse.headers.get('etag');
if (!currentDatasetEtag) throw new Error('Dataset reload returned no HTTP ETag.');
const savedDataset = await expect(await send(`/api/v1/datasets/${createdDataset.id}/revisions`, {
  clientSaveId: randomUUID(),
  data: {
    schemaVersion: 1,
    columns: [{ id: columnId, header: 'name' }],
    rows: [['آزمایش بازیابی']]
  }
}, { 'if-match': currentDatasetEtag }), 200, 'Dataset revision save');

const batchRequest = {
  documentRevisionId: savedDocument.revisionId,
  datasetRevisionId: savedDataset.revisionId,
  rowSelection: { kind: 'all' },
  bindings: [{ variableId, source: 'column', columnId }],
  output: { format: 'pdf', dpi: null, jpegBackground: null, filenameColumnId: null },
  acknowledgedWarningCodes: []
};
const batch = await expect(await request('/api/v1/batches', {
  method: 'POST',
  body: batchRequest,
  extraHeaders: { 'idempotency-key': randomUUID() }
}), 202, 'Batch submission');
await waitForBatch(batch.id);
const artifactBytes = await assertZip(await request(`/api/v1/batches/${batch.id}/artifact`), 'Source generation download');

await writeFile(stateFile, JSON.stringify({
  email,
  password,
  documentRevisionId: savedDocument.revisionId,
  datasetRevisionId: savedDataset.revisionId,
  variableId,
  columnId,
  batchId: batch.id,
  createdAt: new Date().toISOString()
}), { encoding: 'utf8', mode: 0o600 });

console.log(`Production Compose rendered and downloaded a one-row PDF ZIP (${artifactBytes} bytes); restore context saved.`);
