// Optional local UI test. Use an installed Playwright and browser. Does not install dependencies.
'use strict';
const assert = require('node:assert/strict');
const {pathToFileURL} = require('node:url');
const path = require('node:path');
const {chromium} = require('playwright');

async function main() {
  const options = {headless: true};
  if (process.env.CB_BROWSER) options.executablePath = process.env.CB_BROWSER;
  const browser = await chromium.launch(options);
  const file = pathToFileURL(path.resolve(__dirname, '../index.html')).href;
  const errors = [];
  try {
    for (const width of [1440, 375]) {
      const page = await browser.newPage({viewport: {width, height: 880}, offline: true});
      page.setDefaultTimeout(5000);
      page.on('pageerror', e => errors.push(String(e)));
      page.on('request', req => {
        if (!req.url().startsWith('file:')) errors.push('Remote request: ' + req.url());
      });
      await page.goto(file);
      await page.waitForSelector('html.js');
      assert.equal(await page.locator('article:visible').count(), 1);
      assert.equal(await page.locator('#toc a:not([hidden])').count(), 12);
      assert.equal(await page.locator('#toc a[href="#coupling"]').count(), 1);
      if (process.env.CB_BOOK_SHOTS) {
        await page.screenshot({path: path.join(process.env.CB_BOOK_SHOTS, 'reader-' + width + '.png')});
      }
      const mobile = width < 960;
      const menu = async () => {
        if (mobile && !await page.locator('#side').isVisible()) await page.locator('#menu').click();
      };
      await menu();
      await page.locator('#audience [data-group="ai"]').click();
      await page.waitForSelector('#ai:visible');
      assert.equal(await page.locator('#toc a:not([hidden])').count(), 7);
      await page.locator('#ai a[href="#roles-ai"]').first().click();
      await page.waitForSelector('#roles-ai:visible');
      assert.match(await page.locator('#roles-ai').innerText(), /选配/);
      await page.goBack();
      await page.waitForSelector('#ai:visible');

      for (const term of ['终末地雨水', '眨眼', '检视浮枪', 'RoleReadiness', 'Daniya', 'CB2Game']) {
        await page.keyboard.press('/');
        assert.equal(await page.locator('#query:focus').count(), 1);
        await page.locator('#query').fill(term);
        const first = page.locator('#results a').first();
        assert(await first.isVisible(), 'No matches for ' + term);
        const target = await first.getAttribute('href');
        await page.keyboard.press('Enter');
        await page.waitForSelector(target + ':visible');
        await page.waitForFunction(hash => location.hash === hash, target);
        const box = await page.locator(target).boundingBox();
        assert(box.y > 48 && box.y < 850, term + ' did not land under the header at ' + box.y);
      }
      await page.keyboard.press('/');
      await page.locator('#query').fill('<script>no-tags</script>');
      assert.equal(await page.locator('#results a').count(), 0);
      await page.keyboard.press('Escape');
      assert.equal(await page.locator('#query').inputValue(), '');
      await page.keyboard.press('Escape');
      if (mobile) assert.equal(await page.locator('#side').isVisible(), false);

      const ids = await page.locator('article').evaluateAll(items => items.map(a => a.id));
      for (const id of ids) {
        await page.goto(file + '#' + id);
        await page.waitForSelector('#' + id + ':visible');
        const units = await page.evaluate(() => ({
          viewport: document.documentElement.clientWidth,
          content: document.documentElement.scrollWidth,
          visible: [...document.querySelectorAll('article:not([hidden])')].length,
          copies: document.querySelectorAll('article:not([hidden]) pre .copy').length,
          code: document.querySelectorAll('article:not([hidden]) pre code').length
        }));
        assert.equal(units.visible, 1);
        assert.equal(units.copies, units.code);
        assert(units.content <= units.viewport, id + ' overflow ' + JSON.stringify(units));
      }
      await page.goto(file + '#cases');
      await page.waitForSelector('#cases:visible');
      if (mobile) assert(await page.locator('#cases .table').first().evaluate(t => t.scrollWidth > t.clientWidth));
      await page.emulateMedia({media: 'print'});
      assert.equal(await page.locator('article:visible').count(), 1);
      assert.equal(await page.locator('aside:visible').count(), 0);
      assert.equal(await page.locator('header:visible').count(), 0);
      await page.close();
      console.log('READER PASS', width, ids.length, 'chapters, navigation, search, tables, print');
    }
    const plain = await browser.newPage({javaScriptEnabled: false, offline: true});
    await plain.goto(file);
    assert.equal(await plain.locator('article:visible').count(), 19);
    await plain.close();
    assert.deepEqual(errors, []);
    console.log('PLAIN HTML PASS with scripting disabled');
  } finally {
    await browser.close();
  }
}

main().catch(e => {
  console.error(e);
  process.exitCode = 1;
});
