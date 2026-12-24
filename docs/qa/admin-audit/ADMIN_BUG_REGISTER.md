# Admin Bug Register

| ID | Module | Severity | Priority | Status |
|---|---|---|---|---|
| BUG-001 | RBAC (About, Service, Activity, Quotation, FooterContact, SiteText) | High | P1 | FIXED (unit/reflection verified; browser retest BLOCKED) |
| BUG-002 | Authentication / session | High | P1 | FIXED (unit verified; browser retest BLOCKED) |
| BUG-003 | Media upload (SVG) | Medium | P2 | CONFIRMED (open) |
| NOD-001 | Permission mapping | - | - | NEED_OWNER_DECISION |
| NOD-002 | Editor role vs SiteSetting.Edit | - | - | NEED_OWNER_DECISION |
| BUG-009 | Product delete with quotation history (500) | High | P1 | VERIFIED (see resume session below) |
| BUG-010 | SerializableTx rollback after failed commit | High | P1 | VERIFIED |
| BUG-011 | Uploads validated by extension only | Low | P3 | CONFIRMED, OPEN |
| BUG-012 | SiteText duplicate key with whitespace (500) | Medium | P2 | VERIFIED |
| BUG-013 | Edit views img src="#" | Low | P3 | VERIFIED |

## BUG-001 Write actions enforced only View permission
- Steps: log in as a role with only `About.View`/`Service.View`/`Activity.View`/`Quotation.View` (seeded `Viewer`; `Sales` for About/Service/Activity); POST to e.g. `/Admin/AboutHistory/Delete/{id}`, `/Admin/Service/Edit/{id}`, `/Admin/QuotationRequest/UpdateStatus`.
- Expected: 403 / AccessDenied. Actual: action executes. `About.Edit`, `Quotation.Edit` were defined and seeded but never enforced anywhere; `Service.Edit`/`Activity.Edit` only on child controllers.
- Root cause: class-level `[RequirePermission("X.View")]` with no method-level Edit policy on write actions.
- Changed files: Areas/Admin/Controllers/{AboutHistory,AboutSection,AboutStatCard,BrandPartner,ProductSale,StaffProfile,Service,ServicePage,Activity,ActivityPage,ActivityTag,QuotationRequest,FooterContact,SiteText}Controller.cs
- Evidence: Before `TestResults/before.trx` (65 failing cases; the 66th failure was a test false positive, removed); After `TestResults/after.trx` (all pass).
- Impact: Editor role has SiteSetting.View but not .Edit, so Editor can no longer save Footer Contact (see NOD-002).

## BUG-002 Stale cookie claims bypass deactivation / demotion
- Steps: login (Remember Me = 30 days), then deactivate the user or change role from SuperAdmin; keep using the old cookie.
- Expected: access revoked at once. Actual: `IsActive` never rechecked after login; SuperAdmin decided from cookie claim.
- Root cause: PermissionService.HasPermissionAsync trusted `ClaimTypes.Role`.
- Changed: Services/Permissions/PermissionService.cs. Evidence: `bug002-before.trx` (3 fail) vs `after.trx`.

## BUG-003 SVG uploads accepted without sanitization
- ImageUploadHelper allows `.svg`; files are served same-origin from wwwroot, so script inside an SVG can run when opened directly. Needs authenticated admin to plant it, hence Medium. Not fixed: remedy (drop SVG, sanitize, or serve with CSP sandbox) changes behaviour, awaiting owner direction.

## NOD-001 ProductSale is guarded by About.* permission. Is that intended?
## NOD-002 Should Editor receive SiteSetting.Edit (to keep editing Footer Contact)?

---
# P0 — User / Role / Permission Management (round 2)

