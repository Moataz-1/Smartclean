# CC-04 Swagger browser verification

The `swagger` CI scenario starts the real API in Development on isolated loopback PostgreSQL and Redis services. Playwright opens Swagger UI and interacts with the actual operation controls (Try it out, parameters, request body, Execute). It checks both the real network response and the rendered HTTP status, and verifies returned contract data.

Only synthetic CI accounts are used. No production service or developer database is accessed. Results include a status-only JSON report, a text checklist and screenshots of the overview and successful read-only contract operations. Login credentials, CSRF values and authorization cookies are not written to reports or screenshots.

The suite covers all nine contract endpoints plus their company, location and authentication prerequisites. Required-field UI validation and the wider security regressions remain covered by the existing quality and HTTP scenarios.

Run via GitHub Actions on a CleanCheck branch. The browser test intentionally refuses to run outside the isolated CI context.
