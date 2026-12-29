const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    const id = '10000000-0000-4000-a000-000000000016';
    const variable = { id: 'v1', key: 'name', label: 'نام', required: true, defaultValue: null };
    const design = { elements: [{ kind: 'text', segments: [{ kind: 'variable', variableId: 'v1' }] }], variables: [variable] };
    const old = { schemaVersion: 1, columns: [{ id: 'c1', header: 'name' }], rows: [['سارا']] };
    const latest = { ...old, columns: [{ id: 'c1', header: 'recipient' }], rows: [['علی']] };
    let request;
    await page.route('**/api/v1/documents?**', route => route.fulfill({ json: { items: [{ id, title: 'گواهی' }] } }));
    await page.route(`**/api/v1/documents/${id}`, route => route.fulfill({ json: { id, title: 'گواهی', currentRevisionId: 'doc-new', design } }));
    await page.route(`**/api/v1/documents/${id}/revisions/*`, route => route.fulfill({ json: { id: route.request().url().split('/').at(-1), design, createdAt: '2026-12-01T12:00:00Z' } }));
    await page.route('**/api/v1/datasets?**', route => route.fulfill({ json: { items: [{ id, name: 'نام‌ها' }] } }));
    await page.route(`**/api/v1/datasets/${id}`, route => route.fulfill({ json: { id, name: 'نام‌ها', currentRevisionId: 'data-new', data: latest } }));
    await page.route(`**/api/v1/datasets/${id}/revisions/*`, route => { const rev = route.request().url().split('/').at(-1); return route.fulfill({ json: { id: rev, data: rev === 'data-old' ? old : latest, createdAt: '2026-12-02T12:00:00Z' } }); });
    await page.route(`**/api/v1/batches/${id}/rerun-setup`, route => route.fulfill({ json: { batchId: id, documentId: id, documentRevisionId: 'doc-old', datasetId: id, datasetRevisionId: 'data-old', selectedRows: [0], bindings: [{ variableId: 'v1', source: 'column', columnId: 'c1' }], output: { format: 'pdf' } } }));
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/generation/validate', route => { request = route.request().postDataJSON(); return route.fulfill({ json: { canGenerate: true, selectedRows: 1, validRows: 1, errorCount: 0, warningCodes: [], diagnostics: [], aggregateCounts: [] } }); });
    await page.goto(`http://127.0.0.1:3000/workspace/generation?rerunBatchId=${id}`);
    await page.getByRole('button', { name: 'اعتبارسنجی تنظیمات' }).click();
    await page.getByText('اعتبارسنجی کامل شد').waitFor();
    assert.equal(request.datasetRevisionId, 'data-old'); assert.equal(request.documentRevisionId, 'doc-old');
    await page.getByLabel('استفاده از آخرین داده‌ها').check();
    await page.getByText(/نام تازه recipient/).waitFor();
    assert.equal(await page.getByRole('button', { name: 'اعتبارسنجی تنظیمات' }).isDisabled(), true);
    await page.getByLabel('نسخه‌ها و ردیف‌های تازه را بررسی کردم').check();
    await page.getByLabel('تأیید اتصال').check();
    await page.getByRole('button', { name: 'اعتبارسنجی تنظیمات' }).click();
    await page.getByText('اعتبارسنجی کامل شد').waitFor();
    assert.equal(request.datasetRevisionId, 'data-new'); assert.equal(request.documentRevisionId, 'doc-new');
    console.log('PASS: original and latest revisions, renamed heading and explicit confirmation');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
