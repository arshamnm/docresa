const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    const docId = '10000000-0000-4000-a000-000000000014', dataId = '20000000-0000-4000-a000-000000000014';
    const doc = { id: docId, title: 'گواهی حضور', currentRevisionId: docId, eTag: 'v1', design: { schemaVersion: 1, page: { width: 210, height: 297, unit: 'mm', background: { kind: 'color', color: '#ffffff' } }, elements: [], variables: [], guides: [] } };
    const data = { id: dataId, name: 'نام دریافت‌کنندگان', currentRevisionId: dataId, eTag: 'v1', data: { schemaVersion: 1, columns: [], rows: [] } };
    let savedDesign;
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/documents', route => route.fulfill({ json: doc }));
    await page.route(`**/api/v1/documents/${docId}`, route => route.fulfill({ json: doc }));
    await page.route(`**/api/v1/documents/${docId}/revisions`, route => { savedDesign = route.request().postDataJSON().design; return route.fulfill({ json: { revisionId: docId, eTag: 'v2' } }); });
    await page.route('**/api/v1/datasets?**', route => route.fulfill({ json: { items: [] } }));
    await page.route('**/api/v1/datasets', route => route.fulfill({ json: data }));
    await page.route(`**/api/v1/datasets/${dataId}/revisions`, route => { data.data = route.request().postDataJSON().data; return route.fulfill({ json: { eTag: 'v2' } }); });
    await page.goto('http://127.0.0.1:3000/workspace/first-certificate');
    await page.getByRole('button', { name: 'نمونهٔ A4' }).click();
    await page.getByLabel('از اکسل بچسبانید').fill('سارا\nعلی');
    await page.getByRole('button', { name: 'ثبت نام‌ها' }).click();
    await page.getByText('نام ردیف نخست سارا').waitFor();
    await page.locator('input[type=range]').first().fill('65');
    await page.getByRole('button', { name: 'ذخیره و بررسی' }).click();
    await page.getByRole('heading', { name: '۴. بررسی گواهی' }).waitFor();
    assert.deepEqual(data.data.rows, [['سارا'], ['علی']]);
    assert.equal(savedDesign.variables[0].label, 'نام گیرنده');
    assert.ok(savedDesign.elements.some(element => element.segments?.some(segment => segment.kind === 'variable')));
    await page.getByRole('button', { name: 'ادامه به تنظیم تولید' }).click();
    await page.waitForURL(`**/workspace/generation?documentId=${docId}&datasetId=${dataId}`);
    console.log('PASS: example, two names, positioned variable, saved review and generation handoff');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