| ID | Severity | Status |
|---|---|---|
| BUG-004 Role cannot be created or deleted (no Create/Delete action or UI exist) | High | FIXED at unit level; browser retest BLOCKED |
| BUG-005 User saved without a role silently becomes "Admin" (blank option allowed; invalid role id falls back to "Admin") | High | FIXED (unit); browser BLOCKED |
| BUG-006 Privilege escalation in user management: Admin could reset/edit/deactivate SuperAdmin accounts, change own role, assign roles holding permissions it lacks; Edit form bypassed last-SuperAdmin and self-deactivate guards; checks used stale cookie role | High | FIXED (unit); browser BLOCKED |
| BUG-007 Deactivated/deleted role still granted its permissions | Medium | FIXED (unit) |
| BUG-008 UpdatePermissions: no id validation (FK 500), duplicate ids violate unique index, delete-then-add in two saves can leave a role with zero permissions, non-SuperAdmin could grant permissions it lacks or edit own role | High | FIXED (unit) |
| REQ-001 Creating **new Permissions** from the UI | - | MISSING REQUIREMENT / NEED_OWNER_DECISION |
| REQ-002 Clone role, multiple roles per user | - | NOT SUPPORTED by design (single AdminRoleId); NEED_OWNER_DECISION |
| NOD-003 Role.Edit gates create/delete too (no Role.Create/Role.Delete keys exist) | - | NEED_OWNER_DECISION |

## Findings by requested area
- **Add Role**: root cause is absence of the feature, not a broken button. Added Create (key regex, case-insensitive unique incl. soft-deleted keys, unique name, SuperAdmin key reserved) and soft Delete (blocked for system roles and roles with users). New role redirects to the permission matrix.
- **Permissions are static** (keys hard-coded in Program.cs policies and RolePermissionSeeder; enforcement is by `[RequirePermission]` in code). A permission created from the UI would enforce nothing, so it was deliberately NOT added (per instruction). Owner must decide REQ-001; adding a permission = code change + seeder entry.
- Select All / Clear All / group toggle exist in Permissions.cshtml JS; checkbox name `selectedPermissionIds` matches action parameter; anti-forgery present. Code reading found no defect; runtime behaviour NOT verified in a browser.
- **Menu visibility** uses the same server permission check (`PermSvc.HasPermissionAsync`), so it now follows DB state too.
- **Regression from BUG-001/002 fixes**: none found; sidebar and controllers share one code path. Side effect: Editor can no longer save Footer Contact (NOD-002).
- Reset password: only "change password" by admin exists (no email-based reset flow).
- Not verified: Role.Details/Index rendering, validation messages, cookie `Role` claim display (claim is still stale but no longer used for decisions).

## Files changed (round 2)
Areas/Admin/Controllers/AdminRoleController.cs, AdminUserController.cs (rewritten helpers; constructor now takes IPermissionService), Areas/Admin/Views/AdminRole/{Create,Index}.cshtml, ViewModels/Admin/AdminRoleViewModels.cs, Services/Permissions/PermissionService.cs, tests/Needis.Web.Tests/RoleUserManagementTests.cs.

---
# Resume session 2026-12-23

| ID | Severity | Status |
|---|---|---|
| BUG-009 Deleting a product that is referenced by quotation/cart history crashes (unhandled 500) and leaves the product active on the public site | High | **VERIFIED** (unit on real PG + browser E2E) |
| BUG-010 `SerializableTx`: serialization failure surfaced at COMMIT makes `RollbackAsync` throw `InvalidOperationException` (tx already completed) → 500 instead of "please retry" | High | **VERIFIED** (existing real-PG concurrency test failed before, passes after) |
| QA-001 E2E assertion `Quotation cart emptied` was hard-wired `|| true` (masked result) | Test defect | FIXED (now asserts IsSubmitted + empty visitor cart) |
| QA-002 `PermissionCatalogTests.RepoRoot` depended on build output location | Test defect | FIXED (CallerFilePath) |

