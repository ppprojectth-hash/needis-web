// SiteText (website wording TH/EN) admin -> public reflection + duplicate-key edge cases. LOCAL TEST instance only.
const { chromium } = require('playwright'); const { execFileSync } = require('child_process'); const fs = require('fs'), path = require('path');
const BASE = process.env.E2E_BASE || 'http://127.0.0.1:5299', PW = process.env.E2E_ADMIN_PASSWORD;
const OUT = path.join(__dirname, '..', '..', 'docs', 'qa', 'admin-audit');
const sql = q => execFileSync(process.env.PSQL, ['-At', '-c', q, process.env.PGURL]).toString().trim();
const results = []; const check = (n, ok, d = '') => { results.push({ name: n, ok, detail: d }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${n} ${d}`); };
(async () => {
  const browser = await chromium.launch(); const a = await (await browser.newContext()).newPage(); a.on('dialog', d => d.accept());
  await a.goto(BASE + '/Admin/Account/Login'); await a.fill('#UsernameOrEmail', 'admin'); await a.fill('#Password', PW);
  await Promise.all([a.waitForNavigation(), a.click('button:has-text("Sign In")')]);
  const pub = await (await browser.newContext()).newPage();
  const tag = 'ST' + Date.now().toString().slice(-6);
  const id = sql(`select "Id" from "SiteTexts" where "Key"='home.product_lines.title'`);
  const orig = sql(`select "TextTH"||'¦'||"TextEN"||'¦'||"IsActive" from "SiteTexts" where "Id"=${id}`).split('¦');
  const setRich = (fid, html) => a.evaluate(([i, h]) => { const e = document.querySelector('.wysiwyg-editor[data-target="#' + i + '"]'); if (e) { e.innerHTML = h; e.dispatchEvent(new Event('input', { bubbles: true })); } else document.getElementById(i).value = h; }, [fid, html]);
  const submit = () => Promise.all([a.waitForNavigation(), a.click('form:has(#Key) button[type=submit], form:has(#TextEN) button[type=submit]')]);

  await a.goto(BASE + `/Admin/SiteText/Edit/${id}`);
  await setRich('TextEN', 'EN ' + tag); await setRich('TextTH', 'ไทย ' + tag); await submit();
  check('Edit persisted (DB)', sql(`select "TextEN" from "SiteTexts" where "Id"=${id}`) === 'EN ' + tag);
  await pub.goto(BASE + '/Language/Change?lang=en&returnUrl=%2F'); check('EN text on public home immediately', (await pub.content()).includes('EN ' + tag));
  await pub.goto(BASE + '/Language/Change?lang=th&returnUrl=%2F'); check('TH text on public home immediately', (await pub.content()).includes('ไทย ' + tag));

  await a.goto(BASE + `/Admin/SiteText/Edit/${id}`); await a.uncheck('#IsActive'); await submit();
  await pub.goto(BASE + '/Language/Change?lang=en&returnUrl=%2F'); const c = await pub.content();
  check('Inactive text no longer shown but page still renders (fallback)', !c.includes('EN ' + tag) && (await pub.goto(BASE + '/')).status() === 200);

  // HTML/script injection in text must be encoded on public page
  await a.goto(BASE + `/Admin/SiteText/Edit/${id}`); await a.check('#IsActive'); await setRich('TextEN', `<script>window.__x=1</script><b>${tag}</b>`); await submit();
  await pub.goto(BASE + '/Language/Change?lang=en&returnUrl=%2F');
  check('Script in site text is not executed on public page', (await pub.evaluate(() => window.__x)) !== 1);

  // duplicate keys
  const dupKeys = ['home.hero.title', ' home.hero.title ', '   '];
  for (const k of dupKeys) {
    const n0 = Number(sql(`select count(*) from "SiteTexts"`));
    await a.goto(BASE + '/Admin/SiteText/Create'); await a.fill('#Key', k); await a.fill('#Page', 'home'); await a.fill('#Label', 'dup'); await setRich('TextEN', 'dup'); await setRich('TextTH', 'ซ้ำ');
    const resp = await Promise.all([a.waitForNavigation(), a.click('form:has(#Key) button[type=submit]')]).then(r => r[0]);
    const st = resp ? resp.status() : 0; const n1 = Number(sql(`select count(*) from "SiteTexts"`));
    const keep = n1 === n0;
    check(`Duplicate key ${JSON.stringify(k)} is rejected without server error`, st < 500 && keep, `status ${st}, rows ${n0}->${n1}`);
    if (!keep) sql(`delete from "SiteTexts" where "Label"='dup'`);
  }
  // restore original
  await a.goto(BASE + `/Admin/SiteText/Edit/${id}`); await setRich('TextTH', orig[0]); await setRich('TextEN', orig[1]); if (orig[2] === 'true') await a.check('#IsActive'); await submit();
  check('Original text restored', sql(`select "TextEN" from "SiteTexts" where "Id"=${id}`) === orig[1]);
  fs.writeFileSync(path.join(OUT, 'TestResults', 'e2e-sitetext.json'), JSON.stringify(results, null, 2));
  const nbad = results.filter(r => !r.ok).length; console.log(`${results.length - nbad}/${results.length} passed`); await browser.close(); process.exit(nbad ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
