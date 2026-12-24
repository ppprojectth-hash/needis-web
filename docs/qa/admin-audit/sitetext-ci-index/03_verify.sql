SELECT count(*) AS index_present_expect_1 FROM pg_indexes WHERE indexname = 'IX_SiteTexts_Key_ci';
SELECT count(*) AS duplicate_groups_expect_0 FROM (SELECT 1 FROM "SiteTexts" GROUP BY lower("Key") HAVING count(*) > 1) d;