## BUG-009
- Repro: submit a quotation containing product P; in admin delete P. FK `FK_QuotationCartItems_Products_ProductId` raises; the `catch` falls back to "deactivate" but the entity is still tracked as Deleted, so its second `SaveChanges` re-issues DELETE and throws again.
- Root cause: `ProductController.Delete` fallback did not reset the entity state. Fix: `_db.Entry(product).State = Unchanged` before setting `IsActive=false` (no schema/business-rule change; the "deactivate instead" behaviour already existed).
- Evidence: before `TestResults/bug009-before.trx` (1 FAIL / 1 PASS control); after `bug009-after.trx` (2/2); browser `e2e-content-flow.json` "Referenced product deactivated, not orphaning quotation" + "Deleted product gone from public list / detail 404"; DB check inside the script.
- Test: `tests/Needis.Web.Tests/ProductDeleteTests.cs` (needs `NEEDIS_TEST_PG`).
- Other controllers: grep found no other `catch (DbUpdateException)` fallback of this shape. Hard-delete in other modules vs FK history is NOT_TESTED.

## BUG-010
- Evidence before: `TestResults/bug009-after-full.trx` (`Concurrent_deactivation_of_last_two_superadmins_leaves_one_active` FAIL: "NpgsqlTransaction has completed"). After: `bug009-010-after-full.trx` all green except one infra CREATE DATABASE timeout, re-run green.
- Fix: `Helpers/SerializableTx.cs` swallows `InvalidOperationException` from rollback of an already-completed transaction. Concurrency is timing dependent; one green run is not proof of absence of races (NOT a guarantee).

## Crawl triage (previous run, 2026-12-22; fresh run pending)
- `/Quotation`, `/Privacy` 404: crawler guessed URLs; nothing links to them (`/Quotation/Create` 200). Not a defect. A missing Privacy page is NOT an audited requirement → NEED_OWNER_DECISION if wanted.
- `broken-image "#"` on 39 admin pages: not reproducible on `/Admin/Banner/Create` by direct probe; under investigation (see checkpoint).
- Mobile h-overflow (admin Product/Service/About, public /Contact 12px): CONFIRMED by crawl, not yet fixed.

## Findings added later in the 2026-12-23 session
| ID | Module | Severity | Status |
|---|---|---|---|
| BUG-011 | Media upload: only the file *extension* is checked (all ~10 upload paths: Banner, Product, Category, HomePopup, SiteSetting, ImageUploadHelper users, MediaFileService). Bytes `MZ…` named `x.png` are stored and served as `image/png` | Low | CONFIRMED, **OPEN** (not fixed: cross-cutting change in ~10 controllers; proposal = one shared magic-byte check for jpg/png/webp, SVG stays under BUG-003 decision). Strict E2E assertion in `tests/e2e/banner-i18n.js` currently FAILS on purpose |
| BUG-012 | SiteText Create: duplicate-key check ran on the untrimmed key but the row is saved trimmed → `" home.hero.title "` hits the unique index → unhandled 500; whitespace-only key passed `[Required]` and saved an empty key | Medium | **VERIFIED** (unit `SiteTextTests` before 2 FAIL → after 6/6; browser `e2e-sitetext.json` 9/9 incl. status 500 before→200 after) |
| BUG-013 | Admin Edit views render `<img src="#">` when a record has no image → browser re-requests the current page as an image (extra hit per page load, broken-image icon). 9 views / 27 crawl findings | Low | **VERIFIED** (re-probe of all 9 flagged pages: 0 broken, 0 stray image requests). Fix: same 1×1 data-URI placeholder the Create views already use |

Evidence: `TestResults/bug012-before.trx` / `bug012-after.trx`, `e2e-sitetext.json`, `e2e-banner-i18n.json` (11/12, the 1 fail = BUG-011), `crawl-findings.json` (fresh, 142 admin pages × 3 viewports; previous run kept as `crawl-findings.2026-12-22.json`).

