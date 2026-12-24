# Optional, separately-controlled database scripts (NOT part of automatic deployment)
Run only with Owner approval, after a `pg_dump` backup, never automatically.
| Folder | Purpose | Order |
|---|---|---|
| `richtext-cleanup/` | Clean unsafe markup already stored in rich-text columns (dry-run by default, backup table, rollback) | 01 audit → 02 cleanup (dry run, then `-v apply=1`) → 01 audit again → (03 rollback if needed) |
| `sitetext-ci-index/` | Case-insensitive unique index on `SiteTexts.Key` (aborts itself if duplicates exist) | 01 audit → 02 migrate → 03 verify → (04 rollback) |
Run example: `psql -h HOST -U USER -d DB -v ON_ERROR_STOP=1 -f 02_cleanup.sql`
Both were executed only on isolated local TEST databases.
