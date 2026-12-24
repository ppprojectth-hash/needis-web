-- CONTROLLED CLEANUP of unsafe markup already stored in rich-text columns. NOT run by the application. NOT run in this release.
-- Default = DRY RUN (everything rolled back, only counts are printed).  Apply:  psql ... -v apply=1 -f 02_cleanup.sql
-- Every changed value is first copied to "_richtext_cleanup_backup" (original text) so 03_rollback.sql can restore it.
-- Removes: script/style/iframe/object/embed blocks, stray dangerous tags, on*= handlers, style= attributes, javascript:/vbscript:/data: URLs.
-- Keeps: p, br, strong, b, em, i, ul, ol, li, h2-h4, a and all text. Public pages sanitise on render anyway; this only cleans the stored data.
-- PREREQUISITE: full database backup (pg_dump) and Owner approval. Run 01_audit_readonly.sql before and after.
\set ON_ERROR_STOP on
\if :{?apply}
\else
  \set apply 0
\endif

BEGIN;

CREATE TABLE IF NOT EXISTS "_richtext_cleanup_backup"(
  tbl text NOT NULL, col text NOT NULL, id bigint NOT NULL, original text, backed_up_at timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (tbl, col, id));

CREATE FUNCTION pg_temp.rt_clean(v text) RETURNS text LANGUAGE plpgsql IMMUTABLE AS $f$
DECLARE r text := v; blk text;
BEGIN
  IF r IS NULL OR r !~ '<' THEN RETURN r; END IF;
  FOREACH blk IN ARRAY ARRAY['script','style','iframe','object','embed'] LOOP
    r := regexp_replace(r, '<' || blk || '[^>]*>[^<]*(<(?!/' || blk || ')[^<]*)*</' || blk || '\s*>', '', 'gi');
  END LOOP;
  r := regexp_replace(r, '</?\s*(script|style|iframe|object|embed|link|meta|base|form|input|button|svg|math|img|video|audio)\M[^>]*>', '', 'gi');
  r := regexp_replace(r, '\s+on[a-z]+\s*=\s*("[^"]*"|''[^'']*''|[^\s>]+)', '', 'gi');
  r := regexp_replace(r, '\s+style\s*=\s*("[^"]*"|''[^'']*'')', '', 'gi');
  r := regexp_replace(r, '((?:href|src)\s*=\s*["'']?)\s*(?:javascript|vbscript|data)\s*:[^"''>\s]*', '\1#', 'gi');
  RETURN r;
END $f$;

DO $do$
DECLARE t record; n bigint; total bigint := 0;
BEGIN
  FOR t IN SELECT * FROM (VALUES
    ('AboutSections','DescriptionEN'),('AboutSections','DescriptionTH'),
    ('Activities','ShortDescriptionEN'),('Activities','ShortDescriptionTH'),('Activities','SummaryEN'),('Activities','SummaryTH'),
    ('ActivityDetailBlocks','BlockContentEN'),('ActivityDetailBlocks','BlockContentTH'),
    ('ProductCategories','ShortDescriptionEN'),('ProductCategories','ShortDescriptionTH'),
    ('Products','FullDescriptionEN'),('Products','FullDescriptionTH'),('Products','ShortDescriptionEN'),('Products','ShortDescriptionTH'),
    ('Products','SpecificationEN'),('Products','SpecificationTH'),
    ('Services','FullDescriptionEN'),('Services','FullDescriptionTH'),('Services','ShortDescriptionEN'),('Services','ShortDescriptionTH'),
    ('SiteTexts','TextEN'),('SiteTexts','TextTH'),
    ('StaffProfiles','AchievementEN'),('StaffProfiles','AchievementTH'),('StaffProfiles','BiographyEN'),('StaffProfiles','BiographyTH')
  ) AS x(tbl, col) LOOP
    EXECUTE format('INSERT INTO "_richtext_cleanup_backup"(tbl,col,id,original) SELECT %L,%L,"Id",%I FROM %I WHERE %I IS DISTINCT FROM pg_temp.rt_clean(%I) ON CONFLICT DO NOTHING',
                   t.tbl, t.col, t.col, t.tbl, t.col, t.col);
    EXECUTE format('UPDATE %I SET %I = pg_temp.rt_clean(%I) WHERE %I IS DISTINCT FROM pg_temp.rt_clean(%I)', t.tbl, t.col, t.col, t.col, t.col);
    GET DIAGNOSTICS n = ROW_COUNT;
    IF n > 0 THEN RAISE NOTICE '%.% : % row(s) cleaned', t.tbl, t.col, n; END IF;
    total := total + n;
  END LOOP;
  RAISE NOTICE 'TOTAL rows changed: %', total;
END $do$;

\if :apply
  \echo APPLYING (COMMIT)
  COMMIT;
\else
  \echo DRY RUN - rolling back, nothing changed. Re-run with -v apply=1 to apply.
  ROLLBACK;
\endif
