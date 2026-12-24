// Crawl every admin GET page (as SuperAdmin) + public pages at desktop/tablet/mobile: status, console/page errors,
// failed requests, broken images, horizontal overflow. LOCAL TEST instance only.
const { chromium } = require('playwright'); const fs = require('fs'), path = require('path');
const BASE = process.env.E2E_BASE || 'http://127.0.0.1:5299', PW = process.env.E2E_ADMIN_PASSWORD;
const OUT = path.join(__dirname, '..', '..', 'docs', 'qa', 'admin-audit', 'TestResults');
const VIEWPORTS = { desktop: [1366, 900], tablet: [820, 1180], mobile: [390, 844] };
(async () => {
  const browser = await chromium.launch(); const findings = []; const seen = new Set(); const pages = [];
  const ctx0 = await browser.newContext(); const p0 = await ctx0.newPage();
  await p0.goto(BASE + '/Admin/Account/Login'); await p0.fill('#UsernameOrEmail', 'admin'); await p0.fill('#Password', PW);
  await Promise.all([p0.waitForNavigation(), p0.click('button:has-text("Sign In")')]);
  const state = await ctx0.storageState();
  // discover admin links from the sidebar, then follow in-area links one level (index pages -> create/edit/details)
  const queue = ['/Admin']; const patCount = {};
  const publicQ = ['/', '/Product', '/Services', '/Activity', '/About', '/Contact', '/Quotation', '/Privacy', '/sitemap.xml', '/robots.txt'];
  while (queue.length && pages.length < 400) {
    const u = queue.shift(); if (seen.has(u)) continue; seen.add(u);
    const r = await p0.goto(BASE + u).catch(e => null); if (!r) { findings.push({ url: u, type: 'nav-fail' }); continue; }
    pages.push(u);
    const links = await p0.$$eval('a[href^="/Admin"]', a => a.map(x => x.getAttribute('href').split('#')[0]));
    for (const l of links) { const pat = l.replace(/\d+/g, '{id}'); patCount[pat] = (patCount[pat] || 0); if (!seen.has(l) && patCount[pat] < 2 && !/Logout|Delete|ToggleActive|Print|Download|Export/.test(l)) { patCount[pat]++; queue.push(l); } }
  }
  console.log('admin pages discovered:', pages.length);
  const targets = [...pages.map(u => ({ u, admin: true })), ...publicQ.map(u => ({ u, admin: false }))];
  for (const [vp, [w, h]] of Object.entries(VIEWPORTS)) {
    for (const admin of [true, false]) {
      const ctx = await browser.newContext({ viewport: { width: w, height: h }, storageState: admin ? state : undefined }); let page = await ctx.newPage();
      let cur = ''; const errs = [];
      const attach = pg => {
        pg.on('console', m => { if (m.type() === 'error') errs.push('console: ' + m.text().slice(0, 160)); });
        pg.on('pageerror', e => errs.push('pageerror: ' + e.message.slice(0, 160)));
        pg.on('requestfailed', r => errs.push('requestfailed: ' + r.url().replace(BASE, '') + ' ' + (r.failure()?.errorText || '')));
        pg.on('response', r => { if (r.status() >= 400 && r.url().startsWith(BASE)) errs.push(`http ${r.status()}: ` + r.url().replace(BASE, '')); });
      };
      attach(page);
      for (const t of targets.filter(t => t.admin === admin)) {
        errs.length = 0; cur = t.u;
        const r = await page.goto(BASE + t.u, { waitUntil: 'networkidle', timeout: 30000 }).catch(e => null);
        if (!r) { findings.push({ vp, url: t.u, type: 'timeout' }); continue; }
        if (r.status() >= 400 && !/^\/Admin\/\w+\/(Edit|Details|Detail|Items|Permissions|Clone|ChangePassword)/.test(t.u)) findings.push({ vp, url: t.u, type: 'status', detail: r.status() });
        let m; try { m = await page.evaluate(() => ({
          overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
          broken: [...document.images].filter(i => i.complete && i.naturalWidth === 0 && i.src && !i.src.startsWith('data:')).map(i => i.getAttribute('src')),
        })); } catch (e) { findings.push({ vp, url: t.u, type: 'page-crash', detail: String(e.message).slice(0, 80) }); page = await ctx.newPage(); attach(page); continue; }
        if (m.overflow > 1) findings.push({ vp, url: t.u, type: 'h-overflow', detail: m.overflow + 'px' });
        for (const b of m.broken) findings.push({ vp, url: t.u, type: 'broken-image', detail: b });
        for (const e of new Set(errs)) findings.push({ vp, url: t.u, type: 'error', detail: e });
      }
      await ctx.close();
    }
  }
  const uniq = [...new Map(findings.map(f => [JSON.stringify(f), f])).values()];
  fs.writeFileSync(path.join(OUT, 'crawl-findings.json'), JSON.stringify({ adminPages: pages, findings: uniq }, null, 1));
  console.log('findings:', uniq.length); const by = {}; for (const f of uniq) by[f.type] = (by[f.type] || 0) + 1; console.log(by);
  await browser.close();
})().catch(e => { console.error(e); process.exit(2); });
