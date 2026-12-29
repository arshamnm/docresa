const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage(); let count = 0;
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/design-imports/upload?**', route => {
      count++;
      return route.fulfill({ json: { id: '10000000-0000-4000-a000-000000000007', state: count === 1 ? 'failed' : 'needs_review', version: 1, errorCode: count === 1 ? 'svg_text_requires_outline' : null, reportJson: '{}' } });
    });
    await page.route('**/api/v1/design-imports/*/preview', route => route.fulfill({ json: { page: { width: 210, height: 297 }, elements: [] } }));
    await page.goto('http://127.0.0.1:3000/workspace/imports/new');
    await page.getByLabel('عنوان سند').fill('گواهی');
    const file = page.locator('input[type=file]');
    await file.setInputFiles({ name: 'live.svg', mimeType: 'image/svg+xml', buffer: Buffer.from('<svg/>') });
    await page.getByRole('button', { name: 'بارگذاری و ادامه' }).click();
    await page.getByText(/متن‌های فایل SVG را در نرم‌افزار/).waitFor();
    await page.getByRole('button', { name: 'انتخاب فایل دیگر' }).click();
    assert.equal(await page.getByLabel('عنوان سند').inputValue(), 'گواهی');
    await file.setInputFiles({ name: 'outlined.svg', mimeType: 'image/svg+xml', buffer: Buffer.from('<svg/>') });
    await page.getByRole('button', { name: 'بارگذاری و ادامه' }).click();
    await page.getByRole('heading', { name: 'پیش‌نمایش سند' }).waitFor();
    console.log('PASS: persistent SVG remedy, retry, preserved title and preview');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
