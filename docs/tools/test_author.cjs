// Optional offline test. Uses the same preinstalled Playwright and browser as test_reader.cjs.
'use strict';
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { pathToFileURL } = require('node:url');
const path = require('node:path');
const { chromium } = require('playwright');

const sdk = path.resolve(__dirname, '../../SDK');
const handbook = readFileSync(path.resolve(__dirname, '../roles/README.md'), 'utf8').replace(/\r\n/g, '\n');
const url = file => pathToFileURL(path.join(sdk, file)).href;

async function check(page) {
  await page.goto(url('Guide.html'));
  assert.equal(await page.locator('main h2[id]').count(), 8);
  for (let i = 1; i <= 8; i++) {
    await page.locator('nav a[href="#s' + i + '"]').click();
    assert.equal(new URL(page.url()).hash, '#s' + i);
    assert.equal(await page.locator('h2:target').count(), 1);
  }
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));
  await page.locator('nav a[href="开始制作.html"]').click();
  const button = id => page.locator('button[data-copy="' + id + '"]');
  assert.equal(await page.locator('button:enabled').count(), 0);
  await page.fill('#pmx', "D:\\a b\\Sam's $cape.pmx");
  await page.fill('#blend', 'D:\\Blender 5.3\\blender.exe');
  await page.fill('#unity', 'D:\\Unity\\6000.5.7f1\\Editor\\Unity.exe');
  assert.ok(await button('scan').isEnabled());
  assert.ok(await button('register').isDisabled());
  await page.fill('#game', '"D:\\SPT 5"');
  assert.ok(await button('register').isEnabled());
  assert.equal(await page.locator('button:enabled').count(), 7);
  const env = await page.locator('#env').textContent();
  assert.ok(env.includes("D:\\a b\\Sam''s $cape.pmx"));
  assert.ok(env.includes("$env:CB_GAME = 'D:\\SPT 5'"));
  const scan = await page.locator('#scan').textContent();
  assert.ok(scan.includes('new_author_copy.py') && scan.includes('-Step Scan'));
  for (const id of ['convert', 'private', 'build', 'verify', 'register']) {
    const block = await page.locator('#' + id).textContent();
    assert.ok(block.trim() && handbook.includes(block), id + ' no longer matches the checked Markdown steps');
  }
  for (const id of ['a', 'ab-', 'Actions', 'CHARACTERBRIDGE', 'x'.repeat(31)]) {
    await page.fill('#id', id);
    assert.equal(await page.locator('button:enabled').count(), 0);
  }
  await page.fill('#id', 'Probe01');
  assert.ok(await button('scan').isEnabled());
  for (const file of ['relative.pmx', 'D:\\odd’quote.pmx', 'D:\\bad".pmx']) {
    await page.fill('#pmx', file);
    assert.equal(await page.locator('button:enabled').count(), 0);
  }
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));
}

async function main() {
  const options = {headless: true};
  if (process.env.CB_BROWSER) options.executablePath = process.env.CB_BROWSER;
  const browser = await chromium.launch(options);
  try {
    for (const width of [1440, 375]) {
      const page = await browser.newPage({offline: true, viewport: {width, height: 880}});
      const errors = [];
      page.setDefaultTimeout(5000);
      page.on('pageerror', e => errors.push(e.message));
      try {
        await check(page);
        assert.deepEqual(errors, []);
      } finally {
        await page.close();
      }
    }
  } finally {
    await browser.close();
  }
  console.log('AUTHOR UI PASS 8 SDK anchors, commands, paths, optional registration, desktop and mobile');
}
main().catch(error => { console.error(error); process.exitCode = 1; });
