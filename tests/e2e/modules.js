// Generic Admin CRUD smoke for modules not covered elsewhere: create -> list -> edit -> list -> (public reflection) -> delete.
// Auto-fills visible inputs with a unique tag. LOCAL TEST instance only. Status is reported per step; nothing is masked.
const { chromium } = require('playwright'); const { execFileSync } = require('child_process');
const BASE = process.env.E2E_BASE, PW = process.env.E2E_ADMIN_PASSWORD;
const sql = q => execFileSync(process.env.PSQL, ['-At', '-c', q, process.env.PGURL]).toString().trim();
let fails = 0, n = 0; const check = (name, ok, d = '') => { n++; if (!ok) fails++; console.log(`${ok ? 'PASS' : 'FAIL'}  ${name} ${d}`); };
const tag = 'MD' + Date.now().toString().slice(-6);
const MODULES = (process.env.ONLY ? process.env.ONLY.split(',') : null);
// name: controller, field to find on list page after create (the primary text field name), public path to look on (optional)
const defs = [
  { c: 'HomePopup', primary: /Title(EN)?$/, pub: '/?lang=en' },
  { c: 'ProductSale', primary: null },
  { c: 'AboutHistory', primary: /Title(EN)?$/, pub: '/About?lang=en' },
  { c: 'BrandPartner', primary: /Name(EN)?$|Title(EN)?$/, pub: '/About?lang=en' },
  { c: 'StaffProfile', primary: /FullName(EN)?$|Name(EN)$/, pub: '/About?lang=en' },
  { c: 'SeoRedirect', primary: /FromPath|OldUrl|Source/ },
  { c: 'SeoSetting', primary: null },
  { c: 'Service', primary: null, pub: '/Services?lang=en' },
  { c: 'Activity', primary: null, pub: '/Activity?lang=en' },
];
(async () => {
  const browser = await chromium.launch(); const ctx = await browser.newContext(); const a = await ctx.newPage(); a.on('dialog', d => d.accept());
  const errs = []; a.on('pageerror', e => errs.push(e.message));
  await a.goto(BASE + '/Admin/Account/Login'); await a.fill('#UsernameOrEmail', 'admin'); await a.fill('#Password', PW);
  await Promise.all([a.waitForNavigation(), a.click('button:has-text("Sign In")')]);
  const pub = await (await browser.newContext()).newPage();
  const fill = async (suffix) => {
    const info = await a.evaluate(({ tag, suffix }) => {
      const out = []; const f = [...document.querySelectorAll('form')].find(f => f.querySelector('input[name],textarea[name]') && !/Logout|Language/i.test(f.action)) ;
      if (!f) return out;
      for (const el of f.querySelectorAll('input,textarea,select')) {
        if (!el.name || el.type === 'hidden' || el.type === 'file' || el.type === 'submit' || el.disabled || el.type === 'password') continue;
        if (el.type === 'checkbox' || el.type === 'radio') continue;
        let v;
        if (el.tagName === 'SELECT') { if (el.value) continue; const o = [...el.options].find(o => o.value); v = o ? o.value : ''; }
        else if (el.type === 'number') { if (el.value !== '') continue; v = el.min ? String(Math.max(+el.min, 1)) : '5'; }
        else if (el.type === 'email') v = `x-${tag.toLowerCase()}@qa.invalid`;
        else if (el.type === 'url') v = 'https://example.com/' + tag;
        else if (el.type === 'date') v = '2026-12-01'; else if (el.type === 'datetime-local') v = '2026-12-01T10:00';
        else if (/Path|Url|Link/i.test(el.name)) v = '/' + tag.toLowerCase() + suffix; else if (/Slug/i.test(el.name)) v = tag.toLowerCase() + suffix;
        else if (/Color|Colour/i.test(el.name)) v = '#336699'; else if (/Phone|Tel/i.test(el.name)) v = '0800000000'; else v = `${tag}${suffix} ${el.name}`.slice(0, el.maxLength > 0 ? el.maxLength : 200);
        if (true) { el.value = v; if (el.closest('.wysiwyg-editor-wrap')) { const ed = el.closest('.wysiwyg-editor-wrap').querySelector('.wysiwyg-editor'); if (ed) ed.innerHTML = '<p>' + v + '</p>'; } }
        out.push(el.name);
      }
      return out;
    }, { tag, suffix });
    return info;
  };
  const submit = () => Promise.all([a.waitForNavigation({ timeout: 20000 }).catch(() => {}), a.click('form:has(button[type=submit]):not([action*="Logout"]) >> button[type=submit]:visible >> nth=-1')]);
  for (const d of defs) {
    if (MODULES && !MODULES.includes(d.c)) continue;
    const before = sql(`select count(*) from information_schema.tables where table_schema='public'`);
    await a.goto(`${BASE}/Admin/${d.c}`); const t0 = (await a.title()); check(`[${d.c}] list loads`, !/error|404/i.test(t0), t0);
    const createHref = await a.$eval('a[href*="/Create"]', e => e.getAttribute('href')).catch(() => null);
    if (!createHref) { check(`[${d.c}] has Create link`, false); continue; }
    await a.goto(BASE + createHref); const names = await fill('-c'); for (const fi of await a.$$('form input[type=file]')) { const nm = (await fi.getAttribute('name')) || ''; if (/Image|Photo|Logo/i.test(nm) && process.env.TESTPNG) await fi.setInputFiles(process.env.TESTPNG).catch(() => {}); }
    const isErr0 = errs.length;
    await submit();
    const body = await a.content(); const url = a.url();
    const created = body.includes(tag + '-c') || url.includes('/Create') === false;
    check(`[${d.c}] create submits (no 500, left Create page)`, !/Unhandled|Exception|Error 500/i.test(body) && !url.includes('/Create'), url.replace(BASE, ''));
    if (url.includes('/Create')) { const msgs = await a.$$eval('.text-danger,.validation-summary-errors,.alert-danger', e => e.map(x => x.textContent.trim()).filter(Boolean).join(' | ')); console.log('   validation:', msgs.slice(0, 300)); continue; }
    await a.goto(`${BASE}/Admin/${d.c}`); const listHtml = await a.content();
    check(`[${d.c}] created record visible in list`, listHtml.toLowerCase().includes((tag + '-c').toLowerCase()));
    const editHref = await a.evaluate((t) => { const w = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT); let nd; while ((nd = w.nextNode())) { if (nd.nodeValue.toLowerCase().includes(t.toLowerCase())) { let e = nd.parentElement; while (e && !e.querySelector('a[href*="/Edit"]')) e = e.parentElement; if (e) return e.querySelector('a[href*="/Edit"]').getAttribute('href'); } } return null; }, tag + '-c');
    if (editHref) {
      await a.goto(BASE + editHref); await fill('-e'); await submit();
      const url2 = a.url(); check(`[${d.c}] edit saves (left Edit page)`, !url2.includes('/Edit'), url2.replace(BASE, ''));
      await a.goto(`${BASE}/Admin/${d.c}`); check(`[${d.c}] edited value visible in list`, (await a.content()).toLowerCase().includes((tag + '-e').toLowerCase()));
    } else check(`[${d.c}] has Edit link`, false);
    if (d.pub) { await pub.goto(BASE + d.pub); const h = await pub.content(); console.log(`   [${d.c}] public page shows value: ${h.includes(tag + '-e')} (informational — inactive/unpublished records may be hidden)`); }
    const rid = (editHref || '').split('/').pop().split('?')[0]; const delForm = a.locator(`form[action$="/Delete/${rid}"] button[type=submit], form[action*="/Delete/${rid}?"] button[type=submit]`).first();
    if (await delForm.count()) { await Promise.all([a.waitForNavigation({ timeout: 20000 }).catch(() => {}), delForm.click()]); await a.goto(`${BASE}/Admin/${d.c}`); check(`[${d.c}] deleted record gone from list`, !(await a.content()).toLowerCase().includes((tag + '-e').toLowerCase())); }
    else console.log(`   [${d.c}] no Delete button found (NOT_TESTED)`);
  }
  check('No JavaScript page errors in admin', errs.length === 0, errs.slice(0, 2).join(' | '));
  console.log(`${n - fails}/${n} passed`); await browser.close(); process.exit(fails ? 1 : 0);
})();
