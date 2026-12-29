const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    const id = '10000000-0000-4000-a000-000000000008', variable = { id: 'var1', key: 'name', label: 'نام گیرنده', required: false, defaultValue: 'نمونه' };
    const doc = { id, title: 'گواهی', currentRevisionId: id, design: { elements: [{ kind: 'text', segments: [{ kind: 'variable', variableId: 'var1' }] }], variables: [variable] } };
    const data = { id, name: 'نام‌ها', currentRevisionId: id, data: { columns: [{ id: 'col1', header: 'name' }], rows: [['سارا'], ['علی']] } };
    await page.route('**/api/v1/documents?**', route => route.fulfill({ json: { items: [doc] } }));
    await page.route(`**/api/v1/documents/${id}`, route => route.fulfill({ json: doc }));
    await page.route('**/api/v1/datasets?**', route => route.fulfill({ json: { items: [data] } }));
    await page.route(`**/api/v1/datasets/${id}`, route => route.fulfill({ json: data }));
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/generation/validate', route => route.fulfill({ json: { canGenerate: true, selectedRows: 2, validRows: 2, errorCount: 0, warningCodes: ['default_substitution'], diagnostics: [0,1].map(rowIndex => ({ code: 'default_substitution', variableId: 'var1', rowIndex })), aggregateCounts: [], layoutValidation: 'previewed_rows_only' } }));
    await page.goto(`http://127.0.0.1:3000/workspace/generation?documentId=${id}&datasetId=${id}`);
    const validate = page.getByRole('button', { name: 'اعتبارسنجی تنظیمات' });
    await page.getByText('برای ادامه، اتصال نام گیرنده را تأیید کنید.').waitFor();
    assert.equal(await validate.isDisabled(), true);
    await page.getByLabel('تأیید اتصال').check(); await validate.click();
    await page.getByText('اعتبارسنجی کامل شد').waitFor();
    assert.equal(await page.locator('.generation-diagnostics li').count(), 1);
    console.log('PASS: validation explains mapping approval and groups repeated warnings');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
