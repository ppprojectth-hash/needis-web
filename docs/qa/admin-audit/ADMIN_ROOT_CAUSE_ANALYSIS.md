# Root Cause Analysis
- BUG-001: policies were registered for every key (Program.cs) but the Edit-level keys were never attached to actions. Pattern: one class-level View policy covers whole controller. Prevented going forward by reflection test `AdminPermissionEnforcementTests`, which fails for any new write action lacking a non-View permission.
- BUG-002: authorization state copied into the cookie at login and never revalidated. Fixed by loading user (IsActive, Role) per request via the existing per-request cache.

## Session 3
- BUG-014: presentation layer treated rich-editor HTML as plain text (encoded output). Only Product had been migrated to `IRichContentService`. Pattern: new rich fields were added in admin without updating every public render site; there was no test linking editor fields to public rendering (now `richtext-render.js`).
- BUG-015: the admin form exposed a field (Manual Value) that is semantically valid only for one of four Source Types; the server accepted and ignored it. Pattern: silent acceptance of ignored input. Prevented by server validation + UI disable + tests.
- BUG-011: security check was duplicated ~20 times as an extension allow-list. Fixed by one central component and by removing direct file writes elsewhere (grep gate).
- BUG-016: check-then-insert without handling the unique-index outcome. Same pattern as BUG-010; now handled for SiteText.
