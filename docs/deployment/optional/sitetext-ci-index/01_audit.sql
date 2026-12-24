-- READ-ONLY. Run first. Any row returned = Owner decision needed (never auto-merge).
SELECT 'case-insensitive duplicate' AS issue, lower(btrim("Key")) AS key_norm, array_agg("Id" ORDER BY "Id") AS ids, array_agg("Key") AS keys
FROM "SiteTexts" GROUP BY 2 HAVING count(*) > 1
UNION ALL
SELECT 'surrounding whitespace', btrim("Key"), ARRAY["Id"], ARRAY["Key"] FROM "SiteTexts" WHERE "Key" <> btrim("Key");
