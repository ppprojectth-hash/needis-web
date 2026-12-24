// Final-closure browser checks: public Home Popup, Usage Statistics accuracy, Media Library picker page. LOCAL TEST instance only.
const { chromium } = require('playwright'); const { execFileSync } = require('child_process');
const BASE = process.env.E2E_BASE, PW = process.env.E2E_ADMIN_PASSWORD, PNG = process.env.TESTPNG;
const sql = q => execFileSync(process.env.PSQL, ['-At', '-c', q, process.env.PGURL]).toString().trim();
let n = 0, f = 0; const check = (m, ok, d = '') => { n++; if (!ok) f++; console.log(`${ok ? 'PASS' : 'FAIL'}  ${m} ${d}`); };
const tag = 'CL' + Date.now().toString().slice(-6);
(async () => {
  const browser = await chromium.launch(); const a = await (await browser.newContext()).newPage(); a.on('dialog', d => d.accept());
  await a.goto(BASE + '/Admin/Account/Login'); await a.fill('#UsernameOrEmail', 'admin'); await a.fill('#Password', PW);
  await Promise.all([a.waitForNavigation(), a.click('button:has-text("Sign In")')]);
  sql(`update "HomePopups" set "IsActive"=false`);   // isolate: only the popup created here may be active

  // ---------- Home Popup (public)
  const create = async (title, opts = {}) => {
    await a.goto(BASE + '/Admin/HomePopup/Create');
    await a.fill('#TitleEN', title); await a.fill('#TitleTH', 'ป๊อปอัป ' + title); await a.fill('#DescriptionEN', 'Desc ' + title);
    await a.setInputFiles('input[name=ImageFile]', PNG); await a.fill('#DisplayDelaySeconds', '0');
    for (const [id, v] of Object.entries({ IsActive: opts.active !== false, ShowOncePerSession: !!opts.session, ShowOncePerDay: false })) { const c = a.locator('#' + id); if (await c.count()) v ? await c.check() : await c.uncheck(); }
    if (opts.end) await a.fill('#EndDate', opts.end); if (opts.start) await a.fill('#StartDate', opts.start);
    await Promise.all([a.waitForNavigation(), a.click('form[enctype] button[type=submit]')]);
  };
  const visibleOnHome = async (title, lang = 'en', ctx) => {
    const p = await (ctx || await browser.newContext()).newPage(); await p.goto(`${BASE}/?lang=${lang}`); await p.waitForTimeout(1800);
    const shown = await p.locator('#homePopupModal.show').count() > 0; const html = await p.content(); await p.close();
    return { shown, hasTitle: html.includes(lang === 'th' ? 'ป๊อปอัป ' + title : title) };
  };
  await create('Pop ' + tag);
  check('Popup created (DB, active)', sql(`select count(*) from "HomePopups" where "TitleEN"='Pop ${tag}' and "IsActive"`) === '1');
  let r = await visibleOnHome('Pop ' + tag); check('Active popup is shown on public Home (EN)', r.shown && r.hasTitle, JSON.stringify(r));
  r = await visibleOnHome('Pop ' + tag, 'th'); check('Active popup is shown on public Home (TH title)', r.shown && r.hasTitle, JSON.stringify(r));
  const pid = sql(`select "Id" from "HomePopups" where "TitleEN"='Pop ${tag}'`);
  // close button dismisses
  { const p = await (await browser.newContext()).newPage(); await p.goto(BASE + '/?lang=en'); await p.waitForSelector('#homePopupModal.show', { timeout: 8000 }).catch(() => {});
    await p.click('.home-popup-close').catch(() => {}); await p.waitForTimeout(800); check('Popup can be closed', await p.locator('#homePopupModal.show').count() === 0); await p.close(); }
  // inactive -> hidden
  sql(`update "HomePopups" set "IsActive"=false where "Id"=${pid}`); r = await visibleOnHome('Pop ' + tag); check('Deactivated popup is NOT shown', !r.shown && !r.hasTitle, JSON.stringify(r));
  // expired window -> hidden
  sql(`update "HomePopups" set "IsActive"=true,"EndDateUtc"=now() - interval '1 day' where "Id"=${pid}`); r = await visibleOnHome('Pop ' + tag); check('Expired popup is NOT shown', !r.shown && !r.hasTitle, JSON.stringify(r));
  // future start -> hidden
  sql(`update "HomePopups" set "EndDateUtc"=null,"StartDateUtc"=now() + interval '2 days' where "Id"=${pid}`); r = await visibleOnHome('Pop ' + tag); check('Not-yet-started popup is NOT shown', !r.shown && !r.hasTitle, JSON.stringify(r));
  // once per session -> second visit in same browser context hidden
  sql(`update "HomePopups" set "StartDateUtc"=null,"ShowOncePerSession"=true where "Id"=${pid}`);
  { const ctx = await browser.newContext(); const p2 = await ctx.newPage(); await p2.goto(BASE + '/?lang=en'); await p2.waitForTimeout(1800); const first = { shown: await p2.locator('#homePopupModal.show').count() > 0 }; await p2.goto(BASE + '/?lang=en'); await p2.waitForTimeout(1800); const again = await p2.locator('#homePopupModal.show').count() > 0; check('Once-per-session: shown first time, not on second visit', first.shown && !again, `first=${first.shown} again=${again}`); await ctx.close(); }
  // XSS in popup text is escaped
  sql(`update "HomePopups" set "ShowOncePerSession"=false,"TitleEN"='<img src=x onerror=window.__pop=1>${tag}',"IsActive"=true where "Id"=${pid}`);
  { const p = await (await browser.newContext()).newPage(); await p.goto(BASE + '/?lang=en'); await p.waitForTimeout(1500); check('Popup title HTML is escaped (no script execution)', (await p.evaluate(() => window.__pop)) !== 1); await p.close(); }
  sql(`delete from "HomePopups" where "Id"=${pid}`);

  // ---------- Usage statistics accuracy
  const pub = await (await browser.newContext()).newPage(); const N = 7;
  for (let i = 0; i < N; i++) await pub.goto(`${BASE}/About?lang=en&usage=${tag}`);
  await pub.goto(`${BASE}/DoesNotExist-${tag}`);
  await pub.waitForTimeout(2500);
  const dbCount = +sql(`select count(*) from "UsageLogs" where "QueryString" like '%usage=${tag}%'`);
  check(`Each public visit is logged exactly once (${N} visits)`, dbCount === N, 'db=' + dbCount);
  const bkk = new Date(Date.now() + 7 * 3600e3).toISOString().slice(0, 10);
  await a.goto(`${BASE}/Admin/UsageStatistic?dateFrom=${bkk}&dateTo=${bkk}&keyword=DoesNotExist-${tag}`);
  const html = await a.content(); const txt = await a.innerText('body');
  const rows = await a.locator('table tbody tr').filter({ hasText: 'DoesNotExist-' + tag }).count();
  check('Admin keyword filter finds exactly the one matching request', rows === 1, `rows=${rows}`);
  const total = sql(`select count(*) from "UsageLogs" where "AccessedAt" >= (date_trunc('day', now() at time zone 'Asia/Bangkok') at time zone 'Asia/Bangkok') and ("PageName" ilike '%${tag}%' or "Path" ilike '%${tag}%' or "QueryString" ilike '%${tag}%')`);
  check('Failed request (404) is counted as failed', +sql(`select count(*) from "UsageLogs" where "Path" ilike '%DoesNotExist-${tag}%' and not "IsSuccess"`) === 1);
  const dayQ = `select count(*) from "UsageLogs" where ("AccessedAt" at time zone 'Asia/Bangkok')::date = '${bkk}'`;
  const before = +sql(dayQ); await a.goto(`${BASE}/Admin/UsageStatistic?dateFrom=${bkk}&dateTo=${bkk}`); const after = +sql(dayQ);
  const cells = (await a.locator('tr:has(td.fw-medium:text-is("' + bkk + '")) td').allInnerTexts()).map(t => t.trim().replace(/,/g, ''));
  const shown = +cells[1];
  check('Daily table: Bangkok date row total is consistent with the database (between counts before/after the page load)', shown >= before && shown <= after, `before=${before} shown=${shown} after=${after}`);
  const uiTime = (await a.locator('table tbody tr td.text-nowrap.text-muted').first().innerText()).trim();
  const dbLatest = sql(`select to_char("AccessedAt" at time zone 'Asia/Bangkok','MM-DD HH24:MI') from "UsageLogs" order by "Id" desc limit 1`);
  check('Latest-log time is shown in Bangkok time', uiTime.startsWith(dbLatest.slice(0, 5)) , `ui=${uiTime} db=${dbLatest}`);

  // ---------- Media library picker page
  await a.goto(BASE + '/Admin/MediaLibrary/Upload'); await a.setInputFiles('input[type=file]', PNG);
  const sel = await a.$('#UsageType'); if (sel) await a.selectOption('#UsageType', { index: 1 }).catch(() => {});
  await Promise.all([a.waitForNavigation(), a.click('form[action*="Upload"] button[type=submit]')]);
  const mid = sql(`select max("Id") from "MediaFiles"`);
  await a.goto(BASE + '/Admin/MediaLibrary/Picker'); const pickerOk = await a.locator('.copy-url-btn').count();
  check('Media picker lists uploaded files with a Copy URL button', pickerOk >= 1, 'buttons=' + pickerOk);
  const editors = sql(`select 1`) && require('child_process').execSync('git grep -l "Picker" -- Areas/Admin/Views Views wwwroot/js', { cwd: process.env.REPO || '.', stdio: ['ignore', 'pipe', 'ignore'] }).toString().split('\n').filter(x => x && !/MediaLibrary\/Picker\.cshtml/.test(x));
  console.log('INFO  files referencing the picker besides its own page:', editors.length ? editors.join(',') : 'none (picker is not wired into any editor — feature not present)');
  await a.goto(`${BASE}/Admin/MediaLibrary`); await Promise.all([a.waitForNavigation().catch(() => {}), a.locator(`form:has(input[name=id][value="${mid}"]) button.admin-action-btn-delete`).first().click()]);
  console.log(`${n - f}/${n} passed`); await browser.close(); process.exit(f ? 1 : 0);
})();
