const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
const catalog = require('../config/document-templates.json');

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
    const offsets = [];
    let copied;
    const id = '10000000-0000-4000-a000-000000000053';
    await page.route('**/api/v1/documents?*', route => route.fulfill({ json: { items: [], nextCursor: null } }));
    await page.route('**/api/v1/document-templates?*', route => {
      const params = new URL(route.request().url()).searchParams;
      const offset = Number(params.get('offset')), limit = Number(params.get('limit'));
      offsets.push(offset);
      const matches = catalog.filter(item => item.title.includes(params.get('search') || ''));
      return route.fulfill({ json: { items: matches.slice(offset, offset + limit), nextOffset: offset + limit < matches.length ? offset + limit : null } });
    });
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/documents/from-template', route => {
      copied = route.request().postDataJSON().templateId;
      return route.fulfill({ status: 201, json: { id } });
    });
    await page.route(`**/api/v1/documents/${id}`, route => route.fulfill({ json: { id, title: catalog[0].title, currentRevisionId: id, eTag: 'v1', design: catalog[0].design } }));
    await page.goto('http://127.0.0.1:3000/workspace', { timeout: 90000 });
    await page.getByRole('button', { name: catalog[0].title, exact: true }).click();
    let preview = page.getByRole('dialog', { name: catalog[0].title });
    await preview.locator('svg').waitFor();
    await preview.getByRole('button', { name: 'بستن' }).click();
    await page.getByRole('button', { name: 'بیشتر', exact: true }).click();
    const market = page.getByRole('dialog', { name: 'بازارچه قالب‌ها' });
    await market.getByRole('button', { name: catalog[0].title, exact: true }).waitFor();
    await market.locator('.market-scroll').evaluate(el => { el.scrollTop = el.scrollHeight; });
    await page.waitForFunction(() => document.querySelectorAll('.market-grid .template-tile').length > 12);
    assert.ok(offsets.includes(12));
    await market.getByLabel('جست‌وجوی قالب').fill(catalog[2].title);
    await market.getByRole('button', { name: catalog[2].title, exact: true }).waitFor();
    await market.getByRole('button', { name: catalog[2].title, exact: true }).click();
    preview = page.getByRole('dialog', { name: catalog[2].title });
    await preview.getByRole('button', { name: 'انتخاب' }).click();
    await page.waitForURL(`**/workspace/generation?documentId=${id}`);
    assert.equal(copied, catalog[2].id);
    console.log('PASS: featured preview, marketplace lazy loading, search, selection and editor navigation');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