### Crawl comparison (previous → now)
- broken-image 39 → 27 pages-viewports → 0 after BUG-013 fix (targeted re-probe; full crawl not re-run after the fix).
- Admin mobile horizontal overflow (Product 52px, Service 23px, About 5px) and public /Contact 12px: **no longer reproduced** in the fresh crawl (earlier session's view edits appear to have fixed them). Not independently verified why; treat as RESOLVED-BY-OBSERVATION, not a root-caused fix.
- `/Quotation`, `/Privacy` 404: crawler-guessed URLs, not defects. `/sitemap.xml` overflow: XML document, not applicable.

### Verified-as-working (no defect) this session
Banner: image upload stored + served as image/png; `.txt` rejected; inactive / expired EndDate / future StartDate hidden on public home; delete removes row. Both `ImageFile` inputs on the Banner form bind correctly. Language switch: EN/TH titles correct, external `returnUrl` ignored (no open redirect), unsupported language does not break the site. SiteText: edit visible on public site immediately in EN and TH, inactive text falls back, script in text not executed.
Observation (no change): SiteText keys that differ only by case are accepted as distinct (unique index is case-sensitive) → NEED_OWNER_DECISION if case-insensitive uniqueness is wanted.
Observation: SiteText Edit uses plain textareas while Create uses the rich editor (UX inconsistency, no data issue).

---
# Customer-reported defects (session 3, 2026-12-23)

| ID | Module | Severity | Priority | Status |
|---|---|---|---|---|
| BUG-014 | Public content: raw HTML (`<p>…</p>`) visible on cards/heroes | High | P1 | **VERIFIED** (browser, EN+TH; before-evidence captured for Activity only) |
| BUG-015 | About stat cards: values typed in Admin "not updating" | High | P1 | **VERIFIED** for the cause found (see root cause); one assumption needs customer confirmation |

## BUG-014 Raw HTML shown on public pages
- **Steps:** Admin > Activity > Create; type text in the rich editor ("Short Description"); publish; open `/Activity` (EN or TH) and the detail page.
- **Expected:** clean text on cards, formatted safe HTML on details. **Actual:** literal `<p>…</p>` on the listing card and detail hero (`Evidence/Before/BUG-014-e2e-richtext-render-before.json`: 5/10 pass).
- **Root cause (rendering, not storage):** the admin rich editor stores HTML in `ShortDescription*` (Activity, Service, Category), `Summary*`, `BlockContent*`, staff `Biography*`. Public views printed these with plain `@value` (HTML-encoded, so tags appeared as text). Only Product views used `IRichContentService.ToPlainText` (and Product's controller sanitizes on save). Stored data is fine and was NOT changed.
- **Fix:** views use `ToPlainText` for cards/excerpts/heroes and `Html.Raw(ToSafeHtml(...))` (HtmlSanitizer) for body blocks. No unsanitized `Html.Raw` added. Files: Views/Activity/{Index,Detail}, Views/Services/{Index,Detail}, Views/Home/Index, Views/Product/Index (category header), Views/Quotation/Create, Views/About/Index (staff excerpt; also fixes cutting HTML mid-tag).
- **Security note:** the DB holds raw editor HTML including `<script>` for Activity/Service/Category etc. (only Product sanitizes on save). It is neutralised at render (plain text or sanitizer) and the E2E asserts the script does not run. Save-time sanitization for the other modules is a recommended hardening (NOT done; changes stored data format → owner approval).
- **Evidence:** `TestResults/e2e-richtext-render.json` 18/18 (Activity EN/TH card+detail, Home, Service /Services,/,detail, Category product header,/). Service/Category assertions were written after the fix (no captured failing run) – honest limitation.
- **Not yet covered:** About section body (already `ToSafeHtml`), SiteText HTML rendering sites, Product Sale, Brand, Banner/Popup subtitle, Thai entity edge cases beyond `&amp; &lt;`, empty content.

## BUG-015 Stat cards "cannot be updated"
- **Data flow traced:** Admin AboutStatCard form → `AboutStatCards` (SourceType, ManualValue, Prefix, Suffix) → `AboutController` (no cache) → `/About`. The cards in the screenshot are on **/About**, not Home (Home has no stat cards; screenshot not in repo, so "homepage" = About page is an ASSUMPTION to confirm with the customer).
- **Classification:** Global Brands = automatic (active Brand Partners flagged Global), Expert Staff = automatic (active Staff flagged Expert), Instruments Delivered = automatic (sum of Product Sale quantities flagged "Count in About stats"), Technical Support "24/7" = Manual 24 + suffix "/7". Automatic values 9+/1+/0+ in the screenshot are live counts, so they were correct by design.
- **Root cause:** the form let admins type a number into "Manual Value" on an automatic card; it was saved and silently ignored (no message), and negative / >2^31 values were accepted. (Reproduced: `Evidence/Before/BUG-015-e2e-about-stats-before.json`, 7/13.) No cache involved.
- **Fix (business rule unchanged):** Manual Value disabled + explained when Source Type is automatic (explains which Brand/Staff/Product Sale flags drive each count); server rejects Manual Value on automatic types with a clear message; range 0–999,999,999 with messages; same on Create.
- **Evidence:** `e2e-about-stats.json` 14/14 (auto = DB counts; manual card EN/TH "25/7"; invalid values; un-/re-flagging a brand changes public count immediately); unit `AboutStatCardTests` 10/10 (written after fix).
- **NEED_OWNER_DECISION:** if customers expect to *override* automatic numbers by hand, that is a new business rule (e.g. a "Manual override" source) and was not introduced.
- **Still to do for full gate:** persistence after app restart and logout/login (cheap; planned in final candidate run), audit of other homepage/SiteText-driven fields for hardcoded bypass.

---
## BUG-011 + BUG-003 Centralised upload security — FIXED / VERIFIED (limits below)
- **Inventory (all endpoints, 100% now via `Helpers/UploadSecurity`):** Banner (image, mobile image, video), Category image, Home Popup image, Product main image + brochure PDF, Site Settings (logo/favicon), Staff PDF, Media Library (images + Office docs), and every `ImageUploadHelper` caller: About sections, Activity cover/banner, Activity detail blocks, Activity images, Activity page, Brand logo, Service cover/banner/icon, Service detail sections, Service page, Staff image. A grep for `FileStream|CopyToAsync` shows no remaining direct write outside `UploadSecurity`.
- **Checks:** file name (control chars, length), extension allow-list per endpoint, size, declared content type family, real signature, structure (PNG chunks→IEND, JPEG SOF + EOI, WebP RIFF size + VP8/VP8L/VP8X, GIF trailer, ICO directory, PDF %PDF/%%EOF, MP4/MOV `ftyp`, WebM EBML, Office ZIP/OLE), pixel dimensions ≤ 12,000 (zero-size rejected), server-generated GUID file name (original name never a path), `FileMode.CreateNew`, partial file deleted on failure.
- **SVG (BUG-003):** legitimate SVG upload is preserved. It is parsed with `XmlReader` (DTD/entities prohibited → XXE/billion-laughs rejected), root must be `<svg>` in the SVG namespace, then rebuilt through an element + attribute **allow-list** (scripts, foreignObject, animate/set, `on*`, external hrefs, `javascript:`/`data:text`, non-fragment `url()` and CSS `@import` removed). The sanitised copy is what is stored. Defence in depth: `/uploads/*` is served with `X-Content-Type-Options: nosniff`, SVGs with `Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; img-src data:; sandbox`.
- **Evidence:** before — `e2e-banner-i18n.json` earlier run FAIL "non-image bytes with .png stored"; after — unit `UploadSecurityTests` 42/42 (mutation check: disabling the sanitiser makes 15 fail), `e2e-uploads.json` 22/22 (Banner, Category, Product image+PDF, Activity, Media Library: invalid rejected with no DB row, valid accepted, PNG served `nosniff`, stored SVG sanitised on disk, SVG CSP header), `e2e-banner-i18n.json` 12/12.
- **Known limits (not hidden):** (1) no full pixel decode — that needs an imaging library (e.g. SixLabors ImageSharp, which has a commercial-licence condition) → NEED_OWNER_DECISION; header/structure/dimension validation is implemented instead. (2) PDFs/Office files are signature-checked, not scanned for embedded active content or malware. (3) E2E covers 5 of ~20 endpoints; the rest share the same helper and are covered by unit tests only (About, Service, Brand, Staff, Popup, Site Settings, Activity blocks/images) → mark NOT_TESTED in browser. (4) Orphaned-file clean-up when a *later* DB save fails, and on replace/delete of an existing record's file, is pre-existing behaviour and unchanged.
- **Behaviour change to note:** previously accepted-but-corrupt images (e.g. truncated PNG/JPEG, wrong extension) are now rejected with a message; existing stored files are untouched.

---
## Additional findings and dispositions (session 3)

| ID | Module | Sev | Status |
|---|---|---|---|
| BUG-016 | SiteText Create under concurrency: two simultaneous creates of one key → unhandled `DbUpdateException` (HTTP 500) | Medium | **VERIFIED** (real-PG test before FAIL `sitetext-race-before.trx` → after PASS `sitetext-race-after.trx`; the loser now gets the "already exists" validation message) |
| BUG-012b | SiteText keys differing only by case accepted | Low | **FIXED (application level, new records only)**; DB unique index on `lower(Key)` prepared in `SITETEXT_KEY_INTEGRITY.md`, NOT applied → NEED_OWNER_DECISION |
| QA-003 | PostgreSQL tests silently passed when `NEEDIS_TEST_PG` unset (false green) | Test defect | **FIXED** (`PgGate`: now fails loudly unless `NEEDIS_ALLOW_PG_SKIP=1`; verified fail without / pass with) |
| QA-004 | DB-creating test fixtures used the 30 s default command timeout → flaky on a busy machine | Test defect | **FIXED** (180 s) |

### Final disposition BUG-001 … BUG-016
| Bug | Disposition | Evidence level (honest) |
|---|---|---|
| BUG-001 write-action authorization | FIXED / VERIFIED | reflection test over all write actions (153 cases) + browser `roles-matrix` 6 roles × 28 URLs 0 mismatches + p0 direct-POST denied. Not every write action of every controller was clicked in a browser |
| BUG-002 stale cookie claims | FIXED / VERIFIED | unit + browser "revocation applies to live session", "deactivated user loses live session" |
| BUG-003 SVG | FIXED / VERIFIED (see upload section) | unit 42 + browser; limits listed |
| BUG-004 role create/delete | FIXED / VERIFIED | browser p0 (create, clone, delete in-use blocked, delete unused) |
| BUG-005 default-to-Admin role | FIXED / VERIFIED | browser "User without role is rejected" + unit |
| BUG-006 user-management escalation | FIXED / VERIFIED (unit + real PG concurrency); browser covers create/deactivate paths only | partial browser |
| BUG-007 inactive role keeps permissions | FIXED (unit only) | no browser test → keep status FIXED, not VERIFIED |
| BUG-008 permission update integrity | FIXED / VERIFIED (unit + real-PG rollback test; browser save/persist) | |
| BUG-009 … BUG-016 | see sections above | VERIFIED |
| BUG-011 | FIXED / VERIFIED | |
| BUG-013 | VERIFIED | |
| BUG-014 | VERIFIED (scope in its section) | |
| BUG-015 | VERIFIED for the cause found; **customer confirmation of intended behaviour pending** | |

### Owner-decision items — current state in the working tree (NOT approved by Owner)
| Item | State |
|---|---|
| REQ-001 permission catalog UI | **Implemented** (`PermissionCatalog`, grouped matrix, no free-text keys; tests assert catalog == enforced keys). Arbitrary keys NOT allowed |
| REQ-002 Clone role | **Implemented**; multiple roles per user NOT implemented (deferred) |
| NOD-001 Product Sale mapping | ProductSale controller now uses `Product.View/Edit` (previously `About.*`); no dedicated `ProductSale.*` keys. Owner to confirm whether separate keys are wanted |
| NOD-002 Footer contact | **Implemented** `FooterContact.View/Edit`, granted to Editor (and Viewer view); `SiteSetting.*` not required |
| NOD-003 Role.* separation | **Implemented** `Role.Create/Delete/AssignPermissions` (+View/Edit) with one-time inheritance from `Role.Edit`; built-in Admin does NOT receive Create/Delete/AssignPermissions (SuperAdmin only) — **behaviour change vs. before, needs Owner approval** |
| SVG policy | sanitise-and-keep implemented (BUG-003) |
| Image decode library | NEED_OWNER_DECISION (licence) |

## Session 4 additions
| ID | Title | Status | Notes |
|---|---|---|---|
| BUG-017 | Thai pages show the English company name in header, footer and copyright (Thai name only used as logo alt) | **FIXED / VERIFIED** (`settings.js` TH check) | `Views/Shared/Components/SiteHeader|SiteFooter/Default.cshtml` now use the language-specific name |
| SEC-004 | `appsettings.json` (tracked in Git) contains a real SMTP password and a real notification mailbox, with sending enabled | **REPORTED — NEED_OWNER_DECISION** | Not changed (Owner config). Recommend: rotate the password, move to environment/secret store, keep a blank placeholder in Git. QA used environment overrides pointing to a local SMTP capture, so nothing real was contacted. Also `SmtpHost` is set to an e-mail address, which cannot resolve — real e-mail sending is probably failing today (earlier test runs logged `Failed`). |
| DEP-001 | HtmlSanitizer 9.0.892 (high advisory) / AngleSharp 0.17.1 (moderate) | **FIXED** (HtmlSanitizer 11.0.103 → AngleSharp 1.x) | `dotnet list package --vulnerable` clean |
| BUG-015 | About stats value mode | **VERIFIED** locally (Automatic vs Manual, EN/TH, persistence) | `about-stats.js` 20/20 |
| RBAC-003 | Non-SuperAdmin could edit/re-permission system roles | **FIXED / VERIFIED** | `RoleScopeTests` (7) |
| RT-001 | Rich text saved unsanitised in 7 entities | **FIXED / VERIFIED** (save + render + editor load) | `RichTextStorageTests` 15, `richtext-render.js` 19; legacy rows NEED_OWNER_DECISION (cleanup proposal) |
| IMG-001 | Uploads validated structurally only | **FIXED / VERIFIED** (SkiaSharp decode) | `UploadSecurityTests` 47 |

## Release handoff additions (2026-12-24)
| ID | Title | Status |
|---|---|---|
| SEC-004 | Hard-coded SMTP credentials in tracked `appsettings.json` | **FIXED in code** (env-based; disabled by default). Password rotation by Owner required; Git history not rewritten (NEED_OWNER_DECISION) |
| SEC-005 | DB connection strings with password in `docs/readme.txt` | **FIXED in code** (placeholders); rotation if real |
| BUG-018 | Usage statistics UTC vs Bangkok day grouping/display | **VERIFIED** (`UsageStatisticTests`, `closure.js`) |
| BUG-019 | Home Popup Thai text never shown (`"TH"` vs `"th"`) | **VERIFIED** (`closure.js`) |
| QA-005 | Real-PG test classes ran in parallel → read timeouts on loaded host | **FIXED** (`[Collection("RealPostgres")]`, CommandTimeout 180) |
| QA-006 | E2E fixtures assumed pre-existing data (duplicate-role key, ProductSale needs an active product, uploads path) | **FIXED** in scripts |
| NOD-001/002 | Product Sale / Footer permissions | **APPROVED by Owner** |
| REQ-002 | Multiple roles per user | **CLOSED — out of scope** |
