# NEEDIS Website — Bug Report for the Customer (plain language)

Status date: 2026-12-23 · Candidate: see `RELEASE_CANDIDATE.md` · **Owner Acceptance: HOLD** (nothing below has been released; all checks were done on a local test copy, never on production).

Status words: **Fixed & checked** = fixed and re-tested in a browser/automatic test. **Needs your decision** = we did not change it because it affects data or business rules.

## A. What you reported

| # | What you saw | What it was | Result |
|---|---|---|---|
| BUG-014 | Raw text like `<p>…</p>` showing on cards and headings (news, services, home, product category, staff intro) | Formatted text was being shown as code on small cards | **Fixed & checked** — cards show clean text, full pages keep bold/lists/links, English and Thai |
| BUG-015 | "Numbers on the About page cannot be edited" | Three of the four cards (Global Brands, Expert Staff, Instruments Delivered) were set to *Automatic* (counted from real data), so typing a number had no effect; "24/7" was a manual card | **Fixed & checked** — every card now has a clear **Value mode**: *Automatic* (live count) or *Manual* (your number). Switching, saving, Thai/English, suffixes (`+`, `/7`) and restart persistence were tested. Please confirm this is the "homepage" numbers area you meant. |

## B. Problems we found ourselves and fixed

| # | Problem (plain words) | Impact | Result |
|---|---|---|---|
| BUG-001 | Some staff roles could change things they were not allowed to | Security | Fixed & checked (28 admin pages × all roles = 0 mismatches) |
| BUG-002 | A removed/changed permission kept working until the user logged out | Security | Fixed & checked |
| BUG-003 / 011 | Uploaded files were accepted by file name only (a disguised file or unsafe SVG could get in) | Security | Fixed & checked — every upload (banner, product, category, popup, settings, staff, media) now checks real file content, size, and decodes pictures; SVG is cleaned |
| BUG-004 | Roles could not be created or deleted | Admin usability | Fixed & checked (create, copy, delete; roles in use cannot be deleted) |
| BUG-005 | A user saved without a role silently became "Admin" | Security | Fixed & checked |
| BUG-006 | An Admin could edit/reset the Super Administrator or promote themselves | Security | Fixed & checked |
| BUG-007 | A switched-off role still gave access | Security | Fixed (automatic test only) |
| BUG-008 | Saving a role's permissions could fail halfway or leave it empty | Admin reliability | Fixed & checked |
| BUG-009 | Deleting a product that had quotation history crashed the page | Admin reliability | Fixed & checked (product is hidden instead and history is kept) |
| BUG-010 | Rare database conflict showed an error page instead of "please retry" | Reliability | Fixed & checked |
| BUG-012 / 016 | Website text with a space/different capital letters, or two people creating the same text at once, caused an error | Admin reliability | Fixed & checked |
| BUG-013 | Edit pages without an image made the browser request a broken image | Cosmetic / speed | Fixed & checked |
| BUG-017 | Thai pages showed the English company name in the header, footer and copyright | Wrong language | Fixed & checked |
| RT-001 | Rich text typed in admin (news, services, products, staff, about, website texts) was stored without cleaning | Security | Fixed & checked — cleaned when saved, when shown on the site, and when opened in the editor |
| RBAC-003 | An Admin allowed to manage roles could also change the built-in roles | Security | Fixed & checked — only the Super Administrator can change built-in roles; ordinary roles can be managed by staff who were explicitly given the right |
| DEP-001 | Two software components had published security warnings | Security | Fixed (updated) |

New by your request: **Product Sales now has its own permission** (not shared with Products). Existing roles that could edit products keep access to Product Sales automatically (one time); you can remove it per role.

## C. Needs your decision (we changed nothing)

| # | Question | Why it matters |
|---|---|---|
| **SEC-004** | The site's configuration file in the source code contains the **real e-mail (SMTP) password and mailbox address**, and the mail server setting looks wrong (an e-mail address instead of a server name), so e-mails may not be sending today. | Please **change that password**, store it outside the code, and tell us the correct mail server. We never used it; all e-mail tests went to a local test inbox. |
| NOD-001/002 | Confirm the Product Sales and Footer-Contact permission arrangement is what you want | Editor role currently can edit Footer Contact and Product Sales |
| RT cleanup | Old records saved before the fix may still contain unsafe markup in the database (harmless on screen). We prepared a read-only check and a cleanup plan. | Needs a backup and your approval before touching data (`RICHTEXT_CLEANUP_PROPOSAL.md`) |
| SiteText index | A database rule to stop upper/lower-case duplicate website-text keys is prepared and tested on a throw-away database only | Needs your approval before use on a shared database (`SITETEXT_KEY_INTEGRITY.md`) |
| REQ-002 | A user can have only one role (several roles per user not built) | Say if you need it |

## D. What was NOT tested (we do not claim these work)
* Real e-mail delivery to a real mailbox (only a local capture was used).
* Home Popup appearing on the public home page (create/edit/delete tested; public display not).
* Real production data and server (never touched); behaviour on the production operating system.
* Usage-statistics accuracy and Media Library picker inside editors.
* Full automated suite note: in one full run 2 of 301 database tests timed out on the overloaded test machine; both passed when re-run (see `RELEASE_CANDIDATE.md`).

---
## Update — release handoff (2026-12-24)
Owner decisions recorded: **NOD-001/002 approved** (Product Sales and Footer Contact keep their own permissions; backward compatibility verified by `ProductSalePermissionTests` — roles that held `Product.*` receive `ProductSale.*` once, later removals stick); **REQ-002 closed** (one role per user is kept; multiple roles are outside this release).

| # | Item | Result |
|---|---|---|
| SEC-004 | Hard-coded SMTP password / mailbox in `appsettings.json` | **Fixed in code**: credentials and mailbox removed, e-mail disabled by default, everything is read from environment variables (`docs/deployment/COOLIFY_DEPLOYMENT.md`). **Still required from you: rotate the password** — the old one remains in Git history (commit `cfdd53c`) and on GitHub. History was not rewritten. |
| SEC-005 | `docs/readme.txt` contained database connection strings with a password and a server IP | Password replaced by a placeholder. If it was a real password, rotate it. |
| BUG-018 | Usage Statistics grouped days by UTC while the filter and the rest of the admin use Bangkok time (requests between 00:00 and 07:00 landed on the previous day; times shown in UTC) | **Fixed & checked** (unit test red→green; browser check: totals equal the database, times in Bangkok time) |
| BUG-019 | Home Popup never showed its Thai title/text/button on Thai pages (language compared as "TH" instead of "th") | **Fixed & checked** (EN and TH) |
| Home Popup public | Shown when active; hidden when switched off, expired or not yet started; once-per-session works; HTML in the title is escaped; can be closed | **Verified in browser** |
| Media picker | The picker page works (lists files, Copy URL) but **is not connected to any editor** — the rich-text editor has no "insert image" button. Not a regression; nothing to fix without a new feature. | Reported |
| Statistics screenshots | The screenshots you mentioned were not attached to the request, so the exact section could not be compared. The About page stat cards were verified as described in BUG-015. | **BLOCKED — please send the screenshots** |
| DB tests timing out | Root cause: the three real-PostgreSQL test classes ran in parallel and starved a busy machine (100% CPU). They now run one after another; all pass. Not a product defect. | Fixed (test only) |
| First-run timeout of content-flow | Not reproduced in two later runs (20/20 each); treated as a cold-start timeout on the loaded machine | NOT_REPRODUCED |
