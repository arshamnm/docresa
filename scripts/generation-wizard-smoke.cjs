const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
const design = require('../config/document-templates.json')[0].design;
const id = '10000000-0000-4000-a000-000000000001';
const datasetId = '10000000-0000-4000-a000-000000000002';
const batchId = '10000000-0000-4000-a000-000000000003';
const doc = { id, title: 'گواهی', design, currentRevisionId: id };
const dataset = { id: datasetId, name: 'شرکت‌کنندگان', currentRevisionId: datasetId,
  data: { schemaVersion: 1, columns: [{ id: 'name', header: 'نام' }], rows: [['مریم'], ['محمدرضا احمدی']] } };

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
    let submitted = 0, polls = 0, validatedBody;
    await page.route('**/auth/csrf', r => r.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/**', r => {
      const url = new URL(r.request().url()), p = url.pathname;
      if (p === '/api/v1/documents') return r.fulfill({ json: { items: [doc] } });
      if (p === '/api/v1/documents/' + id) return r.fulfill({ json: doc });
      if (p === '/api/v1/datasets') return r.fulfill({ json: { items: [dataset] } });
      if (p === '/api/v1/datasets/' + datasetId) return r.fulfill({ json: dataset });
      if (p === '/api/v1/generation/validate') { validatedBody = r.request().postDataJSON(); return r.fulfill({ json: { canGenerate: true, selectedRows: 1, validRows: 1, errorCount: 0, warningCodes: [], diagnostics: [], aggregateCounts: [] } }); }
      if (p === '/api/v1/batches' && r.request().method() === 'POST') { submitted++; return r.fulfill({ status: 201, json: { id: batchId } }); }
      if (p === '/api/v1/batches/' + batchId) {
        polls++;
        return r.fulfill({ json: { status: polls > 1 ? 'completed' : 'running', requestedCount: 1, succeededCount: polls > 1 ? 1 : 0, failedCount: 0, canceledCount: 0, artifactExpiresAt: new Date(Date.now() + 60000).toISOString() } });
      }
      if (p.endsWith('/items')) return r.fulfill({ json: [{ rowIndex: 0, outputName: 'file.pdf', status: polls > 1 ? 'succeeded' : 'running' }] });
      return r.fulfill({ status: 404 });
    });
    await page.goto('http://127.0.0.1:3000/workspace/generation?documentId=' + id);
    await page.getByRole('heading', { name: 'تنظیم داده‌ها' }).waitFor();
    await page.getByRole('navigation', { name: 'مراحل تولید' }).getByText('پردازش', { exact: true }).waitFor();
    await page.locator('.wizard-paper svg').waitFor();
    assert.equal(await page.locator('.side-nav').count(), 0);
    const panel = page.locator('.wizard-panel');
    async function selectDataset() {
      const picker = panel.getByRole('combobox', { name: 'جست‌وجو و انتخاب مجموعه‌داده' });
      await picker.fill(dataset.name);
      await panel.getByRole('option', { name: /شرکت‌کنندگان/ }).click();
      await panel.getByRole('table').waitFor();
    }
    const stage = page.locator('.wizard-stage');
    const theme = await page.locator('html').getAttribute('data-theme');
    await page.locator('html').evaluate(el => { el.dataset.theme = 'light'; });
    assert.equal(await stage.evaluate(el => getComputedStyle(el).backgroundColor), 'rgb(229, 234, 237)');
    await page.locator('html').evaluate(el => { el.dataset.theme = 'dark'; });
    assert.equal(await stage.evaluate(el => getComputedStyle(el).backgroundColor), 'rgb(34, 39, 43)');
    await page.locator('html').evaluate((el, value) => { if (value) el.dataset.theme = value; else delete el.dataset.theme; }, theme);
    async function assertPreviewFits(selector) {
      const canvas = await stage.boundingBox(), settings = await panel.boundingBox();
      const paper = await page.locator(selector).boundingBox();
      assert.ok(canvas && settings && paper);
      const right = settings.y <= canvas.y + 1 ? settings.x : canvas.x + canvas.width;
      assert.ok(paper.x >= canvas.x + 12 && paper.x + paper.width <= right - 12 &&
        paper.y >= canvas.y + 12 && paper.y + paper.height <= canvas.y + canvas.height - 12,
        `Preview outside visible canvas: ${JSON.stringify({ canvas, settings, paper })}`);
    }
    await page.locator('.wizard-paper svg').waitFor();
    await assertPreviewFits('.wizard-paper svg');
    await selectDataset();
    const rows = panel.getByRole('table');
    assert.equal(await rows.getByRole('checkbox', { checked: true }).count(), 2);
    await panel.getByRole('button', { name: 'لغو انتخاب همه' }).click();
    assert.equal(await rows.getByRole('checkbox', { checked: true }).count(), 0);
    await panel.getByRole('button', { name: 'انتخاب همه' }).click();
    await rows.getByRole('checkbox').first().uncheck();
    await panel.getByRole('link', { name: 'ویرایش داده‌ها' }).click();
    await page.waitForURL(`**/workspace/datasets/${datasetId}*`);
    await page.getByRole('link', { name: 'بازگشت به تولید' }).click();
    await panel.getByRole('table').waitFor();
    assert.equal(await panel.getByRole('table').getByRole('checkbox').first().isChecked(), false);
    assert.equal(await panel.getByRole('table').getByRole('checkbox').nth(1).isChecked(), true);
    const panelBox = await panel.boundingBox(), stageBox = await stage.boundingBox();
    assert.ok(panelBox && stageBox && panelBox.x > stageBox.x && panelBox.y === stageBox.y);
    assert.ok(Math.abs(panelBox.width - 683) < 2);
    const rotation = await page.locator('.wizard-editable-preview').evaluate(el => getComputedStyle(el).transform);
    assert.ok(rotation.startsWith('matrix(0.996'));
    const edit = page.getByRole('link', { name: 'ویرایش سند' });
    await page.locator('.wizard-editable-preview').hover();
    await page.waitForFunction(el => getComputedStyle(el).opacity === '1', await edit.elementHandle());
    if (process.env.WIZARD_SCREENSHOT_DIR) await page.screenshot({ path: path.join(process.env.WIZARD_SCREENSHOT_DIR, 'step2.png') });
    await page.setViewportSize({ width: 390, height: 780 });
    await assertPreviewFits('.wizard-paper svg');
    const mobilePanel = await panel.boundingBox(), mobileStage = await stage.boundingBox();
    assert.ok(mobilePanel && mobileStage && mobilePanel.y > mobileStage.y);
    const mobileFooter = await page.locator('.wizard-panel-footer').boundingBox();
    assert.ok(mobileFooter && mobileFooter.y + mobileFooter.height <= 781);
    await page.setViewportSize({ width: 1366, height: 768 });
    await page.setViewportSize({ width: 1024, height: 600 });
    await assertPreviewFits('.wizard-paper svg');
    await page.setViewportSize({ width: 1366, height: 768 });
    await page.getByRole('button', { name: 'ادامه به تنظیم پردازش' }).click();
    await page.getByRole('img', { name: 'پیش‌نمایش ردیف 2' }).waitFor();
    await page.locator('.generation-preview svg').waitFor();
    await assertPreviewFits('.generation-preview svg');
    assert.equal(await page.locator('.wizard-preview-caption').count(), 0);
    assert.ok(await panel.getByRole('button', { name: 'ادامه به پردازش' }).isVisible());
    if (process.env.WIZARD_SCREENSHOT_DIR) await page.screenshot({ path: path.join(process.env.WIZARD_SCREENSHOT_DIR, 'step3.png') });
    assert.equal(await page.locator('.generation-preview-controls').count(), 0);
    // This fixture has no document variables.
    await page.getByRole('button', { name: 'ادامه به پردازش' }).click();
    await page.getByRole('button', { name: 'ادامه و شروع تولید' }).click();
    await page.getByRole('button', { name: 'دانلود ZIP' }).waitFor();
    assert.equal(submitted, 1);
    assert.deepEqual(validatedBody.rowSelection, { kind: 'indices', indices: [1] });
    assert.equal(await page.getByRole('heading', { name: 'ردیف‌ها' }).count(), 0);
    assert.ok(polls >= 2);
    assert.equal(await page.locator('.wizard-job-icon.succeeded').count(), 1);
    const variableId = '10000000-0000-4000-a000-000000000004';
    doc.design = structuredClone(design);
    doc.design.variables = [{ id: variableId, key: 'name', label: 'نام', required: false, defaultValue: 'مریم' }];
    doc.design.elements.find(element => element.kind === 'text').segments = [{ kind: 'variable', variableId }];
    await page.goto('http://127.0.0.1:3000/workspace/generation?documentId=' + id);
    await selectDataset();
    await page.getByRole('button', { name: 'ادامه به تنظیم پردازش' }).click();
    const mappingTable = panel.getByRole('table', { name: 'اتصال متغیرها' });
    assert.equal(await mappingTable.getByRole('columnheader').count(), 3);
    const headers = await Promise.all((await mappingTable.getByRole('columnheader').all()).map(header => header.boundingBox()));
    assert.ok(headers.every(Boolean) && headers.every(box => Math.abs(box.y - headers[0].y) < 2));
    const confirmation = mappingTable.getByRole('button', { name: /تأیید اتصال/ });
    assert.equal(await confirmation.getAttribute('aria-pressed'), 'false');
    await confirmation.click();
    assert.equal(await confirmation.getAttribute('aria-pressed'), 'true');
    await confirmation.click();
    assert.equal(await confirmation.getAttribute('aria-pressed'), 'false');
    await confirmation.click();
    await mappingTable.getByRole('combobox').selectOption('default');
    assert.equal(await confirmation.getAttribute('aria-pressed'), 'false');
    await mappingTable.getByRole('combobox').selectOption('name');
    await confirmation.click();
    await page.setViewportSize({ width: 390, height: 780 });
    assert.equal(await mappingTable.getByRole('combobox').count(), 1);
    assert.equal(await confirmation.getAttribute('aria-pressed'), 'true');
    await page.setViewportSize({ width: 1366, height: 768 });
    await page.getByRole('button', { name: 'PNG' }).click();
    assert.equal(await page.getByRole('button', { name: 'PNG' }).getAttribute('aria-pressed'), 'true');
    const formats = page.getByRole('group', { name: 'نوع فایل' });
    const formatBox = await formats.boundingBox(), formatTitle = await page.locator('#output-format-label').boundingBox();
    assert.ok(formatBox && formatTitle && formatBox.x + formatBox.width <= formatTitle.x && Math.abs(formatBox.y + formatBox.height / 2 - formatTitle.y - formatTitle.height / 2) < 2);
    assert.ok(formatBox.width < 300);
    const dpiGroup = page.getByRole('group', { name: 'وضوح' });
    const dpiBox = await dpiGroup.boundingBox(), dpiTitle = await page.locator('#output-dpi-label').boundingBox();
    assert.ok(dpiBox && dpiTitle && dpiBox.x + dpiBox.width <= dpiTitle.x && Math.abs(dpiBox.y + dpiBox.height / 2 - dpiTitle.y - dpiTitle.height / 2) < 2);
    await dpiGroup.getByRole('button', { name: '300' }).click();
    assert.equal(await dpiGroup.getByRole('button', { name: '300' }).getAttribute('aria-pressed'), 'true');
    await page.getByRole('button', { name: 'JPEG' }).click();
    const color = page.getByLabel('پس‌زمینهٔ JPEG');
    assert.equal(await color.getAttribute('type'), 'color');
    assert.ok(await page.locator('.generation-color-field').evaluate(label => {
      const range = document.createRange(); range.selectNodeContents(label.firstChild);
      const title = range.getBoundingClientRect(), picker = label.querySelector('span').getBoundingClientRect();
      return picker.right <= title.left && Math.abs(picker.y + picker.height / 2 - title.y - title.height / 2) < 2;
    }));
    await page.setViewportSize({ width: 320, height: 700 });
    await dpiGroup.scrollIntoViewIfNeeded();
    const narrowDpi = await dpiGroup.boundingBox(), narrowTitle = await page.locator('#output-dpi-label').boundingBox();
    assert.ok(narrowDpi && narrowTitle && narrowDpi.x + narrowDpi.width <= narrowTitle.x && Math.abs(narrowDpi.y + narrowDpi.height / 2 - narrowTitle.y - narrowTitle.height / 2) < 2);
    await page.setViewportSize({ width: 1366, height: 768 });
    await color.fill('#123456');
    for (const theme of ['light', 'dark']) {
      await page.locator('html').evaluate((el, value) => { el.dataset.theme = value; }, theme);
      const selected = await page.getByRole('button', { name: 'JPEG' }).evaluate(el => getComputedStyle(el).backgroundColor);
      const primary = await panel.locator('.button.primary').first().evaluate(el => getComputedStyle(el).backgroundColor);
      assert.equal(selected, primary);
    }
    await page.locator('html').evaluate((el, value) => { if (value) el.dataset.theme = value; else delete el.dataset.theme; }, theme);
    const filename = page.getByRole('textbox', { name: 'قالب نام فایل‌ها' });
    await filename.fill('دعوتنامه-');
    await page.getByRole('button', { name: '＋ نام' }).click();
    assert.equal(await filename.locator('.filename-variable').textContent(), 'نام');
    const validationResponse = page.waitForResponse(response => response.url().endsWith('/api/v1/generation/validate'));
    await page.getByRole('button', { name: 'ادامه به پردازش' }).click();
    await validationResponse;
    assert.equal(validatedBody.output.format, 'jpeg');
    assert.equal(validatedBody.output.dpi, 300);
    assert.equal(validatedBody.output.jpegBackground, '#123456');
    assert.deepEqual(validatedBody.output.filenameTemplate, [{ text: 'دعوتنامه-', variableId: null }, { text: null, variableId }]);
    doc.design = require('../config/document-templates.json')[4].design;
    await page.goto('http://127.0.0.1:3000/workspace/generation?documentId=' + id);
    await page.locator('.wizard-paper svg').waitFor();
    for (const viewport of [{ width: 1366, height: 768 }, { width: 1024, height: 600 }, { width: 390, height: 780 }]) {
      await page.setViewportSize(viewport);
      await assertPreviewFits('.wizard-paper svg');
    }
    dataset.data.rows = Array.from({ length: 23 }, (_, i) => [`نام ${i + 1}`]);
    await page.goto(`http://127.0.0.1:3000/workspace/generation?documentId=${id}&datasetId=${datasetId}`);
    const table = panel.getByRole('table');
    await table.waitFor();
    assert.equal(await table.getByRole('checkbox', { checked: true }).count(), 20);
    await panel.getByRole('button', { name: 'بعدی' }).click();
    assert.equal(await table.getByRole('checkbox', { checked: true }).count(), 3);
    await table.getByRole('checkbox').first().uncheck();
    await panel.getByRole('button', { name: 'قبلی' }).click();
    assert.equal(await table.getByRole('checkbox', { checked: true }).count(), 20);
    await panel.getByRole('button', { name: 'بعدی' }).click();
    assert.equal(await table.getByRole('checkbox', { checked: true }).count(), 2);
    console.log('PASS: fullscreen preview, dataset, validation, submission, polling and ZIP availability');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
