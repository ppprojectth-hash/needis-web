# Test Matrix
| Area | Type | Result |
|---|---|---|
| Permission enforcement on write actions (153 cases) | Unit/reflection | PASS (before: 65 real FAIL) |
| PermissionService (5 cases) | Unit (EF InMemory) | PASS (before: 3 FAIL) |
| Build | dotnet build | PASS |
| CRUD / validation / search / pagination / publish / display order per module | Browser/DB | BLOCKED: no PostgreSQL or connection string in environment |
| Frontend integration, cache, images, TH/EN, contact + quotation E2E | Browser | BLOCKED (same) |
| UI/UX, responsive, JS errors | Browser | BLOCKED (same) |
| CSRF | Static | All POST actions carry ValidateAntiForgeryToken (grep); not exercised at runtime |
| Upload validation, path traversal | Static | Extension + size checked, GUID filenames (no traversal); SVG risk BUG-003 |
| Integration/API/DB/Browser regression suites | - | NOT RUN (not counted as pass) |

## P0 round
| Scenario (requested list) | Result |
|---|---|
| 1-3 create role -> assign permissions -> create user with role | PASS (unit, EF InMemory) |
| 4-7 login, menu, allowed/denied functions | Server permission logic PASS (unit); real login/menu/browser BLOCKED |
| 8-9 add/revoke permission, effect on live session | PASS (unit: same principal, new request) |
| 10 logout/login, persistence | BLOCKED (needs real DB/browser) |
| Roles tested: SuperAdmin, Admin, custom (Reviewer/Lower/Mgr/Strong) | unit only. Editor, Sales, Viewer seed definitions covered by round-1 reflection tests, not exercised as logged-in users |
| Mutation check: removing SuperAdmin guards makes 2 tests fail | done |
| "Before" failures for BUG-004..008 | Not captured: Create/Delete did not exist (code would not compile); others verified by code reading + mutation, not by a failing run on old code |
