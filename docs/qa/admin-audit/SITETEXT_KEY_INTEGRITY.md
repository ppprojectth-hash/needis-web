# SiteText key integrity — impact assessment, migration, verification, rollback (NOT APPLIED — awaiting Owner approval)

## Current behaviour (verified in code + local test DB)
- Stored unique index `IX_SiteTexts_Key` is **case-sensitive** (`"Home.X"` and `"home.x"` can coexist).
- Consumers (`SiteTextService`) look keys up with **ordinal** comparison, so `"Home.X"` and `"home.x"` are different texts; renaming/merging existing keys could silently change public wording.
- Applied in this session (application level, new records only, no schema/data change): Create trims Key/Page, rejects empty keys, rejects a key that equals an existing key **ignoring case**, and turns a concurrent duplicate (unique-index violation) into a validation message instead of HTTP 500. Existing rows are untouched.
- Local test DB audit: 0 case-insensitive duplicates, 0 keys with surrounding whitespace. **The production DB has NOT been inspected** (not permitted); run the audit query below there first.

## Step 1 — read-only audit (safe to run on production)
```sql
-- case-insensitive duplicates
SELECT lower(btrim("Key")) AS k, count(*) AS n, array_agg("Id" ORDER BY "Id") AS ids, array_agg("Key") AS keys
FROM "SiteTexts" GROUP BY 1 HAVING count(*) > 1;
-- keys with surrounding whitespace
SELECT "Id", "Key" FROM "SiteTexts" WHERE "Key" <> btrim("Key");
```
If both return 0 rows, Step 2 is safe. If not, the Owner must decide per duplicate which record wins (never auto-merge).

## Step 2 — migration (only after Step 1 is clean and Owner approves)
```sql
BEGIN;
CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "IX_SiteTexts_Key_ci" ON "SiteTexts" (lower("Key"));  -- run outside a transaction block if using CONCURRENTLY
-- optional, only if Step 1 whitespace query returned rows and Owner approved trimming:
-- UPDATE "SiteTexts" SET "Key" = btrim("Key") WHERE "Key" <> btrim("Key");
COMMIT;
```
(EF Core equivalent: `migrationBuilder.Sql(...)` in a new migration; no model change needed.)

## Step 3 — verification
```sql
SELECT count(*) FROM pg_indexes WHERE indexname = 'IX_SiteTexts_Key_ci';                   -- expect 1
SELECT lower("Key"), count(*) FROM "SiteTexts" GROUP BY 1 HAVING count(*) > 1;              -- expect 0 rows
```
Then in the app: create `Home.X` when `home.x` exists → validation message (already enforced by the application), and run `tests/e2e/sitetext.js` + `SiteTextConcurrencyTests`.

## Rollback
```sql
DROP INDEX CONCURRENTLY IF EXISTS "IX_SiteTexts_Key_ci";
```
No data is modified by Step 2 unless the optional trim was run (keep a `SELECT "Id","Key" FROM "SiteTexts"` export first to restore the old keys).

## Executable scripts and local TEST-DB result (session 4)
Scripts: `sitetext-ci-index/01_audit.sql`, `02_migrate.sql` (self-guarding: aborts if duplicates exist; modifies no row), `03_verify.sql`, `04_rollback.sql`.
Executed ONLY on a throw-away database (`needis_idx_test`, schema-only copy of `SiteTexts` from the local TEST DB; dropped afterwards). Production was not touched.

| Step | Result |
|---|---|
| A. Before index, `Home.X` and `home.x` coexist | confirmed (2 rows) |
| B. Audit | flags the duplicate pair with ids |
| C. Migrate with duplicate present | aborted with explanatory error, index NOT created |
| D. After duplicate resolved (TEST DB only), migrate + verify | index present = 1, duplicate groups = 0 |
| E. Insert `HOME.X` | rejected (`Key (lower("Key"))=(home.x) already exists`, 23505) |
| F. 5 parallel inserts of case-variants of one key | exactly 1 row stored |
| G. Rollback | index removed, variants insertable again (previous behaviour restored) |

Impact: no code change needed (application already rejects case-variants and maps 23505 to a validation message). Status: **NEED_OWNER_DECISION** before applying to any shared/production database.
