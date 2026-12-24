# Feature Coverage Matrix

Legend — **B** = verified by browser E2E (Playwright) with DB check; **U** = unit / real-PostgreSQL test only; **S** = static review only; **NT** = NOT_TESTED. Nothing marked B/U is claimed beyond what the cited script/test asserts.
Last updated 2026-12-23 (session 3). Evidence files are in `TestResults/`.

| Area | Create | Edit | Delete | Active/Publish | Public reflection | TH/EN | Upload | Auth (RBAC) | Notes / script |
|---|---|---|---|---|---|---|---|---|---|
| Users | B | B | – | B (deactivate, live session) | – | – | – | B | `p0-role-user` 25 steps |
| Roles / Permissions | B (create, clone) | B | B (blocked if in use) | B | – | – | – | B (6 roles × 28 URLs) | `p0-role-user`, `roles-matrix`, `PermissionCatalogTests` |
| Product + Category | B | B | B (+ history-safe, BUG-009) | B | B | EN B / TH NT | B (image, PDF) | B | `content-flow`, `uploads`, `ProductDeleteTests` |
| Product Sale | NT | NT | NT | NT | NT | NT | – | U (mapping) | NOD-001 |
| Quotation / Contact | B (public) | B (status) | NT | – | B (admin list) | NT | – | U | `content-flow`; **email delivery NT** (no SMTP sink yet) |
| Services | B (create/delete) | NT | B | NT | B (list, home, detail text) | EN B | U | U | `richtext-render` (text only) |
| Activities / News | B | NT | B | B (published) | B | EN+TH B | B (cover) | U | `richtext-render`, `uploads` |
| About: stat cards | B | B | NT | NT | B | EN+TH B | – | U | `about-stats` (BUG-015) |
| About: sections / history / brand / staff | NT | NT | NT | NT | NT | NT | U | U | NOT_TESTED in browser |
| Banner | B | B | B | B (schedule: expired, future) | B | EN+TH B | B | U | `banner-i18n`, `uploads` |
| Home Popup | NT | NT | NT | NT | NT | NT | U | U | NOT_TESTED |
| Media Library | B (upload) | NT | NT | NT | – | – | B | U | `uploads` |
| SiteText | B | B | – | B | B | EN+TH B | – | U | `sitetext`, `SiteText*Tests` |
| Site Settings / Footer Contact | NT | NT | – | – | NT | NT | U | U (NOD-002 mapping) | NOT_TESTED in browser |
| SEO settings / redirects | NT | NT | NT | NT | NT | – | – | U | NOT_TESTED |
| Email logs / notifications | – | – | – | – | – | – | – | – | SMTP unset locally; send failure logged; **NOT_TESTED** (needs local SMTP sink) |
| Usage statistics, Dashboard, Manual | NT | – | – | – | NT | – | – | B (menu visibility) | crawl: pages load without errors |
| Language switch | – | – | – | – | B | B (open-redirect safe) | – | – | `banner-i18n` |
| Responsive / console / network | – | – | – | – | crawl (142 admin + public × 3 viewports) | – | – | – | `crawl-findings.json`; mobile overflow findings **NOT_REPRODUCED** in the 2026-12-23 crawl |

## Cross-cutting
| Concern | Status |
|---|---|
| Rich text rendered safely (BUG-014) | Activity, Service, Category, Home cards, staff excerpt fixed + B; About body/Product already sanitised; SiteText/Banner/Popup/ProductSale/Brand render sites **NT** |
| Upload security (BUG-003/011) | U 42 tests + B 22 checks on 5 endpoints; remaining endpoints share the helper (U only) |
| Concurrency (BUG-010/016) | real-PG tests for role create, role delete vs assign, last-SuperAdmin, rollback, SiteText create, product delete |
| Persistence after app restart / logout-login | login/logout B (`p0-role-user`); full restart verification of BUG-014/015 data: see SESSION_CHECKPOINT |

## Session 4 update (supersedes the NT cells above where stated)
| Area | Status | Evidence |
|---|---|---|
| Product Sale — create/edit/list/delete, dedicated `ProductSale.*` permissions | B (CRUD) · permission matrix B | `modules.js` 55/55, `roles-matrix.js` 0 mismatches, `ProductSalePermissionTests` |
| About: history, brand partners, staff profiles — create/edit/delete | B; public About page reflects brand/history (informational check) | `modules.js` |
| Home Popup — create (image required, validated)/edit/delete | B; public display depends on active window + JS (public reflection NOT_TESTED) | `modules.js` |
| SEO redirects, SEO settings — create/edit/delete | B | `modules.js` |
| Services, Activities — create/edit/delete + public reflection | B (EN); TH covered for Activities by `richtext-render` | `modules.js` |
| Site Settings, Footer Contact — edit, validation, public reflection EN+TH | B (with DB snapshot/restore) — found **BUG-017** | `settings.js` 12/12 |
| Media Library — upload/edit/delete | B | `settings.js` |
| Contact / Quotation e-mail (admin notification, customer auto-reply, escaping, log) | B via local SMTP capture, never a real mailbox | `email.js` 9/9, `content-flow.js` |
| Remaining NOT_TESTED | Home Popup public display, Usage statistics/Dashboard data accuracy, TH on Product/About/Contact public pages beyond crawl, Media picker inside editors |
