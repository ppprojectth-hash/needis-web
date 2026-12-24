# NEEDIS TEST Release Candidate — RC-2026-12-23 (Owner Acceptance: HOLD)

**Not a production release.** Nothing was committed, pushed, merged or deployed. Production was never contacted.

## Identity
| Item | Value |
|---|---|
| Base commit | `f7551efe6e67bffdc3c00b2f692434f41d821d11` (branch `fix/admin-full-audit`) + uncommitted working tree (≈108 paths) |
| Product-source SHA-256 (507 files, excludes `tests/`, `docs/`, `bin/`, `obj/`, ignored files) | `c61f9dffdeb82e3c71bf69cbce8ce47a0ad40043b7773fa4bbc27053db21b62b` |
| Full-tree SHA-256 (542 files incl. tests, excl. `docs/qa`) | `6b94992cb58879ef25dd04682a3dd2fa10414e5278e4d43918c0c4ca73c6d7a0` |
| `Needis.Web.dll` SHA-256 (Release publish) | `d20848d0ad0107cb58b0e4f2cb2fd8512a8610be301916c349eeb798dfdd9bee` |
| .NET | 10 · EF Core/Npgsql · PostgreSQL 16 |
| New packages | SkiaSharp 3.119.4 (+ Linux native asset, MIT), HtmlSanitizer 9.0.892 → 11.0.103 (AngleSharp 1.x) |
| Method | file list = `git ls-files -co --exclude-standard` minus `docs/qa/`, `bin/`, `obj/`; hash = SHA-256 over `path:sha256(file)` lines in sorted order |

## Where it is
| Item | Value |
|---|---|
| TEST URL | **http://127.0.0.1:5300/** (admin: `/Admin/Account/Login`) — local machine only |
| Published folder | `C:\Users\Natcha\needis-test-release\publish` (Release build; test uploads and `docs/qa` removed; `appsettings.json` scrubbed: no SMTP password, e-mail sending **disabled**) |
| Credentials | `C:\Users\Natcha\needis-test-release\OWNER_CREDENTIALS_private.txt` (outside the repo; do not commit) |
| Start script | `C:\Users\Natcha\needis-test-release\start-release.private.ps1` (needs the local test PostgreSQL on port 55432) |
| Database | `needis_test_release` — created empty and migrated from scratch by `dotnet ef database update` (all migrations applied cleanly), then seeded by the app. Separate from the regression DB `needis_qa`. |

## Evidence on this exact build (regression app = same build, DB `needis_qa`, port 5298)
| Suite | Result |
|---|---|
| Build | 0 errors (warnings: pre-existing CS0675 in the new bit-reader, MSB3277 EF version unification) |
| xUnit full run (incl. real PostgreSQL) | **299 / 301 passed**; the 2 failures (`ProductDeleteTests.Deleting_an_unreferenced_product_removes_it`, `SiteTextConcurrencyTests.Concurrent_create_of_same_key_…`) were `Npgsql read timeout` while creating throw-away databases on the overloaded machine (TRX `TestResults/final-candidate.trx`); **re-run of those 3 tests: 3/3 passed** (82 s). Treated as environmental, not as product failures. |
| E2E content-flow | 20/20 (first attempt in the sequence hit a Playwright timeout right after the app restart; passed 20/20 on re-run — cause not isolated) |
| E2E p0-role-user | 25/25 (after updating one expectation: a role holding only `Product.*` no longer shows the *Product Sales* menu — intended by the new `ProductSale.*` permission) |
| E2E roles-matrix | all 9 roles × 28 URLs, 0 mismatches |
| E2E sitetext 9/9 · banner-i18n 12/12 · richtext-render 19/19 · about-stats 20/20 · uploads 22/22 · email 9/9 · modules 55/55 · settings 12/12 | all pass |
| Crawl (149 admin pages + public pages × desktop/tablet/mobile) | 19 findings, **all classified non-defects**: 404 on guessed routes `/Quotation`, `/Privacy` (out of scope by instruction) and a horizontal-scroll flag on `/sitemap.xml` (an XML file, not a page). No admin page error, broken image or overflow. |
| Release smoke on :5300 (fresh DB) | 18/18 (login, 7 admin pages, 7 public pages incl. TH, no JS errors) |
| Mutation checks | SVG sanitiser disabled → 15 failures; image decode disabled → corrupt-PNG test fails (both restored) |

