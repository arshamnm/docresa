const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage(); let creates = 0;
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/documents', route => { creates++; return route.fulfill({ json: { id: '10000000-0000-4000-a000-000000000009' } }); });
    for (const width of [320,390,768,1000,1001]) {
      await page.setViewportSize({ width, height: 844 });
      await page.goto('http://127.0.0.1:3000/workspace/documents/new');
      assert.equal(await page.getByText('ویرایشگر به نمایشگر بزرگ‌تر از ۱۰۰۰ پیکسل نیاز دارد.', { exact: false }).isVisible(), width <= 1000);
      assert.equal(await page.getByRole('button', { name: 'ذخیره برای ویرایش روی رایانه' }).isVisible(), width <= 1000);
    }
    await page.setViewportSize({ width: 390, height: 844 });
    await page.getByRole('link', { name: 'انصراف' }).click(); await page.waitForURL('**/workspace'); assert.equal(creates, 0);
    await page.goto('http://127.0.0.1:3000/workspace/documents/new');
    await page.getByLabel('عنوان سند').fill('گواهی');
    await page.getByRole('button', { name: 'ذخیره برای ویرایش روی رایانه' }).click();
    await page.waitForURL('**/workspace'); assert.equal(creates, 1);
    console.log('PASS: breakpoint, pre-creation notice, cancel and save for desktop');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
