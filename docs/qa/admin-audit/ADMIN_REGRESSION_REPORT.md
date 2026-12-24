# Regression Report
Run (P0 round): 185 tests, 185 passed (`p0-after.trx`). Earlier: 158 passed, 0 failed (`TestResults/after.trx`). Build succeeded.
NOT RUN: integration, DB, API, browser E2E, cross-module and frontend regression (environment lacks PostgreSQL).
Conclusion: BUG-001/002 are fixed at unit level only. Per governance they are not VERIFIED until the browser retest is done, and the audit is NOT complete.

## Resume session 2026-12-23 (executed)
xUnit incl. real PostgreSQL 16 tests: 209 tests; after fixes all pass except one infra timeout re-run green (see SESSION_CHECKPOINT). Browser E2E (Playwright, local PG): content-flow 20/20, p0-role-user 25/25, roles-matrix 6 roles/0 mismatches. Still NOT_TESTED: see SESSION_CHECKPOINT "Pending".
Final run of this session (after all fixes): xUnit 215/215 (real PostgreSQL included); E2E content-flow 20/20, p0-role-user 25/25 (x2), roles-matrix 6 roles 0 mismatches, sitetext 9/9, banner-i18n 11/12 (open BUG-011). Crawl and remaining modules: see SESSION_CHECKPOINT. Owner Acceptance remains HOLD.

## Session 3 final-candidate run (2026-12-23)
Build 0 errors. xUnit 270/270 (real PostgreSQL included, NEEDIS_TEST_PG set). Browser E2E: content-flow 20/20, p0-role-user 25/25, roles-matrix all roles 0 mismatches, sitetext 9/9, banner-i18n 12/12, richtext-render 18/18, about-stats 14/14, uploads 22/22. Mutation checks: disabling the SVG sanitiser fails 15 upload tests. Not re-run on this build: the full crawl (last full crawl 2026-12-23 on the pre-BUG-013 build; targeted re-probe passed). Test-quality audit: no `|| true`; two false-green sources found and fixed (QA-001, QA-003). Everything in FEATURE_COVERAGE_MATRIX marked NT was NOT run.

## Session 4 final regression (RC-2026-12-23)
xUnit 299/301 (2 PG timeouts on overloaded host; re-run 3/3) · E2E: content-flow 20, p0-role-user 25, roles-matrix 9×28 = 0 mismatches, sitetext 9, banner-i18n 12, richtext-render 19, about-stats 20, uploads 22, email 9, modules 55, settings 12 · crawl 149 admin pages × 3 viewports: 0 defects (19 findings = guessed routes + sitemap.xml) · release smoke 18/18. Details: `RELEASE_CANDIDATE.md`.
