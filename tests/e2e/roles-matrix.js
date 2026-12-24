// E2E: for every system role (+ a custom role) log in through the browser and verify, per URL, that access
// equals what the role's permission set (read from the TEST database) says. LOCAL TEST instance only.
// env: E2E_BASE, E2E_ADMIN_PASSWORD, E2E_USER_PASSWORD, PSQL (path to psql.exe), PGURL (postgres uri w/ credentials)
const { chromium } = require('playwright'); const { execFileSync } = require('child_process'); const fs = require('fs'), path = require('path');
const BASE = process.env.E2E_BASE || 'http://127.0.0.1:5299', ADMIN_PW = process.env.E2E_ADMIN_PASSWORD, USER_PW = process.env.E2E_USER_PASSWORD;
const OUT = path.join(__dirname, '..', '..', 'docs', 'qa', 'admin-audit');
const sql = q => execFileSync(process.env.PSQL, ['-At', '-F', '|', '-c', q, process.env.PGURL]).toString().trim().split(/\r?\n/).filter(Boolean);
const URLS = [ // [url, required permission]
  ['/Admin', 'Dashboard.View'], ['/Admin/Banner', 'Banner.View'], ['/Admin/Banner/Create', 'Banner.Create'],
  ['/Admin/Category', 'Category.View'], ['/Admin/Product', 'Product.View'], ['/Admin/Product/Create', 'Product.Create'],
  ['/Admin/ProductSale', 'ProductSale.View'], ['/Admin/ProductSale/Create', 'ProductSale.Edit'],
  ['/Admin/AboutHistory', 'About.View'], ['/Admin/AboutHistory/Create', 'About.Edit'],
  ['/Admin/Service', 'Service.View'], ['/Admin/Service/Create', 'Service.Edit'],
  ['/Admin/Activity', 'Activity.View'], ['/Admin/Activity/Create', 'Activity.Edit'],
  ['/Admin/QuotationRequest', 'Quotation.View'], ['/Admin/ContactMessage', 'ContactMessage.View'], ['/Admin/EmailLog', 'EmailLog.View'],
  ['/Admin/MediaLibrary', 'Media.View'], ['/Admin/SeoSetting', 'Seo.View'], ['/Admin/SiteText', 'SiteText.View'],
  ['/Admin/SiteSetting', 'SiteSetting.View'], ['/Admin/FooterContact', 'FooterContact.View'], ['/Admin/UsageStatistic', 'UsageStatistic.View'],
  ['/Admin/AdminUser', 'AdminUser.View'], ['/Admin/AdminUser/Create', 'AdminUser.Create'],
  ['/Admin/AdminRole', 'Role.View'], ['/Admin/AdminRole/Create', 'Role.Create'], ['/Admin/Manual', 'Manual.View'],
];
(async () => {
  const browser = await chromium.launch(); const results = []; let bad = 0;
  const login = async (u, pw) => { const ctx = await browser.newContext(); const p = await ctx.newPage(); await p.goto(BASE + '/Admin/Account/Login');
    await p.fill('#UsernameOrEmail', u); await p.fill('#Password', pw); await Promise.all([p.waitForNavigation(), p.click('button:has-text("Sign In")')]); return p; };
  // create one user per role via the admin UI (idempotent)
  const admin = await login('admin', ADMIN_PW);
  const roles = sql(`select "RoleKey","RoleName" from "AdminRoles" where not "IsDelete" and "IsActive" order by "Id"`).map(l => l.split('|'));
  for (const [key, name] of roles) {
    const uname = 'qa_' + key.toLowerCase();
    if (sql(`select 1 from "AdminUsers" where "Username"='${uname}'`).length) continue;
    await admin.goto(BASE + '/Admin/AdminUser/Create'); await admin.fill('#Username', uname); await admin.fill('#Email', uname + '@example.test');
    await admin.fill('#Password', USER_PW); await admin.fill('#ConfirmPassword', USER_PW); await admin.selectOption('#AdminRoleId', { label: name });
    await Promise.all([admin.waitForNavigation(), admin.click('form:has(#Username) button[type=submit]')]);
  }
  for (const [key] of roles) {
    const perms = new Set(sql(`select p."PermissionKey" from "AdminRolePermissions" rp join "AdminPermissions" p on p."Id"=rp."AdminPermissionId" join "AdminRoles" r on r."Id"=rp."AdminRoleId" where r."RoleKey"='${key}' and p."IsActive"`));
    const page = await login('qa_' + key.toLowerCase(), USER_PW);
    const row = { role: key, mismatches: [], checked: 0 };
    for (const [url, need] of URLS) {
      const expected = key === 'SuperAdmin' || perms.has(need);
      const r = await page.goto(BASE + url); const ok = r.status() === 200 && !/AccessDenied|Login/.test(page.url());
      row.checked++; if (ok !== expected) { row.mismatches.push(`${url} need ${need}: expected ${expected ? 'allow' : 'deny'}, got ${ok ? 'allow' : 'deny'} (${r.status()})`); }
    }
    await page.goto(BASE + '/Admin'); await page.screenshot({ path: path.join(OUT, 'Evidence', 'After', 'p0', `role-${key}-home.png`), fullPage: true }).catch(() => {});
    row.menu = [...new Set(await page.$$eval('.sidebar-nav a.nav-link', a => a.map(x => x.textContent.trim())))];
    bad += row.mismatches.length; results.push(row); console.log(`${row.mismatches.length ? 'FAIL' : 'PASS'} ${key}: ${row.checked} urls checked, ${row.mismatches.length} mismatches`, row.mismatches.join('; '));
  }
  fs.writeFileSync(path.join(OUT, 'TestResults', 'e2e-roles-matrix.json'), JSON.stringify(results, null, 2));
  await browser.close(); process.exit(bad ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
