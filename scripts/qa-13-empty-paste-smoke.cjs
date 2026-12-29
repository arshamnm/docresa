const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    for (const headers of [false, true]) {
      const page = await browser.newPage();
      const id = '10000000-0000-4000-a000-000000000013';
      const data = { schemaVersion: 1, columns: [{ id: 'a', header: 'نام' }], rows: [] };
      await page.route(`**/api/v1/datasets/${id}`, route => route.fulfill({ json: { id, name: 'جدول', version: 1, eTag: 'v1', data } }));
      await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
      await page.route(`**/api/v1/datasets/${id}/revisions`, route => route.fulfill({ json: { eTag: 'v2' } }));
      await page.goto(`http://127.0.0.1:3000/workspace/datasets/${id}`);
      await page.getByLabel('داده‌های چسباندنی').fill((headers ? 'نام\tکد\n' : '') + 'سارا\t00125\nAli علی\t00002');
      if (headers) await page.getByRole('checkbox').check();
      await page.getByRole('button', { name: 'چسباندن در جدول' }).click();
      const cell = (r,c) => page.locator(`[data-cell="${r}:${c}"]`);
      await cell(0,0).waitFor(); assert.equal(await cell(0,1).inputValue(), '00125');
      await page.keyboard.press('Control+z'); await page.getByLabel('داده‌های چسباندنی').waitFor();
      await page.getByRole('button', { name: 'ازنو' }).click(); await cell(1,1).waitFor();
      await cell(1,1).focus(); await page.keyboard.press('Enter');
      await cell(2,1).waitFor(); assert.equal(await page.evaluate(() => document.activeElement.dataset.cell), '2:1');
      await page.close();
    }
    console.log('PASS: empty paste with/without headings, mixed text, leading zeros, undo/redo and Enter');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
