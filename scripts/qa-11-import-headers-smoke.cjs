const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    const id = '10000000-0000-4000-a000-000000000011';
    const session = { id, version: 1, fileName: 'test.csv', worksheets: [], report: { entries: [{ code: 'duplicate_header', severity: 'error', fileRow: 1 }] } };
    const table = { schemaVersion: 1, columns: [{ id: 'a', header: 'name' }, { id: 'b', header: 'name' }], rows: [['Sara','00125']] };
    let saved;
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/datasets?**', route => route.fulfill({ json: { items: [] } }));
    await page.route('**/api/v1/dataset-imports?**', route => route.fulfill({ json: session }));
    await page.route(`**/api/v1/dataset-imports/${id}/parse`, route => route.fulfill({ json: session }));
    await page.route(`**/api/v1/dataset-imports/${id}/preview`, route => route.fulfill({ json: table }));
    await page.route(`**/api/v1/dataset-imports/${id}/commit`, route => { saved = route.request().postDataJSON().data; return route.fulfill({ json: { datasetId: id } }); });
    await page.goto('http://127.0.0.1:3000/workspace/datasets/new');
    await page.locator('input[type=file]').setInputFiles({ name: 'test.csv', mimeType: 'text/csv', buffer: Buffer.from('name,name\nSara,00125') });
    await page.getByRole('button', { name: 'بارگذاری و بررسی' }).click();
    await page.getByRole('button', { name: 'نمایش پیش‌نمایش' }).click();
    const header = page.locator('#import-header-1'), save = page.getByRole('button', { name: 'ذخیرهٔ مجموعه‌داده' });
    await header.waitFor(); assert.equal(await save.isDisabled(), true);
    await header.fill('code'); assert.equal(await page.getByText('نام ستون‌ها تکراری است', { exact: false }).count(), 0); assert.equal(await save.isEnabled(), true);
    await header.fill('name'); assert.equal(await save.isDisabled(), true);
    await header.fill('code'); await header.press('Tab');
    await save.click(); assert.equal(saved.rows[0][1], '00125');
    console.log('PASS: duplicate warnings clear and return, save is guarded, leading zeros preserved');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
