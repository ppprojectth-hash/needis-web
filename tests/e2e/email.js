// Contact + Quotation e-mail delivery against a LOCAL SMTP capture (tests/e2e/smtp-sink.js). Never reaches a real mailbox.
// Env: E2E_BASE, E2E_ADMIN_PASSWORD, PSQL, PGURL, MAILS (path to sink jsonl)
const { chromium } = require('playwright'); const { execFileSync } = require('child_process'); const fs = require('fs');
const BASE = process.env.E2E_BASE, MAILS = process.env.MAILS;
const sql = q => execFileSync(process.env.PSQL, ['-At', '-c', q, process.env.PGURL]).toString().trim();
const mails = () => fs.readFileSync(MAILS, 'utf8').split('\n').filter(Boolean).map(l => JSON.parse(l));
const dec = m => { let r = m.raw; if (/Content-Transfer-Encoding:\s*base64/i.test(r)) { const b = r.split(/\r?\n\r?\n/).slice(1).join('').replace(/\s/g, ''); r += '\n' + Buffer.from(b, 'base64').toString('utf8'); }
  if (/quoted-printable/i.test(r)) r = r.replace(/=\r?\n/g, '').replace(/=([0-9A-F]{2})/g, (_, h) => String.fromCharCode(parseInt(h, 16))); return r; };
let fails = 0, n = 0; const check = (name, ok, d = '') => { n++; if (!ok) fails++; console.log(`${ok ? 'PASS' : 'FAIL'}  ${name} ${d}`); };
(async () => {
  const tag = 'EM' + Date.now().toString().slice(-6); const browser = await chromium.launch(); const pub = await (await browser.newContext()).newPage();
  const before = mails().length;
  // ---- Contact form (name carries an HTML payload that must be escaped in the e-mail)
  await pub.goto(BASE + '/Contact?lang=en');
  await pub.fill('#Form_FullName', `Tester <b>${tag}</b>`); await pub.fill('#Form_Email', `cust-${tag.toLowerCase()}@qa.invalid`);
  await pub.fill('#Form_Phone', '0800000000'); await pub.fill('#Form_Subject', 'Subject ' + tag); await pub.fill('#Form_Message', `Hello <script>alert(1)</script> ${tag}`);
  await Promise.all([pub.waitForNavigation(), pub.click('form:has(#Form_FullName) button[type=submit]')]);
  await new Promise(r => setTimeout(r, 1500));
  const row = sql(`select "Status" from "ContactMessages" where "Subject"='Subject ${tag}'`); check('Contact message stored', row === 'New', row);
  const after = mails().slice(before); const adm = after.filter(m => m.raw.includes(tag));
  check('Admin notification captured by local SMTP (exactly 1)', adm.length === 1, 'count=' + adm.length);
  if (adm[0]) {
    const body = dec(adm[0]); const html = Buffer.from(adm[0].raw.split(/\r?\n\r?\n/).slice(1).join('').replace(/\s/g, ''), 'base64').toString('utf8');
    check('Recipient is the configured admin inbox only', adm[0].to.length === 1 && /admin-inbox@qa\.invalid/.test(adm[0].to[0]), adm[0].to.join(','));
    check('Subject header contains the contact subject (plain text header)', body.includes('Subject: New Contact Message: Subject ' + tag));
    check('HTML in name/message is escaped (no live <script>/<b> in mail body)', !/<script>alert/i.test(html) && !new RegExp(`<b>${tag}</b>`).test(html) && html.includes('&lt;b&gt;' + tag));
    check('Admin link points to the Detail page', /\/Admin\/ContactMessage\/Detail\/\d+/.test(body));
  }
  const log = sql(`select "Status" from "EmailSendLogs" where "Subject" like '%Subject ${tag}%' order by "Id" desc limit 1`); check('EmailSendLog = Success', log === 'Success', log);
  // ---- Duplicate submission (double click / refresh) — record behaviour
  await Promise.all([pub.waitForNavigation(), pub.reload()]).catch(() => {});
  check('Reloading after POST does not resubmit (PRG)', sql(`select count(*) from "ContactMessages" where "Subject"='Subject ${tag}'`) === '1');
  // ---- Disabled sending must not break the form is covered by SmtpEmailSender (EnableEmailSending=false => Skipped)
  // ---- Validation: invalid e-mail sends nothing
  const c0 = mails().length; await pub.goto(BASE + '/Contact?lang=en');
  await pub.fill('#Form_FullName', 'X'); await pub.fill('#Form_Email', 'not-an-email'); await pub.fill('#Form_Subject', 'S'); await pub.fill('#Form_Message', 'M');
  await pub.evaluate(() => document.querySelector('form:has(#Form_FullName)').setAttribute('novalidate', ''));
  await Promise.all([pub.waitForNavigation(), pub.click('form:has(#Form_FullName) button[type=submit]')]).catch(() => {});
  await new Promise(r => setTimeout(r, 800)); check('Invalid e-mail: nothing stored/sent', mails().length === c0 && sql(`select count(*) from "ContactMessages" where "FullName"='X' and "Email"='not-an-email'`) === '0');
  console.log(`${n - fails}/${n} passed`); await browser.close(); process.exit(fails ? 1 : 0);
})();
