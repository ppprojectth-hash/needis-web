// Admin -> public site integration + Contact/Quotation end-to-end. LOCAL TEST instance only.
const { chromium } = require('playwright'); const { execFileSync } = require('child_process'); const fs = require('fs'), path = require('path');
const BASE = process.env.E2E_BASE || 'http://127.0.0.1:5299', PW = process.env.E2E_ADMIN_PASSWORD;
const OUT = path.join(__dirname, '..', '..', 'docs', 'qa', 'admin-audit');
const sql = q => execFileSync(process.env.PSQL, ['-At', '-c', q, process.env.PGURL]).toString().trim();
const results = []; const check = (n, ok, d = '') => { results.push({ name: n, ok, detail: d }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${n} ${d}`); };
(async () => {
  const browser = await chromium.launch(); const ctx = await browser.newContext(); const a = await ctx.newPage(); a.on('dialog', d => d.accept());
  await a.goto(BASE + '/Admin/Account/Login'); await a.fill('#UsernameOrEmail', 'admin'); await a.fill('#Password', PW);
  await Promise.all([a.waitForNavigation(), a.click('button:has-text("Sign In")')]);
  const pub = await (await browser.newContext()).newPage();
  const save = () => Promise.all([a.waitForNavigation(), a.click('form:has(#IsActive) button[type=submit]')]);

  // ---- Category + Product CRUD, reflected on public site
  const tag = 'QA' + Date.now().toString().slice(-6);
  await a.goto(BASE + '/Admin/Category/Create');
  await a.fill('#CategoryNameEN', 'Cat ' + tag); await a.fill('#CategoryNameTH', 'หมวด ' + tag); await a.fill('#Slug', 'cat-' + tag.toLowerCase());
  await save();
  check('Category created (DB)', sql(`select count(*) from "ProductCategories" where "Slug"='cat-${tag.toLowerCase()}'`) === '1');
  await a.goto(BASE + '/Admin/Category/Create');                       // duplicate slug
  await a.fill('#CategoryNameEN', 'Dup ' + tag); await a.fill('#CategoryNameTH', 'ซ้ำ ' + tag); await a.fill('#Slug', 'cat-' + tag.toLowerCase());
  await save();
  check('Duplicate category slug rejected', sql(`select count(*) from "ProductCategories" where "Slug"='cat-${tag.toLowerCase()}'`) === '1');

  await a.goto(BASE + '/Admin/Product/Create');
  await a.selectOption('#ProductCategoryId', { label: 'Cat ' + tag });
  await a.fill('#ProductNameEN', 'Prod ' + tag); await a.fill('#ProductNameTH', 'สินค้า ' + tag); await a.fill('#Slug', 'prod-' + tag.toLowerCase());
  await a.fill('#ShortDescriptionEN', 'short en'); await a.fill('#ShortDescriptionTH', 'สั้น');
  await save();
  const pid = sql(`select "Id" from "Products" where "Slug"='prod-${tag.toLowerCase()}'`);
  check('Product created (DB)', !!pid, 'id ' + pid);

  const showsOnPublic = async () => { await pub.goto(BASE + '/Product?lang=en'); return (await pub.content()).includes('Prod ' + tag); };
  check('Active product visible on public list', await showsOnPublic());
  const det = await pub.goto(BASE + '/Product/Detail/prod-' + tag.toLowerCase());
  check('Public detail page opens', det.status() === 200);

  await a.goto(BASE + `/Admin/Product/Edit/${pid}`); await a.uncheck('#IsActive'); await save();
  check('Inactive product hidden from public list', !(await showsOnPublic()));
  const det2 = await pub.goto(BASE + '/Product/Detail/prod-' + tag.toLowerCase());
  check('Inactive product detail returns 404', det2.status() === 404, 'status ' + det2.status());

  await a.goto(BASE + `/Admin/Product/Edit/${pid}`); await a.check('#IsActive'); await a.fill('#ProductNameEN', 'Prod Renamed ' + tag); await save();
  await pub.goto(BASE + '/Product?lang=en');
  check('Edit reflected on public site (no stale cache)', (await pub.content()).includes('Prod Renamed ' + tag));

  // ---- Quotation end-to-end
  await pub.goto(BASE + '/Product/Detail/prod-' + tag.toLowerCase());
  const addBtn = pub.locator('form[action*="AddProduct"] button[type=submit]').first();
  check('Add-to-quotation button present', await addBtn.count() > 0);
  if (await addBtn.count()) {
    await Promise.all([pub.waitForNavigation(), addBtn.click()]);
    await pub.goto(BASE + '/QuotationCart');
    const fields = await pub.$$eval('form[action*="Submit"] input:not([type=hidden]),form[action*="Submit"] textarea,form[action*="Submit"] select', e => e.map(x => x.name + ':' + x.type));
    console.log('quotation form fields:', fields.join(' '));
    const fill = async (n, v) => { const l = pub.locator(`form[action*="Submit"] [name$="${n}"]`).first(); if (await l.count()) await l.fill(v); };
    await fill('CustomerName', 'QA Customer'); await fill('CompanyName', 'QA Co'); await fill('Email', 'qa@example.test'); await fill('Phone', '0800000000'); await fill('Subject', 'QA subject ' + tag); await fill('Message', 'QA message');
    const cb = pub.locator('form[action*="Submit"] input[type=checkbox]'); for (let i = 0; i < await cb.count(); i++) await cb.nth(i).check().catch(() => {});
    await Promise.all([pub.waitForNavigation(), pub.click('form[action*="Submit"] button[type=submit]')]);
    const qr = sql(`select "RequestNo"||'|'||"Status" from "QuotationRequests" where "Subject"='QA subject ${tag}'`);
    check('Quotation saved in DB with status New', /\|New$/.test(qr), qr);
    check('Quotation has the product item', sql(`select count(*) from "QuotationRequestItems" i join "QuotationRequests" r on r."Id"=i."QuotationRequestId" where r."Subject"='QA subject ${tag}'`) === '1');
    const qid = sql(`select "Id" from "QuotationRequests" where "Subject"='QA subject ${tag}'`);
    await a.goto(BASE + `/Admin/QuotationRequest/Detail/${qid}`);
    await a.selectOption('select[name=status]', 'Contacted'); await a.fill('[name=adminRemark]', 'called customer');
    await Promise.all([a.waitForNavigation(), a.click('form[action*="UpdateStatus"] button[type=submit]')]);
    check('Admin status update persisted', sql(`select "Status"||'|'||coalesce("AdminRemark",'') from "QuotationRequests" where "Id"=${qid}`) === 'Contacted|called customer');
    // Submitted carts are kept as history (IsSubmitted) by design; the visitor must get a fresh, empty cart.
    check('Submitted cart flagged IsSubmitted', sql(`select count(*) from "QuotationCarts" where "IsSubmitted"=false`) === '0');
    await pub.goto(BASE + '/QuotationCart');
    check('Visitor cart is empty after submit', (await pub.locator('form[action*="Submit"] [name$="CustomerName"]').count()) === 0);
  }

  // ---- Contact end-to-end
  await pub.goto(BASE + '/Contact');
  await pub.fill('[name="Form.FullName"]', 'QA Contact ' + tag); await pub.fill('[name="Form.Email"]', 'c@example.test'); await pub.fill('[name="Form.Phone"]', '0811111111');
  await pub.fill('[name="Form.Subject"]', 'Hello ' + tag); await pub.fill('[name="Form.Message"]', 'message body');
  await Promise.all([pub.waitForNavigation(), pub.click('form:has([name="Form.Message"]) button[type=submit]')]);
  check('Contact message stored', sql(`select count(*) from "ContactMessages" where "Subject"='Hello ${tag}'`) === '1');
  await a.goto(BASE + '/Admin/ContactMessage?dateFrom=2020-01-01&dateTo=2099-01-01');
  check('Contact message listed in admin', (await a.content()).includes('QA Contact ' + tag));
  // empty / invalid contact submit
  await pub.goto(BASE + '/Contact'); await pub.fill('[name="Form.Email"]', 'not-an-email');
  await Promise.all([pub.waitForLoadState(), pub.click('form:has([name="Form.Message"]) button[type=submit]')]); await pub.waitForTimeout(500);
  check('Invalid contact form not stored', sql(`select count(*) from "ContactMessages" where "Email"='not-an-email'`) === '0');

  // ---- Delete product + category, no orphans
  await a.goto(BASE + '/Admin/Product');
  const row = a.locator('tr', { hasText: 'Prod Renamed ' + tag });
  await row.locator('form[action*="Delete"] button').click(); await a.waitForLoadState();
  await pub.goto(BASE + '/Product?lang=en');
  check('Deleted product gone from public list', !(await pub.content()).includes('Prod Renamed ' + tag));
  check('Deleted product detail 404', (await pub.goto(BASE + '/Product/Detail/prod-' + tag.toLowerCase())).status() === 404);
  // Product is referenced by a submitted quotation, so it must be deactivated (history kept), not hard-deleted.
  check('Referenced product deactivated, not orphaning quotation', sql(`select "IsActive" from "Products" where "Id"=${pid}`) === 'f' && sql(`select count(*) from "QuotationRequestItems" where "ProductId"=${pid}`) === '1');
  fs.writeFileSync(path.join(OUT, 'TestResults', 'e2e-content-flow.json'), JSON.stringify(results, null, 2));
  const bad = results.filter(r => !r.ok).length; console.log(`${results.length - bad}/${results.length} passed`); await browser.close(); process.exit(bad ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
