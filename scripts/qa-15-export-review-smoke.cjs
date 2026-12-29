const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    const id = '10000000-0000-4000-a000-000000000015', variableId = '20000000-0000-4000-a000-000000000015';
    const doc = { id, title: 'گواهی', currentRevisionId: id, design: { schemaVersion: 1, page: { width: 210, height: 297, unit: 'mm', background: { kind: 'color', color: '#ffffff' } },
      variables: [{ id: variableId, key: 'name', label: 'نام', required: true, defaultValue: null }], guides: [], elements: [{ id: '30000000-0000-4000-a000-000000000015', kind: 'text', name: 'نام', visible: true, locked: false, opacity: 1, width: 300, height: 70, transform: [1,0,0,1,20,20], segments: [{ kind: 'variable', variableId }], fontId: 'vazirmatn', fontSize: 28, fontWeight: 400, color: '#000000', alignment: 'center', direction: 'auto', lineHeight: 1.3, wrap: 'word', overflow: 'clip' }] } };
    const data = { id, name: 'نام‌ها', currentRevisionId: id, data: { schemaVersion: 1, columns: [{ id: 'col', header: 'name' }], rows: [['سارا'], ['علی QA Long Name'], ['علی']] } };
    let submitted;
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/documents?**', route => route.fulfill({ json: { items: [doc] } }));
    await page.route(`**/api/v1/documents/${id}`, route => route.fulfill({ json: doc }));
    await page.route('**/api/v1/datasets?**', route => route.fulfill({ json: { items: [data] } }));
    await page.route(`**/api/v1/datasets/${id}`, route => route.fulfill({ json: data }));
    await page.route('**/api/v1/generation/validate', route => route.fulfill({ json: { canGenerate: true, selectedRows: 3, validRows: 3, errorCount: 0, warningCodes: [], diagnostics: [], aggregateCounts: [], layoutValidation: 'previewed_rows_only' } }));
    await page.route('**/api/v1/batches', route => { submitted = route.request().postDataJSON(); return route.fulfill({ json: { id } }); });
    await page.goto(`http://127.0.0.1:3000/workspace/generation?documentId=${id}&datasetId=${id}`);
    await page.getByRole('button', { name: 'طولانی‌ترین نام' }).click();
    assert.equal(await page.locator('.generation-preview-controls select').inputValue(), '1');
    await page.getByLabel('تأیید اتصال').check();
    await page.getByLabel('قالب', { exact: true }).selectOption('png');
    await page.getByRole('button', { name: 'اعتبارسنجی تنظیمات' }).click();
    await page.getByRole('button', { name: 'ساخت ۳ فایل PNG' }).click();
    await page.waitForURL('**/workspace/batches?batchId=*');
    assert.equal(submitted.output.format, 'png');
    console.log('PASS: longest-row preview, format-aware count and single submission');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
