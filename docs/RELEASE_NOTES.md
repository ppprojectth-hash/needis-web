# NEEDIS — Release notes (Admin audit release, 2026-12)

Written for: the site Owner and the person deploying it.

## For site users
* Cards on Home, Services, News and Products no longer show raw `<p>…</p>` text; full pages keep bold, lists and links.
* About page numbers: each statistic card has a **Value mode** — *Automatic* (live count) or *Manual* (number you type), with optional prefix/suffix, Thai and English.
* Thai pages now show the Thai company name in header, footer and copyright.

## For administrators
* **Product Sales** has its own permissions (`ProductSale.View` / `ProductSale.Edit`). Roles that could edit products keep access automatically (one time); remove it per role if not wanted.
* **Footer Contact** has its own permissions (Editor can edit it).
* Roles can be created, copied and deleted. Staff who were explicitly given role permissions can manage *custom* roles within their own rights; only the Super Administrator can change built-in roles. A user still has **one role**.
* Uploads (banner, product, category, popup, settings, staff, media) check the real file content and decode pictures; SVG files are cleaned; unsafe or disguised files are rejected with a message.
* Rich text is cleaned when saved and when displayed.
* Deleting a product that has quotation history hides it instead of failing.
* Website-text keys: spaces / upper-lower-case duplicates and simultaneous creates no longer cause an error page.

## For the person deploying
* **E-mail settings are no longer stored in the code.** `appsettings.json` now ships with e-mail **disabled** and empty credentials; set the `EmailSettings__*` environment variables (see `docs/deployment/COOLIFY_DEPLOYMENT.md`). The previously committed SMTP password is in Git history: **rotate it**.
* No database schema change in this release; the app seeds new permission rows on first start.
* Persistent storage is required for `/app/wwwroot/uploads`.
* Components updated: HtmlSanitizer 11 (security advisory), SkiaSharp 3 (image checks).
* Optional controlled DB scripts (not run automatically): `docs/deployment/optional/`.

## Known limitations
See `docs/qa/admin-audit/RELEASE_CANDIDATE.md` and `CUSTOMER_BUG_REPORT.md` (not tested: real mail delivery, production environment, Linux runtime of the image library, Home Popup public display, usage-statistics accuracy, Media picker inside editors).
