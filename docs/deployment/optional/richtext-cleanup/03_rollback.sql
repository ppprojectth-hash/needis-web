-- Restores the original text of every value changed by 02_cleanup.sql (from "_richtext_cleanup_backup"). Keeps the backup table.
\set ON_ERROR_STOP on
BEGIN;
DO $do$
DECLARE b record; n bigint := 0;
BEGIN
  FOR b IN SELECT * FROM "_richtext_cleanup_backup" LOOP
    EXECUTE format('UPDATE %I SET %I = $1 WHERE "Id" = $2', b.tbl, b.col) USING b.original, b.id;
    n := n + 1;
  END LOOP;
  RAISE NOTICE 'restored % value(s)', n;
END $do$;
COMMIT;
