# Task 22 HTTP regression tests

Uses the actual Release API over trusted local HTTPS and disposable PostgreSQL/Redis. Seed opt-in creates only synthetic customers, administrator and pending-account fixture. The test target is fixed to localhost; no live account or external mail is used.

Test cases exercise anonymous auth, successful/invalid/pending login, secure auth cookie and headers, CSRF, role restrictions, catalog pagination/search/sort, input validation, isolated baskets and server-authoritative prices, category/product CRUD and referential integrity, basket refresh after price changes/deletion, and logout. Existing 157 .NET tests are also run. File uploads, deployment and frontend E2E are separate tasks.

No business feature or production code change is intended.

## Verified 2026-12-23

[Successful workflow run 51350207195](https://github.com/Moataz-1/Smartclean/actions/runs/51350207195), tested commit c4ad5412a9df5354669a1343af5274b51bd0f4b9. All 55 unit tests, 102 .NET integration tests and 13 HTTP regression tests passed (170 total). Release build passed; package audit found no known vulnerable packages. No application/business code changed.
