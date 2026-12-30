const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
const design = require('../config/document-templates.json')[0].design;
const id = '10000000-0000-4000-a000-000000000001';
const datasetId = '10000000-0000-4000-a000-000000000002';
const batchId = '10000000-0000-4000-a000-000000000003';
const doc = { id, title: 'گواهی', design, currentRevisionId: id };
const dataset = { id: datasetId, name: 'شرکت‌کنندگان', currentRevisionId: datasetId,
  data: { schemaVersion: 1, columns: [{ id: 'name', header: 'نام' }], rows: [['مریم'], ['محمدرضا احمدی']] } };

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
    let submitted = 0, polls = 0;
    await page.route('**/auth/csrf', r => r.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/**', r => {
      const url = new URL(r.request().url()), p = url.pathname;
      if (p === '/api/v1/documents') return r.fulfill({ json: { items: [doc] } });
      if (p === '/api/v1/documents/' + id) return r.fulfill({ json: doc });
      if (p === '/api/v1/datasets') return r.fulfill({ json: { items: [dataset] } });
      if (p === '/api/v1/datasets/' + datasetId) return r.fulfill({ json: dataset });
      if (p === '/api/v1/generation/validate') return r.fulfill({ json: { canGenerate: true, selectedRows: 1, validRows: 1, errorCount: 0, warningCodes: [], diagnostics: [], aggregateCounts: [] } });
      if (p === '/api/v1/batches' && r.request().method() === 'POST') { submitted++; return r.fulfill({ status: 201, json: { id: batchId } }); }
      if (p === '/api/v1/batches/' + batchId) {
        polls++;
        return r.fulfill({ json: { status: polls > 1 ? 'completed' : 'running', requestedCount: 1, succeededCount: polls > 1 ? 1 : 0, failedCount: 0, canceledCount: 0, artifactExpiresAt: new Date(Date.now() + 60000).toISOString() } });
      }
      if (p.endsWith('/items')) return r.fulfill({ json: [{ rowIndex: 0, outputName: 'file.pdf', status: polls > 1 ? 'succeeded' : 'running' }] });
      return r.fulfill({ status: 404 });
    });
    await page.goto('http://127.0.0.1:3000/workspace/generation?documentId=' + id);
    await page.getByRole('heading', { name: 'تنظیم داده‌ها' }).waitFor();
    await page.getByRole('navigation', { name: 'مراحل تولید' }).getByText('پردازش', { exact: true }).waitFor();
    await page.locator('.wizard-paper svg').waitFor();
    assert.equal(await page.locator('.side-nav').count(), 0);
    await page.locator('.wizard-data select').selectOption(datasetId);
    await page.getByRole('button', { name: 'ادامه به تنظیم پردازش' }).click();
    await page.getByRole('img', { name: 'پیش‌نمایش ردیف 2' }).waitFor();
    assert.equal(await page.locator('.generation-preview-controls').count(), 0);
    // This fixture has no document variables.
    await page.getByRole('button', { name: 'ادامه به پردازش' }).click();
    await page.getByRole('button', { name: 'ادامه و شروع تولید' }).click();
    await page.getByRole('button', { name: 'دانلود ZIP' }).waitFor();
    assert.equal(submitted, 1);
    assert.ok(polls >= 2);
    assert.equal(await page.locator('.wizard-job-icon.succeeded').count(), 1);
    console.log('PASS: fullscreen preview, dataset, validation, submission, polling and ZIP availability');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
