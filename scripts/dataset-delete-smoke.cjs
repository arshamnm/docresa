const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    const ids = ['10000000-0000-4000-a000-000000000071', '10000000-0000-4000-a000-000000000072'];
    const datasets = ids.map((id, i) => ({ id, name: `جدول ${i + 1}`, eTag: '"v1"', version: 1, currentRevisionId: id,
      updatedAt: '2026-12-30T10:00:00Z', data: { schemaVersion: 1, columns: [{ id: 'column', header: 'نام' }], rows: [['مریم']] } }));
    let conflict = true, saves = 0;
    const deletes = [];
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/datasets?*', route => route.fulfill({ json: { items: datasets, nextCursor: null } }));
    await page.route('**/api/v1/datasets/**', route => {
      const request = route.request(), id = new URL(request.url()).pathname.split('/').at(-1);
      const dataset = datasets.find(item => item.id === id);
      if (!dataset) { saves++; return route.fulfill({ status: 500 }); }
      if (request.method() === 'DELETE') {
        deletes.push([id, request.headers()['if-match']]);
        if (conflict) { conflict = false; dataset.eTag = '"v2"'; return route.fulfill({ status: 412 }); }
        datasets.splice(datasets.indexOf(dataset), 1); return route.fulfill({ status: 204 });
      }
      return route.fulfill({ json: dataset });
    });
    await page.goto('http://127.0.0.1:3000/workspace/datasets');
    await page.getByRole('button', { name: 'حذف جدول 1' }).click();
    let dialog = page.getByRole('dialog', { name: 'حذف مجموعه‌داده؟' });
    await dialog.waitFor(); await page.keyboard.press('Escape');
    assert.equal(await dialog.count(), 0); assert.equal(deletes.length, 0);
    await page.getByRole('button', { name: 'حذف جدول 1' }).click();
    await dialog.getByRole('button', { name: 'حذف مجموعه‌داده' }).click();
    await page.getByRole('alert').waitFor();
    await page.getByRole('button', { name: 'حذف جدول 1' }).click();
    await dialog.getByRole('button', { name: 'حذف مجموعه‌داده' }).click();
    await page.getByRole('button', { name: 'حذف جدول 1' }).waitFor({ state: 'detached' });
    assert.deepEqual(deletes.slice(0, 2), [[ids[0], '"v1"'], [ids[0], '"v2"']]);
    await page.getByRole('link', { name: 'جدول 2' }).click();
    await page.locator('input[data-cell="0:0"]').fill('تغییر');
    await page.getByRole('button', { name: 'حذف مجموعه‌داده' }).click();
    await dialog.getByText('تغییرهای ذخیره‌نشده نیز از دست می‌روند.').waitFor();
    await page.waitForTimeout(2000); assert.equal(saves, 0);
    await dialog.getByRole('button', { name: 'حذف مجموعه‌داده' }).click();
    await page.waitForURL('**/workspace/datasets');
    assert.deepEqual(deletes[2], [ids[1], '"v1"']);
    console.log('PASS: dataset deletion, confirmation, conflict refresh and editor autosave protection');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
