// P0 E2E: role -> permissions -> user -> login -> menu -> allowed/denied -> revoke on live session -> persistence.
// Run against a LOCAL TEST instance only. Credentials come from environment variables (never committed):
//   E2E_BASE (default http://127.0.0.1:5299), E2E_ADMIN_PASSWORD, E2E_USER_PASSWORD
const { chromium } = require('playwright');
const fs = require('fs'); const path = require('path');
const BASE = process.env.E2E_BASE || 'http://127.0.0.1:5299';
const ADMIN_PW = process.env.E2E_ADMIN_PASSWORD, USER_PW = process.env.E2E_USER_PASSWORD;
const OUT = path.join(__dirname, '..', '..', 'docs', 'qa', 'admin-audit', 'Evidence', 'After', 'p0');
const RUN = Date.now().toString().slice(-6); // unique per run: script is re-runnable on the same DB
const results = [];
const check = (name, ok, detail = '') => { results.push({ name, ok, detail }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name} ${detail}`); };
const shot = (page, n) => page.screenshot({ path: path.join(OUT, n + '.png'), fullPage: true });

async function login(ctx, user, pw) {
  const page = await ctx.newPage();
  await page.goto(BASE + '/Admin/Account/Login');
  await page.fill('#UsernameOrEmail', user); await page.fill('#Password', pw);
  await Promise.all([page.waitForNavigation(), page.click('button[type=submit]')]);
  return page;
}
const menu = async page => [...new Set(await page.$$eval('.sidebar-nav a.nav-link', as => as.map(a => a.textContent.trim())))].sort();
const status = async (page, url) => (await page.goto(BASE + url)).status();
const denied = async (page, url) => { const r = await page.goto(BASE + url); return r.status() === 403 || /AccessDenied|Login/.test(page.url()); };

(async () => {
  const browser = await chromium.launch();
  const adminCtx = await browser.newContext({ viewport: { width: 1366, height: 900 } });
  const admin = await login(adminCtx, 'admin', ADMIN_PW);
  admin.on('dialog', d => d.accept());
  check('SuperAdmin login lands on admin home', /\/Admin\/?$/.test(admin.url()), admin.url());
  await shot(admin, '01-superadmin-dashboard');

  // 1. create role through the UI
  await admin.goto(BASE + '/Admin/AdminRole');
  await shot(admin, '02-roles-index');
  await admin.click('a:has-text("Add Role")');
  await admin.fill('#RoleKey', 'QaReviewer' + RUN); await admin.fill('#RoleName', 'QA Reviewer ' + RUN); await admin.fill('#Description', 'e2e role');
  await Promise.all([admin.waitForNavigation(), admin.click('button:has-text("Create Role")')]);
  check('Create role redirects to permission page', /AdminRole\/Permissions/.test(admin.url()), admin.url());
  const roleId = admin.url().match(/Permissions\/(\d+)/)[1];

  // duplicate (case-insensitive) must be rejected by UI
  await admin.goto(BASE + '/Admin/AdminRole/Create');
  await admin.fill('#RoleKey', ('qareviewer' + RUN)); await admin.fill('#RoleName', 'Another');
  await Promise.all([admin.waitForNavigation(), admin.click('button:has-text("Create Role")')]);
  check('Duplicate role key rejected', await admin.locator('text=already in use').count() > 0);
  await shot(admin, '03-duplicate-key-error');

  // 2. assign permissions (group select + individual)
  await admin.goto(BASE + `/Admin/AdminRole/Permissions/${roleId}`);
  for (const key of ['Dashboard.View', 'Product.View', 'Banner.View']) await admin.check(`input[data-key="${key}"]`);
  await shot(admin, '04-permissions-before-save');
  await Promise.all([admin.waitForNavigation(), admin.click('button:has-text("Save Permissions") >> nth=0')]);
  check('Permissions saved message', await admin.locator('text=3 permission(s) assigned').count() > 0);
  await admin.reload();
  const checked = await admin.$$eval('.perm-check:checked', e => e.map(x => x.dataset.key).sort());
  check('Permissions persist after refresh', JSON.stringify(checked) === JSON.stringify(['Banner.View', 'Dashboard.View', 'Product.View']), checked.join(','));

  // Select All / Clear All
  await admin.click('#btnSelectAll');
  check('Select All ticks every box', (await admin.$$eval('.perm-check:not(:checked)', e => e.length)) === 0);
  await admin.click('#btnClearAll');
  check('Clear All unticks every box', (await admin.$$eval('.perm-check:checked', e => e.length)) === 0);
  await admin.goto(BASE + `/Admin/AdminRole/Permissions/${roleId}`); // discard

  // 3. create user with the new role
  await admin.goto(BASE + '/Admin/AdminUser/Create');
  await admin.fill('#Username', 'qa_rev' + RUN); await admin.fill('#Email', 'qa_rev' + RUN + '@example.test'); await admin.fill('#Password', USER_PW); await admin.fill('#ConfirmPassword', USER_PW);
  await Promise.all([admin.waitForNavigation(), admin.click('form:has(#Username) button[type=submit]')]);
  check('User without role is rejected', /AdminUser\/Create/.test(admin.url()) && await admin.locator('text=select a role').count() > 0);
  await admin.fill('#Password', USER_PW); await admin.fill('#ConfirmPassword', USER_PW);
  await admin.selectOption('#AdminRoleId', { label: 'QA Reviewer ' + RUN });
  await Promise.all([admin.waitForNavigation(), admin.click('form:has(#Username) button[type=submit]')]);
  check('User created with new role', /AdminUser$|AdminUser\/?$/.test(admin.url()) && await admin.locator('text=qa_rev' + RUN).count() > 0, admin.url());
  await shot(admin, '05-users-index');

  // 4-7. login as the new user, menu + allowed/denied
  const revCtx = await browser.newContext({ viewport: { width: 1366, height: 900 } });
  const rev = await login(revCtx, 'qa_rev' + RUN, USER_PW);
  const m1 = await menu(rev);
  await shot(rev, '06-qa-reviewer-dashboard');
  check('Menu shows only granted items (Product Sales needs its own ProductSale.View)', JSON.stringify(m1) === JSON.stringify(['Dashboard', 'Home Banners', 'Products']), m1.join('|'));
  check('Allowed page opens (Products)', (await status(rev, '/Admin/Product')) === 200);
  check('Users page denied', await denied(rev, '/Admin/AdminUser'));
  check('Roles page denied', await denied(rev, '/Admin/AdminRole'));
  check('Product create form denied (no Product.Create)', await denied(rev, '/Admin/Product/Create'));
  check('About page denied', await denied(rev, '/Admin/AboutHistory'));
  check('Footer contact denied', await denied(rev, '/Admin/FooterContact'));
  await rev.goto(BASE + '/Admin/Product');
  const tok = await rev.$eval('input[name=__RequestVerificationToken]', e => e.value).catch(() => null);
  if (tok) {
    const r = await rev.evaluate(async t => { const f = new URLSearchParams({ __RequestVerificationToken: t }); const x = await fetch('/Admin/AboutHistory/Delete/1', { method: 'POST', body: f }); return x.status + ' ' + x.url; }, tok);
    check('Direct POST to forbidden endpoint is blocked', /^403|AccessDenied/.test(r), r);
  }

  // 8-9. grant on live session
  await admin.goto(BASE + `/Admin/AdminRole/Permissions/${roleId}`);
  await admin.check('input[data-key="Product.Create"]');
  await Promise.all([admin.waitForNavigation(), admin.click('button:has-text("Save Permissions") >> nth=0')]);
  check('Live session gets new permission without re-login', (await status(rev, '/Admin/Product/Create')) === 200);
  await admin.goto(BASE + `/Admin/AdminRole/Permissions/${roleId}`);
  await admin.uncheck('input[data-key="Product.Create"]');
  await Promise.all([admin.waitForNavigation(), admin.click('button:has-text("Save Permissions") >> nth=0')]);
  check('Revocation applies to live session immediately', await denied(rev, '/Admin/Product/Create'));
  await shot(rev, '07-revoked-denied');

  // 10. logout/login persistence
  await rev.goto(BASE + '/Admin/Product');
  await Promise.all([rev.waitForNavigation(), rev.click('form[action*="Logout"] button')]);
  check('Logout returns to login', /Login/.test(rev.url()));
  const rev2 = await login(revCtx, 'qa_rev' + RUN, USER_PW);
  check('Re-login keeps same permissions', JSON.stringify(await menu(rev2)) === JSON.stringify(m1));

  // deactivate on live session
  await admin.goto(BASE + '/Admin/AdminUser');
  await admin.locator('tr', { hasText: 'qa_rev' + RUN }).locator('form[action*="ToggleActive"] button').click().catch(() => {});
  await admin.waitForTimeout(500);
  if (await admin.locator('.swal2-confirm, .modal.show .btn-danger').count()) await admin.click('.swal2-confirm, .modal.show .btn-danger');
  await admin.waitForLoadState();
  check('Deactivated user loses live session access', await denied(rev2, '/Admin/Product'));

  // clone via UI
  await admin.goto(BASE + `/Admin/AdminRole/Clone/${roleId}`);
  await admin.fill('#RoleKey', 'QaReviewerCopy' + RUN); await admin.fill('#RoleName', 'QA Reviewer Copy ' + RUN);
  await Promise.all([admin.waitForNavigation(), admin.click('button:has-text("Clone Role")')]);
  const cloned = await admin.$$eval('.perm-check:checked', e => e.map(x => x.dataset.key).sort());
  check('Clone copies permissions', cloned.join() === 'Banner.View,Dashboard.View,Product.View', cloned.join());
  await shot(admin, '08-clone-result');

  // delete: in-use blocked, unused allowed
  await admin.goto(BASE + '/Admin/AdminRole');
  await admin.locator('tr', { hasText: 'QaReviewer' + RUN }).first().locator('form[action*="Delete"] button').click();
  await admin.waitForLoadState();
  check('Role in use cannot be deleted', await admin.locator('text=assigned to').count() > 0);
  await admin.locator('tr', { hasText: 'QaReviewerCopy' + RUN }).locator('form[action*="Delete"] button').click();
  await admin.waitForLoadState();
  check('Unused custom role deleted', await admin.locator('tr', { hasText: 'QaReviewerCopy' + RUN }).count() === 0);
  await shot(admin, '09-roles-after-delete');

  fs.writeFileSync(path.join(OUT, '..', '..', '..', 'TestResults', 'e2e-p0.json'), JSON.stringify(results, null, 2));
  await browser.close();
  const failed = results.filter(r => !r.ok).length;
  console.log(`\n${results.length - failed}/${results.length} passed`);
  process.exit(failed ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
