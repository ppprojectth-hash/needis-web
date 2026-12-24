# Fix Changelog
- Controllers (14 files): added method-level `[RequirePermission(...Edit)]` to Create/Edit/Delete/Item/Tag/UpdateStatus actions and their form GETs.
- Services/Permissions/PermissionService.cs: DB-authoritative role and IsActive check.
- Needis.Web.csproj: exclude `tests\**` from main compile. Program.cs: `public partial class Program` (test assembly reference).
- New: tests/Needis.Web.Tests (xUnit; reflection + EF InMemory).
- No schema, migration, or data changes. Nothing deployed.

## Round 2 (P0)
- AdminRoleController: Create, soft Delete, hardened UpdatePermissions, name uniqueness, SuperAdmin role cannot be deactivated.
- AdminUserController: DB-based actor checks, mandatory valid active role, SuperAdmin account protection, no self role change, last-SuperAdmin guard on Edit.
- PermissionService: inactive/deleted role grants nothing.
- Views: Role Create page, Add Role / Delete buttons (shown only with Role.Edit).
- No schema/migration change. Uses existing AdminRole columns.

## Resume session 2026-12-23
- ProductController.Delete: reset entity state before deactivate fallback (BUG-009).
- Helpers/SerializableTx.cs: tolerate rollback of completed transaction (BUG-010).
- tests: ProductDeleteTests (new, real PG), PermissionCatalogTests.RepoRoot via CallerFilePath, content-flow.js assertions un-masked.
- No schema/migration/business-rule change. Nothing pushed or deployed.
- SiteTextController.Create: trim Key/Page before duplicate check; reject empty-after-trim (BUG-012).
- 9 Admin Edit views: image preview placeholder is a 1x1 data URI instead of "#" (BUG-013).
- tests: SiteTextTests (new), e2e banner-i18n.js / sitetext.js (new), p0-role-user.js made re-runnable.

## Session 3 (2026-12-23)
- Public views (Activity, Services, Home, Product header, Quotation, About staff) render rich text via IRichContentService (plain-text excerpts / sanitised HTML) — BUG-014.
- AboutStatCard: Manual Value only for Manual source, range validation, help text, JS toggle (Create/Edit) — BUG-015.
- New Helpers/UploadSecurity.cs; all upload endpoints + MediaFileService + ImageUploadHelper routed through it; Program.cs adds nosniff for /uploads and sandbox CSP for SVG — BUG-011/003.
- SiteTextController.Create: case-insensitive duplicate check, unique-violation → validation message — BUG-012b/016.
- Tests: UploadSecurityTests, AboutStatCardTests, SiteTextConcurrencyTests, PgGate (loud failure), fixture timeouts; e2e richtext-render/about-stats/uploads.
- Docs: FEATURE_COVERAGE_MATRIX.md, SITETEXT_KEY_INTEGRITY.md (migration prepared, not applied).
- No schema change, no migration applied, no data modified (except local throw-away test DB).

## Session 4 changes
Value-mode UI (Create/Edit AboutStatCard); ProductSale.* permissions (catalog, seeder, controller, sidebar); AdminRoleController system-role guards; RichTextStorage + AppDbContext save hook + editor-load sanitising; HtmlSanitizer 11.0.103; SkiaSharp decode check in UploadSecurity; TH company name in header/footer; test/E2E additions (RoleScopeTests, ProductSalePermissionTests, RichTextStorageTests, email/modules/settings E2E, smtp-sink). Docs: licence review, rich-text audit SQL + cleanup proposal, SiteText scripts, customer bug report, release candidate.
