// BUG-015: About stat cards (Global Brands / Expert Staff / Instruments Delivered / Technical Support 24/7).
// Admin edit -> DB -> public /About, EN + TH. LOCAL TEST instance only.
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
  const shown = async lang => { await pub.goto(BASE + `/Language/Change?lang=${lang}&returnUrl=%2FAbout`); return await pub.$$eval('.about-stat-card', els => els.map(e => ({ v: e.querySelector('.about-stat-value').textContent.trim(), l: e.querySelector('.about-stat-label').textContent.trim() }))); };
  const card = k => sql(`select "Id" from "AboutStatCards" where "StatKey"='${k}' and not "IsDelete"`);
  const save = () => Promise.all([a.waitForNavigation(), a.click('form:has(#SourceType) button[type=submit]')]);
  const expectBrands = sql(`select count(*) from "BrandPartners" where "IsActive" and not "IsDelete" and "IsGlobalBrand"`);
  const expectStaff = sql(`select count(*) from "StaffProfiles" where "IsActive" and not "IsDelete" and "IsExpert"`);
  const expectSold = sql(`select coalesce(sum("Quantity"),0) from "ProductSales" where "IsActive" and not "IsDelete" and "CountInAboutStats"`);

  // 1. automatic cards equal the DB counts (business rule as designed)
  let s = await shown('en'); const byLabel = l => (s.find(x => x.l === l) || {}).v;
  check('Auto: Global Brands = DB count of active global brands', byLabel('Global Brands') === expectBrands + '+', `${byLabel('Global Brands')} vs ${expectBrands}`);
  check('Auto: Expert Staff = DB count of active experts', byLabel('Expert Staff') === expectStaff + '+', `${byLabel('Expert Staff')} vs ${expectStaff}`);
  check('Auto: Instruments Delivered = sum of counted sales', byLabel('Instruments Delivered') === expectSold + '+', `${byLabel('Instruments Delivered')} vs ${expectSold}`);

  // 2. the customer's workflow: type a number into an AUTOMATIC card
  const id1 = card('global_brands'); const before1 = sql(`select coalesce("ManualValue"::text,'') from "AboutStatCards" where "Id"=${id1}`);
  await a.goto(BASE + `/Admin/AboutStatCard/Edit/${id1}`);
  const disabled = await a.locator('#ManualValue').isDisabled(); const hint = await a.locator('[data-manual-hint]').count();
  check('Auto card: Manual Value is disabled and explained in the form', disabled && hint > 0, `disabled=${disabled} hint=${hint}`);
  await a.evaluate(() => { const e = document.querySelector('#ManualValue'); e.removeAttribute('disabled'); e.disabled = false; e.value = '77'; });
  await save();
  const after1 = sql(`select coalesce("ManualValue"::text,'') from "AboutStatCards" where "Id"=${id1}`);
  const msg = (await a.content()).includes('only used when Value mode is Manual');
  check('Auto card: server rejects a Manual Value that would be silently ignored', after1 === before1 && msg, `db ${before1}->${after1}, message shown=${msg}`);

  // 3. manual card ("Technical Support 24/7") fully editable and reflected EN + TH
  const id4 = card('technical_support'); const orig = sql(`select "ManualValue" from "AboutStatCards" where "Id"=${id4}`);
  await a.goto(BASE + `/Admin/AboutStatCard/Edit/${id4}`); await a.fill('#ManualValue', '25'); await a.fill('#LabelTH', 'ซัพพอร์ตเทคนิค'); await save();
  check('Manual card persisted (DB)', sql(`select "ManualValue" from "AboutStatCards" where "Id"=${id4}`) === '25');
  s = await shown('en'); check('Manual card shows 25/7 on public About (EN)', s.some(x => x.v === '25/7'), JSON.stringify(s.map(x => x.v)));
  s = await shown('th'); check('Manual card shows 25/7 on public About (TH) with Thai label', s.some(x => x.v === '25/7' && x.l === 'ซัพพอร์ตเทคนิค'), JSON.stringify(s));
  // 3b. mode switching on a card that is Automatic by default (customer requirement: values must be editable)
  await a.goto(BASE + `/Admin/AboutStatCard/Edit/${id1}`);
  await a.selectOption('#SourceType', 'Manual'); const enabled = await a.locator('#ManualValue').isEnabled();
  check('Switching Value mode to Manual enables the value field', enabled);
  await a.fill('#ManualValue', '50'); await save();
  check('Mode + value persisted (DB)', sql(`select "SourceType"||'|'||"ManualValue" from "AboutStatCards" where "Id"=${id1}`) === 'Manual|50');
  s = await shown('en'); check('Manual mode shows 50+ (EN), suffix preserved', byLabel2(s, 'Global Brands') === '50+', byLabel2(s, 'Global Brands'));
  s = await shown('th'); check('Manual mode shows 50+ (TH)', byLabel2(s, 'แบรนด์ระดับโลก') === '50+', byLabel2(s, 'แบรนด์ระดับโลก'));
  await a.goto(BASE + `/Admin/AboutStatCard/Edit/${id1}`); await a.selectOption('#SourceType', 'GlobalBrandCount'); await save();
  check('Switching back to Automatic clears the manual value (DB)', sql(`select "SourceType"||'|'||coalesce("ManualValue"::text,'') from "AboutStatCards" where "Id"=${id1}`) === 'GlobalBrandCount|');
  s = await shown('en'); check('Automatic again equals live DB count', byLabel2(s, 'Global Brands') === sql(`select count(*) from "BrandPartners" where "IsActive" and not "IsDelete" and "IsGlobalBrand"`) + '+', byLabel2(s, 'Global Brands'));
  function byLabel2(arr, l) { return (arr.find(x => x.l === l) || {}).v; }

  // 4. validation
  for (const bad of ['-5', '2000000000', '1.5']) {
    await a.goto(BASE + `/Admin/AboutStatCard/Edit/${id4}`); await a.evaluate(v => { const e = document.querySelector('#ManualValue'); e.type = 'text'; e.removeAttribute('min'); e.removeAttribute('max'); e.value = v; }, bad);
    await a.click('form:has(#SourceType) button[type=submit]'); await a.waitForTimeout(1500);
    const err = (await a.locator('.text-danger, .field-validation-error, .validation-summary-errors').allInnerTexts()).join(' ').trim();
    check(`Invalid Manual Value "${bad}" shows a message and is not saved`, err.length > 0 && sql(`select "ManualValue" from "AboutStatCards" where "Id"=${id4}`) === '25', 'message: ' + err.slice(0, 90));
  }
  // restore
  await a.goto(BASE + `/Admin/AboutStatCard/Edit/${id4}`); await a.fill('#ManualValue', orig); await save();
  check('Restored original value', sql(`select "ManualValue" from "AboutStatCards" where "Id"=${id4}`) === orig);

  // 5. the data sources that drive the automatic cards are editable and reflected immediately
  // ensure a global brand exists (created through the real admin form)
  if (!sql(`select count(*) from "BrandPartners" where "IsActive" and not "IsDelete" and "IsGlobalBrand"`) || sql(`select count(*) from "BrandPartners" where "IsActive" and not "IsDelete" and "IsGlobalBrand"`) === '0') {
    await a.goto(BASE + '/Admin/BrandPartner/Create'); await a.fill('#BrandName', 'QA Brand ' + Date.now().toString().slice(-5)); await a.check('#IsGlobalBrand');
    await Promise.all([a.waitForNavigation(), a.click('form:has(#IsGlobalBrand) button[type=submit]')]);
  }
  const expectBrands2 = sql(`select count(*) from "BrandPartners" where "IsActive" and not "IsDelete" and "IsGlobalBrand"`);
  const bid = sql(`select "Id" from "BrandPartners" where "IsActive" and not "IsDelete" and "IsGlobalBrand" order by "Id" limit 1`);
  if (bid) {
    await a.goto(BASE + `/Admin/BrandPartner/Edit/${bid}`); const g = a.locator('#IsGlobalBrand'); await g.uncheck();
    await Promise.all([a.waitForNavigation(), a.click('form:has(#IsGlobalBrand) button[type=submit]')]);
    s = await shown('en'); check('Un-flagging a brand as Global lowers Global Brands count by 1', byLabel2(s, 'Global Brands') === (Number(expectBrands2) - 1) + '+', byLabel2(s, 'Global Brands'));
    await a.goto(BASE + `/Admin/BrandPartner/Edit/${bid}`); await a.locator('#IsGlobalBrand').check();
    await Promise.all([a.waitForNavigation(), a.click('form:has(#IsGlobalBrand) button[type=submit]')]);
    s = await shown('en'); check('Re-flagging restores the count', byLabel2(s, 'Global Brands') === expectBrands2 + '+', byLabel2(s, 'Global Brands'));
  } else check('Brand partner available to test auto source (data)', false, 'NOT_TESTED: no global brand in DB');
  fs.writeFileSync(path.join(OUT, 'TestResults', 'e2e-about-stats.json'), JSON.stringify(results, null, 2));
  const nbad = results.filter(r => !r.ok).length; console.log(`${results.length - nbad}/${results.length} passed`); await browser.close(); process.exit(nbad ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
