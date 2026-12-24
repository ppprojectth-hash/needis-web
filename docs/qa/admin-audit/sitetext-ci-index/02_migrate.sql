-- Adds a case-insensitive unique index. Aborts (changes nothing) if duplicates exist. Does not modify any row.
BEGIN;
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM "SiteTexts" GROUP BY lower("Key") HAVING count(*) > 1) THEN
    RAISE EXCEPTION 'Case-insensitive duplicate SiteText keys exist - run 01_audit.sql and resolve with the Owner first';
  END IF;
END $$;
CREATE UNIQUE INDEX "IX_SiteTexts_Key_ci" ON "SiteTexts" (lower("Key"));
COMMIT;
