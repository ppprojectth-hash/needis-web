// Site Settings, Footer Contact (edit + public reflection EN/TH, with DB snapshot/restore) and Media Library (upload/edit/delete).
// LOCAL TEST instance only: original rows are snapshotted in the TEST DB and restored at the end.
const { chromium } = require('playwright'); const { execFileSync } = require('child_process');
const BASE = process.env.E2E_BASE, PW = process.env.E2E_ADMIN_PASSWORD;
const sql = q => execFileSync(process.env.PSQL, ['-At', '-c', q, process.env.PGURL]).toString().trim();
let fails = 0, n = 0; const check = (name, ok, d = '') => { n++; if (!ok) fails++; console.log(`${ok ? 'PASS' : 'FAIL'}  ${name} ${d}`); };
const tag = 'ST' + Date.now().toString().slice(-6);
(async () => {
  sql('drop table if exists qa_bak_site; drop table if exists qa_bak_footer; create table qa_bak_site as select * from "SiteSettings"; create table qa_bak_footer as select * from "FooterContacts"');
  const browser = await chromium.launch(); const a = await (await browser.newContext()).newPage(); a.on('dialog', d => d.accept());
  const errs = []; a.on('pageerror', e => errs.push(e.message));
  await a.goto(BASE + '/Admin/Account/Login'); await a.fill('#UsernameOrEmail', 'admin'); await a.fill('#Password', PW);
  await Promise.all([a.waitForNavigation(), a.click('button:has-text("Sign In")')]);
  const pub = await (await browser.newContext()).newPage();
  try {
    // ---- Footer contact
    await a.goto(BASE + '/Admin/FooterContact');
    await a.fill('#AddressEN', 'Footer EN ' + tag); await a.fill('#AddressTH', 'ที่อยู่ ' + tag); await a.fill('#Phone', '02-000-' + tag.slice(-4)); await a.fill('#Email', `f-${tag.toLowerCase()}@qa.invalid`);
    await Promise.all([a.waitForNavigation(), a.click('form:has(#Phone) button[type=submit]')]);
    check('FooterContact saved (DB)', sql(`select count(*) from "FooterContacts" where "AddressEN"='Footer EN ${tag}'`) === '1');
    for (const [lang, needle] of [['en', 'Footer EN ' + tag], ['th', 'ที่อยู่ ' + tag]]) { await pub.goto(`${BASE}/?lang=${lang}`); const h = await pub.content(); check(`FooterContact reflected on public site (${lang})`, h.includes(needle) && h.includes('f-' + tag.toLowerCase())); }
    await a.goto(BASE + '/Admin/FooterContact'); await a.fill('#Email', 'not-an-email'); await Promise.all([a.waitForNavigation().catch(() => {}), a.click('form:has(#Phone) button[type=submit]')]);
    check('FooterContact rejects invalid e-mail (not saved)', sql(`select count(*) from "FooterContacts" where "Email"='not-an-email'`) === '0');
    // ---- Site setting
    await a.goto(BASE + '/Admin/SiteSetting');
    await a.fill('#CompanyNameEN', 'Co EN ' + tag); await a.fill('#CompanyNameTH', 'บริษัท ' + tag);
    await Promise.all([a.waitForNavigation(), a.click('form:has(#CompanyNameEN) button[type=submit]')]);
    check('SiteSetting saved (DB)', sql(`select count(*) from "SiteSettings" where "CompanyNameEN"='Co EN ${tag}'`) === '1');
    for (const [lang, needle] of [['en', 'Co EN ' + tag], ['th', 'บริษัท ' + tag]]) { await pub.goto(`${BASE}/?lang=${lang}`); check(`SiteSetting company name reflected (${lang})`, (await pub.content()).includes(needle)); }
    await a.goto(BASE + '/Admin/SiteSetting'); await a.fill('#MainColor', 'javascript:alert(1)');
    await Promise.all([a.waitForNavigation().catch(() => {}), a.click('form:has(#CompanyNameEN) button[type=submit]')]);
    check('SiteSetting rejects non-colour MainColor', sql(`select count(*) from "SiteSettings" where "MainColor" ilike '%javascript%'`) === '0');
    // ---- SEO setting + media (generic modules.js covers SEO redirect)
    await a.goto(BASE + '/Admin/MediaLibrary/Upload');
    await a.setInputFiles('input[type=file]', process.env.TESTPNG);
    const sel = await a.$('#UsageType'); if (sel) await a.selectOption('#UsageType', { index: 1 }).catch(() => {});
    await Promise.all([a.waitForNavigation(), a.click('form[action*="Upload"] button[type=submit]')]);
    const mid = sql(`select max("Id") from "MediaFiles"`); check('Media uploaded', !!mid, 'id=' + mid);
    await a.goto(`${BASE}/Admin/MediaLibrary/Edit/${mid}`); await a.fill('#TitleEN', 'Media ' + tag); await a.fill('#AltTextEN', 'Alt ' + tag);
    await Promise.all([a.waitForNavigation(), a.click('form:has(#TitleEN) button[type=submit]')]);
    check('Media edit saved', sql(`select "TitleEN"||'|'||"AltTextEN" from "MediaFiles" where "Id"=${mid}`) === `Media ${tag}|Alt ${tag}`);
    await a.goto(`${BASE}/Admin/MediaLibrary`); await Promise.all([a.waitForNavigation().catch(() => {}), a.locator(`form:has(input[name=id][value="${mid}"]):has(.admin-action-btn-delete) button.admin-action-btn-delete`).first().click()]);
    const left = sql(`select count(*) from "MediaFiles" where "Id"=${mid} and coalesce("IsDelete",false)=false`);
    check('Media delete removes it from the library', left === '0', 'remaining=' + left);
  } finally {
    sql('update "SiteSettings" s set "CompanyNameEN"=b."CompanyNameEN","CompanyNameTH"=b."CompanyNameTH","MainColor"=b."MainColor" from qa_bak_site b where b."Id"=s."Id"');
    sql('update "FooterContacts" f set "AddressEN"=b."AddressEN","AddressTH"=b."AddressTH","Phone"=b."Phone","Email"=b."Email" from qa_bak_footer b where b."Id"=f."Id"');
    sql('drop table qa_bak_site; drop table qa_bak_footer');
  }
  check('No JavaScript page errors in admin', errs.length === 0, errs.slice(0, 2).join(' | '));
  console.log(`${n - fails}/${n} passed`); await browser.close(); process.exit(fails ? 1 : 0);
})();
