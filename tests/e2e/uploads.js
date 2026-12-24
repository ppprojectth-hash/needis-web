// BUG-003 / BUG-011: every upload endpoint rejects disguised/corrupt files and stores sanitised SVG. LOCAL TEST instance only.
const { chromium } = require('playwright'); const { execFileSync } = require('child_process'); const fs = require('fs'), path = require('path'), os = require('os');
const BASE = process.env.E2E_BASE || 'http://127.0.0.1:5299', PW = process.env.E2E_ADMIN_PASSWORD;
const OUT = path.join(__dirname, '..', '..', 'docs', 'qa', 'admin-audit');
const WWW = process.env.E2E_WWWROOT || path.join(__dirname, '..', '..', 'wwwroot');
const sql = q => execFileSync(process.env.PSQL, ['-At', '-c', q, process.env.PGURL]).toString().trim();
const results = []; const check = (n, ok, d = '') => { results.push({ name: n, ok, detail: d }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${n} ${d}`); };
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'up-'));
const mk = (n, buf) => { const p = path.join(tmp, n); fs.writeFileSync(p, buf); return p; };
const PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64');
const good = mk('good.png', PNG), exe = mk('evil.png', 'MZ\x90\x00 pretend executable'), html = mk('page.png', '<html><script>alert(1)</script></html>');
const trunc = mk('trunc.png', PNG.subarray(0, 40)), php = mk('shell.php.png', 'plain text pretending to be an image (double extension)');
const svgEvil = mk('logo.svg', '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10" onload="alert(1)"><script>alert(1)</script><rect width="5" height="5" fill="#f00"/><a href="javascript:alert(1)"><circle r="2"/></a></svg>');
const svgDtd = mk('xxe.svg', '<?xml version="1.0"?><!DOCTYPE svg [<!ENTITY x SYSTEM "file:///c:/windows/win.ini">]><svg xmlns="http://www.w3.org/2000/svg"><text>&x;</text></svg>');
const pdfBad = mk('b.pdf', 'MZ not a pdf'), pdfOk = mk('b-ok.pdf', '%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF');
(async () => {
  const browser = await chromium.launch(); const a = await (await browser.newContext()).newPage(); a.on('dialog', d => d.accept());
  await a.goto(BASE + '/Admin/Account/Login'); await a.fill('#UsernameOrEmail', 'admin'); await a.fill('#Password', PW);
  await Promise.all([a.waitForNavigation(), a.click('button:has-text("Sign In")')]);
  const tag = 'UP' + Date.now().toString().slice(-6); let n = 0;
  const send = async (btn) => { await a.click(btn); await a.waitForLoadState('load').catch(() => {}); await a.waitForTimeout(600); };
  const bodyText = async () => (await a.evaluate(() => document.body.innerText));
  const fetchHead = async url => { const r = await a.request.get(BASE + url); return { status: r.status(), h: r.headers(), body: await r.text() }; };

  // ---------- Banner (image input + SVG)
  const banner = async (file, title) => { await a.goto(BASE + '/Admin/Banner/Create'); await a.fill('#TitleEN', title); await a.fill('#TitleTH', 'ท'); await a.setInputFiles('#ImageFileInput', file); await send('form:has(#IsActive) button[type=submit]'); return sql(`select coalesce("ImagePath",'') from "HomeBanners" where "TitleEN"='${title}'`); };
  for (const [f, label] of [[exe, 'MZ executable as .png'], [html, 'HTML as .png'], [trunc, 'truncated PNG'], [php, 'double extension .php.png'], [svgDtd, 'SVG with DOCTYPE/entity']]) {
    const t = `BN${tag}${++n}`; const p = await banner(f, t); const rows = sql(`select count(*) from "HomeBanners" where "TitleEN"='${t}'`);
    check(`Banner rejects ${label}`, rows === '0', `rows=${rows}`);
  }
  let t = `BN${tag}ok`; let p = await banner(good, t);
  check('Banner accepts a real PNG', !!p, p);
  if (p) { const r = await fetchHead(p); check('Stored PNG served with nosniff + image/png', r.status === 200 && r.h['x-content-type-options'] === 'nosniff' && /image\/png/.test(r.h['content-type']), JSON.stringify({ s: r.status, n: r.h['x-content-type-options'], c: r.h['content-type'] })); }
  t = `BN${tag}svg`; p = await banner(svgEvil, t);
  check('Banner accepts SVG but stores a sanitised copy', !!p && p.endsWith('.svg'), p);
  if (p) {
    const disk = fs.readFileSync(path.join(WWW, p.replace(/^\//, '')), 'utf8');
    check('Stored SVG on disk has no script / handlers / javascript:', !/<script|onload|javascript:/i.test(disk) && /<rect/.test(disk), disk.slice(0, 120));
    const r = await fetchHead(p);
    check('SVG served with sandbox CSP + nosniff', /sandbox/.test(r.h['content-security-policy'] || '') && r.h['x-content-type-options'] === 'nosniff', r.h['content-security-policy']);
  }
  // clean up banners we created
  sql(`delete from "HomeBanners" where "TitleEN" like 'BN${tag}%'`);

  // ---------- Category (own helper)
  const cat = async (file, slug) => { await a.goto(BASE + '/Admin/Category/Create'); await a.fill('#CategoryNameEN', 'C ' + slug); await a.fill('#CategoryNameTH', 'ห ' + slug); await a.fill('#Slug', slug); await a.setInputFiles('input[type=file][name="ImageFile"]', file); await send('form:has(#IsActive) button[type=submit]'); return sql(`select count(*) from "ProductCategories" where "Slug"='${slug}'`); };
  check('Category rejects MZ-as-png', await cat(exe, 'bad-' + tag.toLowerCase()) === '0');
  check('Category accepts real PNG', await cat(good, 'ok-' + tag.toLowerCase()) === '1');

  // ---------- Product image + brochure
  const prodForm = async (slug, img, pdf) => { await a.goto(BASE + '/Admin/Product/Create'); await a.selectOption('#ProductCategoryId', { label: 'C ok-' + tag.toLowerCase() }); await a.fill('#ProductNameEN', 'P ' + slug); await a.fill('#ProductNameTH', 'ส ' + slug); await a.fill('#Slug', slug); await a.fill('#ShortDescriptionEN', 's'); await a.fill('#ShortDescriptionTH', 's'); if (img) await a.setInputFiles('input[type=file][name="MainImageFile"]', img); if (pdf) await a.setInputFiles('input[type=file][name="BrochureFile"]', pdf); await send('form:has(#IsActive) button[type=submit]'); return sql(`select count(*) from "Products" where "Slug"='${slug}'`); };
  check('Product rejects MZ-as-png main image', await prodForm('pb-' + tag.toLowerCase(), exe, null) === '0');
  check('Product rejects fake PDF brochure', await prodForm('pc-' + tag.toLowerCase(), null, pdfBad) === '0');
  check('Product accepts real PNG + PDF', await prodForm('pd-' + tag.toLowerCase(), good, pdfOk) === '1');

  // ---------- Activity cover (ImageUploadHelper path)
  const act = async (file, slug) => { await a.goto(BASE + '/Admin/Activity/Create'); await a.fill('#ActivitySlug', slug); await a.fill('#ActivityTitleEN', 'A ' + slug); await a.setInputFiles('input[type=file][name="CoverImageFile"]', file); await send('form:has(#IsActive) button[type=submit]'); return sql(`select count(*) from "Activities" where "ActivitySlug"='${slug}'`); };
  check('Activity cover rejects MZ-as-png', await act(exe, 'ab-' + tag.toLowerCase()) === '0');
  check('Activity cover accepts real PNG', await act(good, 'ao-' + tag.toLowerCase()) === '1');

  // ---------- Media library
  const media = async (file, ) => { await a.goto(BASE + '/Admin/MediaLibrary/Upload'); await a.setInputFiles('input[type=file][name="File"]', file); const before = sql(`select count(*) from "MediaFiles"`); await send('form:has(input[name="File"]) button[type=submit]'); return Number(sql(`select count(*) from "MediaFiles"`)) - Number(before); };
  check('Media library rejects MZ-as-png', await media(exe) === 0);
  check('Media library rejects script-bearing SVG with DOCTYPE', await media(svgDtd) === 0);
  check('Media library accepts real PNG', await media(good) === 1);
  check('Media library stores sanitised SVG', await media(svgEvil) === 1);
  const svgPath = sql(`select "FileUrl" from "MediaFiles" where "FileExtension"='.svg' order by "Id" desc limit 1`);
  if (svgPath) check('Media-library SVG on disk is sanitised', !/<script|onload|javascript:/i.test(fs.readFileSync(path.join(WWW, svgPath.replace(/^\//, '')), 'utf8')));

  // cleanup test data (local test DB only)
  sql(`delete from "Products" where "Slug" like '%${tag.toLowerCase()}'`); sql(`delete from "ProductCategories" where "Slug" like '%${tag.toLowerCase()}'`); sql(`delete from "Activities" where "ActivitySlug" like '%${tag.toLowerCase()}'`);
  fs.writeFileSync(path.join(OUT, 'TestResults', 'e2e-uploads.json'), JSON.stringify(results, null, 2));
  const nbad = results.filter(r => !r.ok).length; console.log(`${results.length - nbad}/${results.length} passed`); await browser.close(); process.exit(nbad ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
