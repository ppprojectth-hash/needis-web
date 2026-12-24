-- READ-ONLY audit of existing rich-text content for unsafe HTML. Contains only SELECTs; changes nothing.
-- Run against a COPY/restore of the data (or production read-only with Owner approval). Output never needs the full text:
-- it lists table, id, column, matched pattern and a 80-char excerpt.
WITH fields(tbl, col, id, val) AS (
            SELECT 'AboutSections','DescriptionEN',"Id","DescriptionEN" FROM "AboutSections"
  UNION ALL SELECT 'AboutSections','DescriptionTH',"Id","DescriptionTH" FROM "AboutSections"
  UNION ALL SELECT 'Activities','ShortDescriptionEN',"Id","ShortDescriptionEN" FROM "Activities"
  UNION ALL SELECT 'Activities','ShortDescriptionTH',"Id","ShortDescriptionTH" FROM "Activities"
  UNION ALL SELECT 'Activities','SummaryEN',"Id","SummaryEN" FROM "Activities"
  UNION ALL SELECT 'Activities','SummaryTH',"Id","SummaryTH" FROM "Activities"
  UNION ALL SELECT 'ActivityDetailBlocks','BlockContentEN',"Id","BlockContentEN" FROM "ActivityDetailBlocks"
  UNION ALL SELECT 'ActivityDetailBlocks','BlockContentTH',"Id","BlockContentTH" FROM "ActivityDetailBlocks"
  UNION ALL SELECT 'ProductCategories','ShortDescriptionEN',"Id","ShortDescriptionEN" FROM "ProductCategories"
  UNION ALL SELECT 'ProductCategories','ShortDescriptionTH',"Id","ShortDescriptionTH" FROM "ProductCategories"
  UNION ALL SELECT 'Products','FullDescriptionEN',"Id","FullDescriptionEN" FROM "Products"
  UNION ALL SELECT 'Products','FullDescriptionTH',"Id","FullDescriptionTH" FROM "Products"
  UNION ALL SELECT 'Products','ShortDescriptionEN',"Id","ShortDescriptionEN" FROM "Products"
  UNION ALL SELECT 'Products','ShortDescriptionTH',"Id","ShortDescriptionTH" FROM "Products"
  UNION ALL SELECT 'Products','SpecificationEN',"Id","SpecificationEN" FROM "Products"
  UNION ALL SELECT 'Products','SpecificationTH',"Id","SpecificationTH" FROM "Products"
  UNION ALL SELECT 'Services','FullDescriptionEN',"Id","FullDescriptionEN" FROM "Services"
  UNION ALL SELECT 'Services','FullDescriptionTH',"Id","FullDescriptionTH" FROM "Services"
  UNION ALL SELECT 'Services','ShortDescriptionEN',"Id","ShortDescriptionEN" FROM "Services"
  UNION ALL SELECT 'Services','ShortDescriptionTH',"Id","ShortDescriptionTH" FROM "Services"
  UNION ALL SELECT 'SiteTexts','TextEN',"Id","TextEN" FROM "SiteTexts"
  UNION ALL SELECT 'SiteTexts','TextTH',"Id","TextTH" FROM "SiteTexts"
  UNION ALL SELECT 'StaffProfiles','AchievementEN',"Id","AchievementEN" FROM "StaffProfiles"
  UNION ALL SELECT 'StaffProfiles','AchievementTH',"Id","AchievementTH" FROM "StaffProfiles"
  UNION ALL SELECT 'StaffProfiles','BiographyEN',"Id","BiographyEN" FROM "StaffProfiles"
  UNION ALL SELECT 'StaffProfiles','BiographyTH',"Id","BiographyTH" FROM "StaffProfiles"
), patterns(name, rx) AS (VALUES
  ('script/style/iframe/object/embed/svg/form tag', '<\s*/?\s*(script|style|iframe|frame|object|embed|svg|math|form|link|meta|base|img|video|audio|input|button)\M'),
  ('inline event handler',                           '\son[a-z]+\s*='),
  ('javascript:/vbscript:/data: URL',                '(javascript|vbscript|data)\s*:'),
  ('style attribute',                                '\sstyle\s*='),
  ('HTML tag outside allow-list',                    '<\s*/?\s*(?!(p|br|strong|b|em|i|ul|ol|li|h2|h3|h4|a)\M)[a-zA-Z][a-zA-Z0-9]*')
)
SELECT f.tbl AS "table", f.id, f.col AS "column", p.name AS finding, left(regexp_replace(f.val, '\s+', ' ', 'g'), 80) AS excerpt
FROM fields f JOIN patterns p ON f.val ~* p.rx
ORDER BY 1, 2, 3, 4;
