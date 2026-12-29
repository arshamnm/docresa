const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    const docId = '10000000-0000-4000-a000-000000000003', dataId = '20000000-0000-4000-a000-000000000003';
    const doc = { id: docId, title: 'گواهی', currentRevisionId: docId, design: { elements: [], variables: [] } };
    const data = { id: dataId, name: 'دریافت‌کنندگان', currentRevisionId: dataId, eTag: '"v1"', data: { schemaVersion: 1, columns: [], rows: [] } };
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/documents?**', route => route.fulfill({ json: { items: [doc] } }));
    await page.route(`**/api/v1/documents/${docId}`, route => route.fulfill({ json: doc }));
    await page.route('**/api/v1/datasets?**', route => route.fulfill({ json: { items: [] } }));
    await page.route('**/api/v1/datasets', route => route.fulfill({ json: data }));
    await page.route(`**/api/v1/datasets/${dataId}`, route => route.fulfill({ json: data }));
    await page.route(`**/api/v1/datasets/${dataId}/revisions`, route => { data.data = route.request().postDataJSON().data; return route.fulfill({ json: { eTag: '"v2"' } }); });
    await page.goto(`http://127.0.0.1:3000/workspace/generation?documentId=${docId}`);
    await page.getByRole('button', { name: 'چسباندن داده‌ها' }).click();
    await page.getByRole('button', { name: 'لغو' }).click();
    assert.equal(await page.locator('.generation-selects select').first().inputValue(), docId);
    assert.ok((await page.getByRole('link', { name: 'وارد کردن فایل' }).getAttribute('href')).includes(docId));
    await page.getByRole('button', { name: 'چسباندن داده‌ها' }).click();
    await page.getByLabel('نام مجموعه‌داده').fill(data.name);
    await page.getByLabel('داده‌های صفحه‌گسترده').fill('field_1\nسارا\nعلی');
    await page.getByRole('button', { name: 'ساخت و انتخاب' }).click();
    await page.waitForFunction(id => document.querySelectorAll('select')[1]?.value === id, dataId);
    assert.equal(await page.locator('.generation-selects select').first().inputValue(), docId);
    assert.deepEqual(data.data.rows, [['سارا'], ['علی']]);
    console.log('PASS: cancel preserves document; paste creates and selects recipients with both names');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
