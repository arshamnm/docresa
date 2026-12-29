const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    const jobs = Array.from({ length: 51 }, (_, i) => ({ id: `10000000-0000-4000-a000-${String(i).padStart(12,'0')}`, documentTitle: i === 50 ? 'قدیمی' : 'گواهی', datasetName: 'نام‌ها', format: 'pdf', status: 'completed', requestedCount: 1, succeededCount: 1, failedCount: 0, canceledCount: 0, artifactExpiresAt: '2001-01-01T00:00:00Z' }));
    await page.route('**/api/v1/batches?**', route => {
      const query = new URL(route.request().url()).searchParams;
      const filtered = jobs.filter(job => (!query.get('document') || job.documentTitle.includes(query.get('document'))) && (!query.get('dataset') || job.datasetName.includes(query.get('dataset'))) && (!query.get('format') || job.format === query.get('format')));
      const offset = Number(query.get('cursor') || 0);
      return route.fulfill({ json: { items: filtered.slice(offset, offset+50), nextCursor: offset+50 < filtered.length ? String(offset+50) : null } });
    });
    await page.goto('http://127.0.0.1:3000/workspace/batches');
    await page.getByRole('button', { name: 'نمایش اجراهای بیشتر' }).click();
    await page.getByRole('heading', { name: 'قدیمی · PDF' }).waitFor();
    assert.equal(await page.locator('section.setup-card').count(), 51);
    await page.getByLabel('نام سند').fill('قدیمی'); await page.getByLabel('نام مجموعه‌داده').fill('نام‌ها');
    await page.locator('form select').selectOption('pdf'); await page.getByRole('button', { name: 'جست‌وجو' }).click();
    await page.getByRole('heading', { name: 'قدیمی · PDF' }).waitFor();
    assert.ok(page.url().includes('format=pdf'));
    await page.getByText(/مهلت دریافت در/).waitFor();
    await page.getByRole('link', { name: /تنظیم اجرای تازه/ }).click();
    await page.waitForURL('**/workspace/generation?rerunBatchId=*');
    await page.goBack(); await page.getByRole('heading', { name: 'قدیمی · PDF' }).waitFor();
    assert.equal(await page.getByLabel('نام سند').inputValue(), 'قدیمی');
    await page.getByRole('button', { name: 'پاک‌کردن فیلترها' }).click();
    await page.getByRole('button', { name: 'نمایش اجراهای بیشتر' }).waitFor();
    console.log('PASS: 51 retained jobs, combined filters, URL state, clear and expired state');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
