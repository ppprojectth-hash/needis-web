# SESSION CHECKPOINT — NEEDIS Admin Full Audit

**Owner Acceptance: HOLD.** Last updated: 2026-12-23 (session 3 — customer defects BUG-014/015, upload security, regression on final candidate).

## Git
- Branch `fix/admin-full-audit`, HEAD `f7551ef` (no commits made by the audit; everything below is uncommitted working-tree state, nothing pushed, nothing deployed).
- 54 tracked files modified (14 Admin controllers for BUG-001; Admin views; Program.cs; PermissionService; RolePermissionSeeder; ProductController [BUG-009]; Views/Contact/Index.cshtml; .gitignore +node_modules/) plus untracked: `Areas/Admin/Views/AdminRole/{Create,Clone}.cshtml`, `Helpers/SerializableTx.cs` [BUG-010 fix], `Services/Permissions/PermissionCatalog.cs`, `docs/qa/`, `tests/`.
- NOTE: many admin *view* changes in the diff pre-date this resume and are not individually described in the changelog (permission-gated buttons, etc.). Review `git diff` before any commit.

## Active test environment (this session; all LOCAL, nothing production)
| Item | Value |
|---|---|
| PostgreSQL 16.16 | throwaway cluster `…\scratchpad\pgdata`, 127.0.0.1:**55432**, db `needis_qa`; binaries borrowed from `C:\MR2-pg\extract\pgsql\bin` (another project's portable PG; its data untouched). fsync off (test only). Superuser password in `scratchpad\pwfile` |
| App under test | `dotnet scratchpad\app\Needis.Web.dll`, http://127.0.0.1:**5298**, Development, content root = repo. Built with `dotnet build -p:UseAppHost=false -o <scratchpad>\app` |
| Stale process | PID 81484 `bin\Debug\net10.0\Needis.Web.exe` on :5299 from the previous session (its DB is gone). NOT stopped (not started by this session); it locks `bin\Debug`, so builds/tests here redirect output: `-p:UseAppHost=false -p:BaseOutputPath=<scratchpad>\bin\` |
| Playwright | node module installed in `scratchpad\pw` (use `NODE_PATH`), cached Chromium works. Playwright MCP: not available in this session; Playwright scripts used instead |
| Env vars for E2E | `E2E_BASE`, `E2E_ADMIN_PASSWORD`, `E2E_USER_PASSWORD`, `PSQL`, `PGURL`; unit PG tests: `NEEDIS_TEST_PG` (never committed) |
Restart recipe: `pg_ctl -D scratchpad\pgdata -o "-p 55432" start`; run app with `ConnectionStrings__DefaultConnection`, `AdminSeed__Password`, `ASPNETCORE_URLS`, `ASPNETCORE_CONTENTROOT`; schema via `dotnet ef database update` (no migration is applied at app start).

## Latest confirmed results (executed this session; evidence in TestResults/)
| Suite | Result | Evidence |
|---|---|---|
| dotnet build | 0 errors | – |
| xUnit full, incl. real-PostgreSQL tests (NEEDIS_TEST_PG set) | **215/215 pass** (final run after all fixes) | `full-after-2026-12-23.trx` |
| E2E content-flow (category/product CRUD, public reflection, quotation, contact, delete) | 20/20 | `e2e-content-flow.json` |
| E2E p0-role-user (role→permissions→user→login→menu→denied→revoke→clone→delete) | 25/25, run twice (now re-runnable) | `e2e-p0.json`, `Evidence/After/p0/` |
| E2E roles-matrix (6 roles × 28 URLs) | 0 mismatches | `e2e-roles-matrix.json` |
| E2E sitetext (TH/EN reflection, dup keys, XSS) | 9/9 | `e2e-sitetext.json` |
| E2E banner-i18n (upload, schedule, active, delete, language switch) | 11/12; the 1 FAIL is open BUG-011 (intentional strict assertion) | `e2e-banner-i18n.json` |
| Crawl, 142 admin pages + public × 3 viewports | fresh run: 46 findings (27 broken-image → BUG-013, rest crawler-guessed 404s / sitemap.xml); targeted re-probe after fix: 0 broken | `crawl-findings.json` (old run: `crawl-findings.2026-12-22.json`) |

## Status of bugs
| ID | Status |
|---|---|
| BUG-001, 002, 004–008 | FIXED; behaviour exercised in browser by p0-role-user + roles-matrix (VERIFIED for the paths those scripts cover; not every action of every controller was clicked) |
| BUG-003 (SVG) | OPEN, NEED_OWNER_DECISION |
| BUG-009 product delete with history | VERIFIED |
| BUG-010 SerializableTx rollback | VERIFIED (timing dependent race; one green full run is not proof of absence) |
| BUG-011 extension-only upload checks | CONFIRMED, OPEN (fix proposal in register) |
| BUG-012 SiteText key trim/duplicate 500 | VERIFIED |
| BUG-013 Edit views img src="#" | VERIFIED |
| QA-001/002 test defects (masked assertion, build-path dependency) | FIXED |

## Completed this session
Recovered state; rebuilt local env; reproduced the interrupted E2E; found+fixed BUG-009/010/012/013 with before/after evidence; added tests (ProductDeleteTests, SiteTextTests, banner-i18n.js, sitetext.js); made p0 script re-runnable; archived old crawl.

## Pending / NOT_TESTED (never to be reported as passed)
Home popup CRUD; Media library upload/delete/usage; SEO settings + redirects; Site settings (logo/favicon upload, contact info); Activities/News and Services full CRUD + related blocks; Product Sale; Brand/Staff/About admin CRUD; Product specs/images/brochure uploads; Email notifications (SMTP unset locally; send failure is logged, delivery NOT_TESTED); validation messages per form; pagination/search per list; TH/EN on every public page (only Home verified); responsive re-run of the full crawl after BUG-013; hard-delete vs FK history in modules other than Product; permission-key UI (REQ-001).

## Blockers
None hard. Playwright MCP unavailable → scripts. SMTP not configured locally (email delivery NOT_TESTED).

## Next step
Write E2E for HomePopup, Media library, SEO settings/redirects, SiteSetting, Activities, Services, ProductSale (CRUD + public reflection + TH/EN); then re-run the whole crawl; fix any defect with test-first and update the register.

## Owner decisions required (unchanged)
NOD-001, NOD-002, NOD-003, REQ-001, REQ-002, BUG-003 (SVG policy), BUG-011 (approve cross-cutting upload hardening), SiteText case-insensitive keys, Privacy page wanted?


---
# Session 3 update (2026-12-23) — supersedes the 'Latest confirmed results' table above where they differ

## Final-candidate regression (sequential, below-normal priority because MR / Workflow Platform share the machine)
| Suite | Result | Evidence |
|---|---|---|
| Build | 0 errors | – |
| xUnit incl. real PostgreSQL | **270/270** | `final-candidate.trx` |
| E2E content-flow / p0-role-user / roles-matrix (all roles) / sitetext / banner-i18n / richtext-render / about-stats / uploads | 20/20, 25/25, 0 mismatches, 9/9, 12/12, 18/18, 14/14, 22/22 | `final-candidate-run.log`, `e2e-*.json` |
| After the run (test-only edits: PgGate, fixture timeouts) | affected PG tests re-run: 3/3 pass with env, 3/3 fail loudly without env | `qa003-gate-after.trx` |
| Restart persistence | app restarted; /About shows DB values EN+TH (1+ 0+ 0+ 25/7) | transcript in this session |
Note: the three test-source edits (PgGate, two fixture timeouts) came after the 270/270 run; they only touch test fixtures, and the affected tests were re-run.

## New / changed this session
BUG-014, BUG-015, BUG-011+003, BUG-012b, BUG-016, QA-003, QA-004 (see ADMIN_BUG_REGISTER.md). New files: Helpers/UploadSecurity.cs, tests/e2e/{richtext-render,about-stats,uploads}.js, tests/Needis.Web.Tests/{UploadSecurityTests,AboutStatCardTests,SiteTextConcurrencyTests,PgGate}.cs, FEATURE_COVERAGE_MATRIX.md, SITETEXT_KEY_INTEGRITY.md.

## Still NOT_TESTED / open
Home popup, Site settings, SEO, Product Sale, About sections/history/brand/staff admin CRUD in browser; email notifications (needs local SMTP sink); TH on all public pages; Product/Banner/Popup/SiteText public rich-text render sites; remaining ~15 upload endpoints in browser; hard-delete vs FK history in other modules; save-time sanitising of rich text (stored raw HTML, neutralised at render); image full-decode (licence decision); customer confirmation that the BUG-015 screenshot is the About page.

## Environment now
App http://127.0.0.1:5298 (PID from scratchpad app), PG cluster :55432 — both mine, still running; stale PID 81484 from session 1 still present (not mine, untouched). Machine is heavily loaded by MR/Workflow Platform: queue heavy runs, use BelowNormal.

## Next step
Browser E2E for Home popup, Site settings/Footer, SEO, Product Sale, About admin; local SMTP sink + Contact/Quotation email tests; then final crawl on the final candidate.

## Session 4 progress (checkpoint 1)
- BUG-015 Value mode (Automatic/Manual) UI + validation: about-stats.js 20/20 (incl. mode switch, persistence, EN/TH). VERIFIED locally.
- Roles: scoped Admin may manage custom roles (RoleScopeTests, 7 tests); system roles protected from non-SuperAdmin (Edit + UpdatePermissions guards added). 
- Dedicated ProductSale.View / ProductSale.Edit permissions added (catalog, seeder defaults, one-time inheritance from Product.View/Edit, controller, sidebar). xUnit 51/51 on permission suites; roles-matrix.js 9 roles x 28 URLs = 0 mismatches; ROLE_PERMISSION_MATRIX.md regenerated.
- Note: HtmlSanitizer 9.0.892 / AngleSharp 0.17.1 have NuGet advisories (GHSA-464h-4j8h-q5mf, GHSA-pgww-w46g-26qg) — to review in rich-text step.
- Incident: a process-stop pattern matched 3 processes (all with command line containing my scratchpad app path); stale PID 81484 untouched and still running.
- NEXT: rich-text save sanitization, imaging decode, SiteText scripts, remaining module tests, release candidate.

## Session 4 progress (checkpoint 2)
- Rich text: central save-time sanitiser (`RichTextStorage`, hooked in `AppDbContext.SaveChanges`), editor-load sanitising, HtmlSanitizer 9.0.892→11.0.103 (advisory cleared). xUnit RichTextStorageTests 15/15; richtext-render.js 19/19 (new DB assertion). Audit SQL + cleanup proposal written; NOT applied to data.
- Imaging: SkiaSharp (MIT) decode validation; licence review doc; UploadSecurityTests 47/47 incl. mutation check.
- SiteText CI unique index: scripts executed on isolated DB only (A–G all as expected). NEED_OWNER_DECISION.
- NEXT: remaining module coverage (HomePopup, SiteSettings/SEO, ProductSale, About admin, Media, Activities/Services, Brand, Staff, TH localisation, email via SMTP capture), full regression, crawl, release candidate.

## Session 4 progress (checkpoint 3)
- Local SMTP capture (`tests/e2e/smtp-sink.js`) + `email.js` 9/9; `modules.js` 55/55 (9 modules); `settings.js` 12/12. BUG-017 fixed. SEC-004 reported (real SMTP password tracked in appsettings.json — do not print, Owner must rotate).
- Helper: scratchpad `restart.sh` rebuilds/restarts only my app on :5298 with SMTP-sink overrides.
- NEXT: freeze candidate, full xUnit + all E2E + crawl, release package (isolated :5300 + DB needis_test_release), customer bug report.

## Session 4 — FINAL (checkpoint 4): release candidate RC-2026-12-23 prepared, Owner Acceptance still HOLD
- See `RELEASE_CANDIDATE.md` (hashes, TEST URL http://127.0.0.1:5300/, folder C:\Users\Natcha\needis-test-release, evidence, limitations, Owner instructions) and `CUSTOMER_BUG_REPORT.md`.
- Running (mine): PG cluster :55432, QA app :5298 (scratchpad build), release app :5300, SMTP sink :2525. Stale PID 81484 (not mine) untouched. Stop only these when done.
- Recompute hashes if any source changes (`scratchpad/hash.js`).
