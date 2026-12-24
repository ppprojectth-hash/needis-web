// BUG-014: rich text typed in the admin editor must render cleanly on the public site (cards = plain text, details = safe HTML).
// LOCAL TEST instance only.
const { chromium } = require('playwright'); const { execFileSync } = require('child_process'); const fs = require('fs'), path = require('path');
const BASE = process.env.E2E_BASE || 'http://127.0.0.1:5299', PW = process.env.E2E_ADMIN_PASSWORD;
const OUT = path.join(__dirname, '..', '..', 'docs', 'qa', 'admin-audit');
const sql = q => execFileSync(process.env.PSQL, ['-At', '-c', q, process.env.PGURL]).toString().trim();
const results = []; const check = (n, ok, d = '') => { results.push({ name: n, ok, detail: d }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${n} ${d}`); };
const RAWTAG = /&lt;\/?(p|strong|b|em|ul|li|br|h[2-4]|script)\b|<\/?p>.*<\/?p>/i;
(async () => {
  const browser = await chromium.launch(); const a = await (await browser.newContext()).newPage(); a.on('dialog', d => d.accept());
  await a.goto(BASE + '/Admin/Account/Login'); await a.fill('#UsernameOrEmail', 'admin'); await a.fill('#Password', PW);
  await Promise.all([a.waitForNavigation(), a.click('button:has-text("Sign In")')]);
  const pub = await (await browser.newContext()).newPage();
  const tag = 'RT' + Date.now().toString().slice(-6);
  const rich = (fid, html) => a.evaluate(([i, h]) => { const e = document.querySelector('.wysiwyg-editor[data-target="#' + i + '"]'); e.innerHTML = h; e.dispatchEvent(new Event('input', { bubbles: true })); }, [fid, html]);
  const submit = () => Promise.all([a.waitForNavigation(), a.click('form:has(#IsActive) button[type=submit]')]);

  // visible text, as a visitor sees it (not the HTML source)
  const visible = async (url) => { await pub.goto(BASE + url); return await pub.evaluate(() => document.body.innerText); };

  await a.goto(BASE + '/Admin/Activity/Create');
  await a.fill('#ActivitySlug', 'rt-' + tag.toLowerCase()); await a.fill('#ActivityTitleEN', 'Partner ' + tag); await a.fill('#ActivityTitleTH', 'พันธมิตร ' + tag);
  await rich('ShortDescriptionEN', `<p>Short <strong>bold</strong> &amp; Tom &lt;3 ${tag}</p><script>window.__xss=1</script>`);
  await rich('ShortDescriptionTH', `<p>คำอธิบายสั้น ${tag}</p>`);
  await a.check('#IsPublished'); await submit();
  const row = sql(`select "Id"||'|'||"ShortDescriptionEN" from "Activities" where "ActivitySlug"='rt-${tag.toLowerCase()}'`);
  check('Activity saved', !!row, row.slice(0, 120));
  check('Save-time sanitisation: <script> never reaches the database', !/<script/i.test(row) && /<strong>bold<\/strong>/.test(row), row.slice(0, 120));
  const id = row.split('|')[0];

  for (const [lang, needle] of [['en', 'Short bold & Tom <3 ' + tag], ['th', 'คำอธิบายสั้น ' + tag]]) {
    await pub.goto(BASE + `/Language/Change?lang=${lang}&returnUrl=%2FActivity`);
    const txt = await pub.evaluate(() => document.body.innerText); const html = await pub.content();
    check(`[${lang}] Listing card shows clean text`, txt.includes(needle), txt.includes(needle) ? '' : 'visible text lacks expected string');
    check(`[${lang}] Listing card has no visible raw tags`, !/<\/?(p|strong|script)[ >]/i.test(txt), (txt.match(/<\/?(p|strong|script)[ >]?/i) || [''])[0]);
    check(`[${lang}] Script from content not executed`, (await pub.evaluate(() => window.__xss)) !== 1);
    await pub.goto(BASE + `/Activity/Detail/rt-${tag.toLowerCase()}`);
    const dtxt = await pub.evaluate(() => document.body.innerText);
    check(`[${lang}] Detail hero/subtitle has no visible raw tags`, !/<\/?(p|strong|script)[ >]/i.test(dtxt), (dtxt.match(/<\/?(p|strong|script)[ >]?/i) || [''])[0]);
  }
  // Home page activity card
  await pub.goto(BASE + '/Language/Change?lang=en&returnUrl=%2F'); const home = await pub.evaluate(() => document.body.innerText);
  check('Home page shows no visible raw tags', !/<\/?(p|strong|script)[ >]/i.test(home), (home.match(/<\/?(p|strong|script)[ >]?/i) || [''])[0]);

  // ---- Service: card on /Services and on Home, detail hero
  const svcSlug = 'rt-svc-' + tag.toLowerCase();
  await a.goto(BASE + '/Admin/Service/Create');
  await a.fill('#ServiceCode', 'RT' + tag); await a.fill('#ServiceSlug', svcSlug); await a.fill('#ServiceNameEN', 'Svc ' + tag); await a.fill('#ServiceNameTH', 'บริการ ' + tag);
  await rich('ShortDescriptionEN', '<p>Svc <em>short</em> ' + tag + '</p>'); await rich('ShortDescriptionTH', '<p>บริการสั้น ' + tag + '</p>');
  await rich('FullDescriptionEN', '<p>Full body <strong>ok</strong> ' + tag + '</p>'); await a.check('#IsFeatured').catch(() => {}); await submit();
  check('Service saved', sql(`select count(*) from "Services" where "ServiceSlug"='${svcSlug}'`) === '1');
  for (const url of ['/Services', '/', '/Services/Detail/' + svcSlug]) {
    await pub.goto(BASE + '/Language/Change?lang=en&returnUrl=' + encodeURIComponent(url)); const t = await pub.evaluate(() => document.body.innerText);
    check('Service text clean on ' + url, !/<\/?(p|em|strong)[ >]/i.test(t), (t.match(/<\/?(p|em|strong)[ >]?/i) || [''])[0]);
  }
  await pub.goto(BASE + '/Services'); check('Service excerpt text visible on /Services', (await pub.evaluate(() => document.body.innerText)).includes('Svc short ' + tag));
  await a.goto(BASE + '/Admin/Service'); await a.locator('tr', { hasText: 'Svc ' + tag }).locator('form[action*="Delete"] button').click(); await a.waitForLoadState();

  // ---- Category description on the product listing header and Home
  const catSlug = 'rt-cat-' + tag.toLowerCase();
  await a.goto(BASE + '/Admin/Category/Create');
  await a.fill('#CategoryNameEN', 'Cat ' + tag); await a.fill('#CategoryNameTH', 'หมวด ' + tag); await a.fill('#Slug', catSlug);
  await rich('ShortDescriptionEN', '<p>Cat <strong>desc</strong> ' + tag + '</p>'); await submit();
  check('Category saved', sql(`select count(*) from "ProductCategories" where "Slug"='${catSlug}'`) === '1');
  for (const url of ['/Product?category=' + catSlug, '/']) {
    await pub.goto(BASE + url); const t = await pub.evaluate(() => document.body.innerText);
    check('Category text clean on ' + url, !/<\/?(p|em|strong)[ >]/i.test(t), (t.match(/<\/?(p|em|strong)[ >]?/i) || [''])[0]);
  }
  await a.goto(BASE + '/Admin/Category'); await a.locator('tr', { hasText: 'Cat ' + tag }).locator('form[action*="Delete"] button').click(); await a.waitForLoadState();

  await a.goto(BASE + '/Admin/Activity'); await a.locator('tr', { hasText: 'Partner ' + tag }).locator('form[action*="Delete"] button').click(); await a.waitForLoadState();
  fs.writeFileSync(path.join(OUT, 'TestResults', 'e2e-richtext-render.json'), JSON.stringify(results, null, 2));
  const nbad = results.filter(r => !r.ok).length; console.log(`${results.length - nbad}/${results.length} passed`); await browser.close(); process.exit(nbad ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
