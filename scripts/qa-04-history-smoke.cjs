const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const results = [];
    for (const timezoneId of ['UTC', 'America/New_York']) {
      const page = await browser.newPage({ timezoneId });
      const id = '10000000-0000-4000-a000-000000000004';
      let status = 'queued', version = 1;
      await page.route('**/api/v1/batches?**', route => route.fulfill({ json: [{ id, status, version, requestedCount: 2, succeededCount: status === 'queued' ? 0 : 2, failedCount: 0, canceledCount: 0, artifactExpiresAt: status === 'queued' ? '0001-01-01T00:00:00Z' : '2099-06-01T12:00:00Z' }] }));
      await page.route(`**/api/v1/batches/${id}/items`, route => route.fulfill({ json: [0,1].map(rowIndex => ({ rowIndex, outputName: `row${rowIndex}`, status: status === 'queued' ? 'pending' : 'succeeded' })) }));
      await page.goto(`http://127.0.0.1:3000/workspace/batches?batchId=${id}`);
      await page.getByText('row0 — در انتظار').waitFor();
      assert.equal(await page.getByText(/مهلت دریافت/).count(), 0);
      status = 'completed'; version++;
      await page.getByText('row0 — موفق').waitFor({ timeout: 10000 });
      results.push(await page.getByText(/مهلت دریافت تا/).innerText());
      assert.equal(await page.getByRole('button', { name: /گواهی در یک فایل ZIP/ }).count(), 1);
      await page.close();
    }
    assert.equal(results[0], results[1]);
    console.log('PASS: no placeholder expiry, live row refresh and consistent Tehran deadlines in two zones');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
