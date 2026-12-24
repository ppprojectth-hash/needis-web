# NEEDIS — Coolify deployment guide (release RC-2026-12-23 + SEC-004 fix)

Written for: the Owner performing the manual Coolify deployment. Nothing here has been run against production.

## 0. Before you deploy (mandatory)
1. **Rotate the SMTP password now.** The old password was committed to Git history (commit `cfdd53c`, file `appsettings.json`) and is on GitHub. Removing it from the new commit does **not** make it secret again. Change it at the mail provider (or create a new app password), then put the new value only in Coolify (section 2). History was *not* rewritten; if you want it purged (`git filter-repo` + force-push + re-clone for everyone) approve that separately — rotation is the actual fix.
2. **Back up the production database** (section 5).
3. Confirm in Coolify which branch the application deploys from and whether *Auto Deploy* / webhooks / PR previews are on. Push of branch `fix/admin-full-audit` deploys nothing unless Coolify is set to that branch.

## 1. Build
Dockerfile (unchanged): .NET 10 SDK build → ASP.NET 10 runtime, listens on `http://0.0.0.0:10000` → set Coolify *Ports Exposes* = `10000`. The test project is excluded from the build (`Compile Remove="tests\**"`). Native image library for Linux is bundled (`SkiaSharp.NativeAssets.Linux.NoDependencies`, no apt packages needed). **First Linux run is the first time this library runs on Linux — see smoke test step 7.**

## 2. Environment variables (Coolify → Environment)
| Variable | Required | Notes |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | yes | `Production` |
| `ASPNETCORE_URLS` | yes | `http://0.0.0.0:10000` (already set in Dockerfile) |
| `ConnectionStrings__DefaultConnection` | yes | `Host=…;Port=5432;Database=…;Username=…;Password=…` |
| `AdminSeed__Password` | yes | App refuses to start without it. Seeds/maintains the initial `admin` login. Use a new strong value. |
| `EmailSettings__EnableEmailSending` | yes for e-mail | `true` — **default in Git is now `false`** (was `true` with embedded credentials) |
| `EmailSettings__SmtpHost` | with e-mail | a **server name** such as `smtp.office365.com` / `smtp.gmail.com`. The old config had an e-mail address here, which cannot work. |
| `EmailSettings__SmtpPort` | optional | default `587` |
| `EmailSettings__EnableSsl` | optional | default `true` |
| `EmailSettings__SmtpUsername` | with e-mail | mailbox login |
| `EmailSettings__SmtpPassword` | with e-mail | **new, rotated** password — mark as secret |
| `EmailSettings__FromEmail` | optional | default `admin@neediss.com` (must be allowed by the SMTP account) |
| `EmailSettings__FromName` | optional | default `Neediss Website` |
| `EmailSettings__AdminNotificationEmail` | with e-mail | who receives contact/quotation notifications (was hard-coded; now empty by default = no notification) |
| `FeatureFlags__*` | optional | defaults in `appsettings.json` |

Note: older docs listed `EmailSettings__SmtpUser/SmtpPass`; the correct names are `SmtpUsername` / `SmtpPassword`.

## 3. Persistent storage (Coolify → Storages)
* Mount a **persistent volume at `/app/wwwroot/uploads`** (banner, product, media, staff files). Without it every redeploy deletes uploaded files.
* ASP.NET data-protection keys are not persisted by the app (unchanged behaviour): each redeploy/restart signs admins out and invalidates open forms. Optional: mount a volume and set `DOTNET_` data-protection path — not changed in this release (no enhancements).

## 4. Database migrations
* **No new EF migration is added by this release.** Latest migration in code: `20260714154817_SyncLatestModelChanges` (model verified in sync).
* The app does **not** migrate on start. Make sure production already has all migrations. Safe, idempotent script (skips what is already applied): `docs/deployment/migrations-idempotent.sql` — run with `psql -f` against the production DB **after** the backup, or compare `SELECT max("MigrationId") FROM "__EFMigrationsHistory";`.
* On first start the app **seeds data** (idempotent): new permission keys `ProductSale.View/Edit` (granted once to roles that held `Product.View/Edit`), `FooterContact.*`, `Role.Create/Delete/AssignPermissions` (SuperAdmin only). Admin revocations are respected afterwards.
* Not executed automatically, run only when approved: `docs/deployment/optional/` (rich-text cleanup, SiteText unique index).

## 5. Backup & rollback
Backup (before deploy):
```
pg_dump -Fc -h <host> -U <user> -d <db> -f needis_before_release_$(date +%F).dump
```
Also snapshot the uploads volume. Rollback:
1. Coolify → Deployments → redeploy the previous successful image/commit (`f7551ef` is the previous release).
2. The release changes **no schema**, so the old build runs on the same DB. New permission rows are harmless to the old build.
3. Only if data was damaged: `pg_restore --clean --if-exists -d <db> needis_before_release_….dump` (stop the app first).
4. Re-point the SMTP env vars if you revert (the old build reads the same names).

## 6. Post-deployment smoke test
1. `/`, `/?lang=th`, `/About`, `/Product`, `/Services`, `/Activity`, `/Contact` → 200, no raw `<p>` text on cards, Thai pages show the Thai company name.
2. `/Admin/Account/Login` with `admin` + `AdminSeed__Password` → dashboard.
3. Admin → Roles: SuperAdmin sees Create/Clone; Permissions list shows *Product Sales* group.
4. Admin → About → Stat Cards: set a card to *Manual*, value 50 → `/About` shows `50+`; set back to Automatic.
5. Admin → Product Sales opens; a role with only Product permissions created **before** this release still sees it (one-time mapping).
6. Contact form: submit a test message → record appears in Admin → Contact Messages; if e-mail is enabled, one notification arrives at `AdminNotificationEmail`, Admin → E-mail log shows `Success`.
7. Upload a real PNG/JPG banner (decode check on Linux) → accepted; rename a text file to `.png` → rejected.
8. Upload an SVG containing `<script>` → script removed/rejected; `/uploads/*.svg` served with `Content-Security-Policy: sandbox`.
9. Static uploads survive a redeploy (volume check).
10. Logs: no `SkiaSharp`/`DllNotFound` errors; no unhandled exceptions on step 1–9.
