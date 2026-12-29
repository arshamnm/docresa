const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    let calls = 0, status = 'queued', fail = false, concurrent = 0, maxConcurrent = 0;
    const job = { id: '10000000-0000-4000-a000-000000000018', documentTitle: 'گواهی', format: 'pdf', requestedCount: 1, succeededCount: 0, failedCount: 0, canceledCount: 0 };
    await page.route('**/api/v1/batches?**', async route => {
      calls++; concurrent++; maxConcurrent = Math.max(maxConcurrent, concurrent);
      await new Promise(resolve => setTimeout(resolve, 80)); concurrent--;
      return route.fulfill(fail ? { status: 500 } : { json: { items: [{ ...job, status, succeededCount: status === 'completed' ? 1 : 0 }], nextCursor: null } });
    });
    await page.goto('http://127.0.0.1:3000/workspace/batches');
    await page.getByText('در صف', { exact: false }).first().waitFor();
    const initial = calls; status = 'completed';
    await page.getByText('تکمیل شد', { exact: false }).first().waitFor({ timeout: 10000 });
    const terminal = calls; assert.ok(terminal > initial);
    await page.waitForTimeout(4700); assert.equal(calls, terminal);
    await page.evaluate(() => { Object.defineProperty(document, 'visibilityState', { configurable: true, value: 'hidden' }); document.dispatchEvent(new Event('visibilitychange')); });
    await page.waitForTimeout(4300); assert.equal(calls, terminal);
    fail = true;
    await page.evaluate(() => { Object.defineProperty(document, 'visibilityState', { configurable: true, value: 'visible' }); document.dispatchEvent(new Event('visibilitychange')); });
    await page.getByText(/بارگیری تاریخچهٔ تولید انجام نشد/).waitFor();
    fail = false; status = 'running';
    await page.evaluate(() => window.dispatchEvent(new Event('online')));
    await page.getByText('در حال تولید', { exact: false }).first().waitFor();
    await page.getByRole('button', { name: 'تازه‌سازی تاریخچه' }).click();
    assert.equal(maxConcurrent, 1);
    console.log(JSON.stringify({ initial, activeRequests: terminal - initial, idleRequests: 0, hiddenRequests: 0, total: calls, maxConcurrent }));
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
