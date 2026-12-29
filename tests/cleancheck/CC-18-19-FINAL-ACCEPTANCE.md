# CleanCheck — Abschlussprüfung und Abnahme

## CC-18 — Übersichten und dokumentierter Verlauf

- `GET /api/cleancheck/me/dashboard`: current German calendar day, only active authorized sites; optional company and pagination (max 50). Counts are over the entire authorized scope, not the current page. Active contract and latest approved plan are hints, not a guarantee of work due on that date; daily checklist endpoint determines due tasks. Customer gets only assigned sites, employee only current sites and own assignment-related complaints and completed-period rating. Administrator alone sees last completed calendar month's **closed** finance data and active assignment/contract counts; this is neither a tax estimate nor the final payroll. No persistent cache introduced in this change.
- `GET /api/cleancheck/companies/{companyId}/audit-history`: admin-only, documented business events in chronological order, optionally by site, paginated, up to 366 calendar days at a time (default last 30 days). Company-wide financial closure appears without a site filter. Derived from persistent historical records, not a comprehensive immutable audit log of every CRUD edit or security event. Removed actor references are nullable; no reconstruction of events that were not recorded. No comment bodies, passwords, secret tokens or financial amounts in the history.
- SQL projections are bounded and set-based. Integration tests assert identical query count for page sizes 1 and 50. Access is freshly checked on each request; cross-company data is excluded.

## CC-19 — final manual acceptance (after automated CI green)

Use an isolated local test database and test customer/employee accounts. Do not copy production data or secrets to Swagger or screenshots. Start the API and use Swagger German documentation. Select the appropriate test identity before each role change. Read actual IDs from each successful response, not example placeholder values.

| Sequence | German Swagger section | Expected outcome |
| --- | --- | --- |
| 1 | Unternehmen, Reinigungsstandorte | Create two companies, multiple sites and separate customer access. Outsiders cannot access other sites. |
| 2 | Verträge | Active contract with sites and monthly net revenue/costs. Closed monthly financial period is immutable. |
| 3 | Mitarbeiterzuordnungen, Standortzugriff | Primary worker and replacement; future assignment preview; customer sees only own site workers. |
| 4 | Reinigungspläne | Draft with agreed workdays and tasks, admin approval, next version preserves old plan. |
| 5 | Reinigungsdurchführung | Two workers participate, check tasks and sign. Only all signatures complete day; time evaluation only if fixed deadline. |
| 6 | Standortbewertungen, Öffentliche Bewertungen | Previous completed monthly evaluation mandatory, optional weekly evaluation, public consent plus moderation; one public QR and no anonymous write. |
| 7 | Reklamationen | Open, acknowledge, assign, resolve and close; repeat issue triggers control visit; SLA business time. |
| 8 | Büro-Zustandsprüfung | Admin monthly six-area check; private JPEG; reject invalid uploads and foreign access. |
| 9 | Monatsberichte, Benachrichtigungen | Archived PDF after completed period with mandatory evaluation. Default in app, optional email per company and revocation. |
| 10 | Mitarbeiterprämien | From closed site-month finances and archived report; calculated on signed historical scheduled work. Admin approves once; employee sees own approved share only. |
| 11 | CleanCheck-Übersicht, Unternehmensverlauf | Role-specific overview and admin-only filtered history; revoke access and re-check. |

Monthly evaluation and bonus prerequisites intentionally require completed historical periods; a plan cannot be approved retroactively. A complete simulated month with fixed test clock is covered by integration tests rather than waiting one calendar month or manually altering a real database.

## Gates

Full Release build, .NET unit/integration regression, dependency vulnerability scan, publish (no deployment), actual Chromium Swagger Execute workflow, PostgreSQL migration/backup/restore, HTTP regression, monitoring, Redis reliability, storage. No merge to main pending owner acceptance. Deferred mobile/store features, cache expansion and extra infrastructure/security roadmap are separate tasks; no production deployment or store approval is implied.