## Known limitations / not tested
* Production environment, production data, real mail server — **not tested**. E-mail was verified only against a local SMTP capture; the TEST release has sending disabled.
* Home Popup public display; usage statistics accuracy; Media Library picker inside editors — NOT_TESTED.
* TH wording verified on Home, About, Activities, Banner, Footer, Site settings; other public pages only by crawl (no errors) — not proofread.
* Old database rows may still contain unsafe markup (render is safe); cleanup needs Owner approval (`RICHTEXT_CLEANUP_PROPOSAL.md`).
* DB case-insensitive SiteText index not applied (`SITETEXT_KEY_INTEGRITY.md`); executed only on a throw-away DB.
* **SEC-004**: tracked `appsettings.json` holds a real SMTP password — Owner must rotate it; the file was not changed.
* Single role per user (REQ-002) remains by design.
* Linux native image library included but not exercised on Linux.
* Image decode limit: >50 megapixels rejected.

## Owner testing instructions
1. Make sure PostgreSQL (port 55432) and the release app are running (`start-release.private.ps1`); open http://127.0.0.1:5300/Admin/Account/Login and log in with the credentials file.
2. **About numbers (BUG-015):** Admin → About → Stat Cards → Edit a card → *Value mode*: choose *Manual*, enter a number, save → open `/About` (EN and TH). Switch back to *Automatic* to see the live count.
3. **Raw HTML (BUG-014):** create/edit a News item with bold/bullets in the editor → list cards show clean text; detail page keeps formatting.
4. **Roles:** Admin → Roles → create a custom role, tick only *Product Sales: view*, create a user with it, log in as that user: only Product Sales appears. Try opening `/Admin/AdminRole` as that user → denied.
5. **Uploads:** upload a renamed text file as `.png` in Banners → rejected with a message.
6. **Thai:** switch language to TH → company name, footer and texts follow the language.
7. Report anything unexpected with the page URL and time; do not use real customer data.

Migration compatibility: `dotnet ef database update` on an empty DB applies every migration (latest `20260714154817_SyncLatestModelChanges`); `has-pending-model-changes` → "No changes have been made to the model since the last migration". **No new migration was added in this candidate** (no schema change; value mode reuses existing `SourceType`; new permission keys are data seeded at start-up).

---
## Handoff addendum (2026-12-24) — release branch `fix/admin-full-audit`
Final gate on the exact tree that was committed (Release publish, throw-away PostgreSQL 16, local SMTP capture):
* Build/publish 0 errors; `dotnet list package --vulnerable`: none.
* xUnit **303 / 303** (incl. real PostgreSQL; real-PG classes now run serially in collection `RealPostgres`).
* E2E: content-flow 20, p0-role-user 25, roles-matrix 9×28 = 0 mismatches, sitetext 9, banner-i18n 12, richtext-render 19, about-stats 20, uploads 22, email 9, modules 55, settings 12, closure 15 — all pass. The crawl (141 pages × 3 viewports, 0 defects) was run on the build before the last two small fixes (BUG-018/019) and was not repeated.
* New since RC-2026-12-23: SEC-004/005 fix (no credentials in tracked files), BUG-018 usage statistics Bangkok time, BUG-019 Thai popup text, deployment pack `docs/deployment/`, release notes `docs/RELEASE_NOTES.md`.
* The TEST release on port 5300 is the unchanged RC-2026-12-23 build (`Needis.Web.dll` SHA-256 `d20848d0…dd9bee`, DB recreated empty + migrated + seeded after the local test cluster was lost). It does **not** contain BUG-018/019 or the SEC-004 config change.
* Not verified: Docker image build and the Linux runtime (no Docker on this machine); Coolify branch / auto-deploy configuration (no access); real SMTP delivery; production data.
