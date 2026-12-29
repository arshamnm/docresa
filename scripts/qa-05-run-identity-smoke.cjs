const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ acceptDownloads: true });
    const batches = ['pdf','png','jpeg'].map((format, i) => ({ id: `10000000-0000-4000-a000-00000000000${i}`, format, documentTitle: 'گواهی QA', datasetName: 'نام‌ها', submittedAt: '2026-12-29T12:00:00Z', requestedCount: 2, succeededCount: i === 2 ? 0 : 2, failedCount: 0, canceledCount: 0, status: i === 2 ? 'queued' : 'completed', artifactExpiresAt: i === 2 ? null : '2099-06-01T12:00:00Z' }));
    await page.route('**/api/v1/batches?**', route => route.fulfill({ json: batches }));
    await page.route(`**/api/v1/batches/${batches[0].id}/artifact`, route => route.fulfill({ contentType: 'application/zip', headers: { 'content-disposition': `attachment; filename*=UTF-8''${encodeURIComponent('گواهی-QA-000000000000.zip')}` }, body: 'zip-test' }));
    await page.goto('http://127.0.0.1:3000/workspace/batches');
    for (const format of ['PDF','PNG','JPEG']) await page.getByRole('heading', { name: `گواهی QA · ${format}` }).waitFor();
    const card = page.locator('section.setup-card').filter({ hasText: 'PDF' });
    const download = page.waitForEvent('download');
    await card.getByRole('button', { name: /گواهی در یک فایل ZIP/ }).click();
    assert.equal((await download).suggestedFilename(), 'گواهی-QA-000000000000.zip');
    assert.equal(await page.getByRole('button', { name: /گواهی در یک فایل ZIP/ }).count(), 2);
    console.log('PASS: distinct formats and selected-run download filename while another run is queued');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
