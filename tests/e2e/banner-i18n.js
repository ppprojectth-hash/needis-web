// Banner (upload validation, schedule, active toggle, delete) -> public home, plus TH/EN switch. LOCAL TEST instance only.
const { chromium } = require('playwright'); const { execFileSync } = require('child_process'); const fs = require('fs'), path = require('path'), os = require('os');
const BASE = process.env.E2E_BASE || 'http://127.0.0.1:5299', PW = process.env.E2E_ADMIN_PASSWORD;
const OUT = path.join(__dirname, '..', '..', 'docs', 'qa', 'admin-audit');
const sql = q => execFileSync(process.env.PSQL, ['-At', '-c', q, process.env.PGURL]).toString().trim();
const results = []; const check = (n, ok, d = '') => { results.push({ name: n, ok, detail: d }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${n} ${d}`); };
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'bn-'));
const png = path.join(tmp, 'ok.png'); fs.writeFileSync(png, Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64'));
const bad = path.join(tmp, 'evil.exe.png'); fs.writeFileSync(bad, 'MZ not an image');
const txt = path.join(tmp, 'x.txt'); fs.writeFileSync(txt, 'hello');
(async () => {
  const browser = await chromium.launch(); const a = await (await browser.newContext()).newPage(); a.on('dialog', d => d.accept());
  await a.goto(BASE + '/Admin/Account/Login'); await a.fill('#UsernameOrEmail', 'admin'); await a.fill('#Password', PW);
  await Promise.all([a.waitForNavigation(), a.click('button:has-text("Sign In")')]);
  const pub = await (await browser.newContext()).newPage();
  const tag = 'BN' + Date.now().toString().slice(-6);
  const count = () => Number(sql(`select count(*) from "HomeBanners"`));
  const save = () => Promise.all([a.waitForNavigation(), a.click('form:has(#IsActive) button[type=submit]')]);
  const fillBanner = async (title, file) => {
    await a.goto(BASE + '/Admin/Banner/Create');
    await a.fill('#TitleEN', title + ' EN'); await a.fill('#TitleTH', title + ' ไทย');
    if (file) await a.setInputFiles('#ImageFileInput', file);
  };

  const before = count();
  // invalid uploads rejected, nothing stored
  await fillBanner('Bad ' + tag, txt); await save();
  check('Non-image upload rejected (.txt as image)', count() === before && /Admin\/Banner\/Create/i.test(a.url()), a.url());
  await fillBanner('Bad2 ' + tag, bad); await save();
  check('BUG-011: non-image bytes with .png extension are rejected', count() === before, 'banners stored: ' + (count() - before));
  const fakeStored = sql(`select count(*) from "HomeBanners" where "TitleEN"='Bad2 ${tag} EN'`) === '1';

  // valid banner
  await fillBanner('Ok ' + tag, png); await save();
  const row = sql(`select "Id"||'|'||coalesce("ImagePath",'') from "HomeBanners" where "TitleEN"='Ok ${tag} EN'`);
  const [id, img] = row.split('|');
  check('Banner created with image path (DB)', !!id && !!img, row);
  const imgRes = await pub.request.get(BASE + img.startsWith('/') ? BASE + img : BASE + '/' + img);
  check('Uploaded image served 200 as image/*', imgRes.status() === 200 && /image\//.test(imgRes.headers()['content-type'] || ''), imgRes.status() + ' ' + imgRes.headers()['content-type']);

  await pub.goto(BASE + '/?lang=en'); const en = await pub.content();
  check('Active banner on public home (EN title)', en.includes('Ok ' + tag + ' EN'));
  await pub.goto(BASE + '/Language/Change?lang=th&returnUrl=%2F'); const th = await pub.content();
  check('Thai language shows Thai title', th.includes('Ok ' + tag + ' ไทย') && !th.includes('Ok ' + tag + ' EN'));
  await pub.goto(BASE + '/Language/Change?lang=en&returnUrl=https%3A%2F%2Fevil.example%2F');
  check('Language switch ignores external returnUrl (no open redirect)', new URL(pub.url()).host === new URL(BASE).host, pub.url());
  await pub.goto(BASE + '/Language/Change?lang=xx&returnUrl=%2F');
  check('Unsupported language does not break site', (await pub.goto(BASE + '/')).status() === 200);

  // inactive
  await a.goto(BASE + `/Admin/Banner/Edit/${id}`); await a.uncheck('#IsActive'); await save();
  await pub.goto(BASE + '/?lang=en'); check('Inactive banner hidden', !(await pub.content()).includes('Ok ' + tag + ' EN'));
  // expired
  await a.goto(BASE + `/Admin/Banner/Edit/${id}`); await a.check('#IsActive');
  const d = new Date(Date.now() - 5 * 864e5).toISOString().slice(0, 10); await a.fill('[name=EndDate]', d); await save();
  await pub.goto(BASE + '/?lang=en'); check('Expired banner (EndDate 5 days ago) hidden', !(await pub.content()).includes('Ok ' + tag + ' EN'), 'EndDate ' + sql(`select "EndDate" from "HomeBanners" where "Id"=${id}`));
  // future start
  await a.goto(BASE + `/Admin/Banner/Edit/${id}`); await a.fill('[name=EndDate]', '');
  const f = new Date(Date.now() + 10 * 864e5).toISOString().slice(0, 10); await a.fill('[name=StartDate]', f); await save();
  await pub.goto(BASE + '/?lang=en'); check('Not-yet-started banner hidden', !(await pub.content()).includes('Ok ' + tag + ' EN'));
  // delete
  await a.goto(BASE + '/Admin/Banner'); const r = a.locator('tr', { hasText: 'Ok ' + tag }); await r.locator('form[action*="Delete"] button').click(); await a.waitForLoadState();
  check('Banner deleted from DB', sql(`select count(*) from "HomeBanners" where "Id"=${id}`) === '0');
  if (fakeStored) { const fid = sql(`select "Id" from "HomeBanners" where "TitleEN"='Bad2 ${tag} EN'`); await a.goto(BASE + '/Admin/Banner'); await a.locator('tr', { hasText: 'Bad2 ' + tag }).locator('form[action*="Delete"] button').click(); await a.waitForLoadState(); }
  fs.writeFileSync(path.join(OUT, 'TestResults', 'e2e-banner-i18n.json'), JSON.stringify(results, null, 2));
  const nbad = results.filter(r => !r.ok).length; console.log(`${results.length - nbad}/${results.length} passed`); await browser.close(); process.exit(nbad ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
