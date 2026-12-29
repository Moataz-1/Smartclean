# CC-15–17 — Monatsberichte, Prämien, Benachrichtigungen

All operations are described in German in Swagger. The English API and code identifiers do not change.

* Create an immutable report after the month and after required detailed customer evaluation. Reports are stored per company/site/month with a downloadable PDF and JSON snapshot, private to authorized customers/admins. Monthly report generation is explicitly initiated by an administrator. The PDF uses a basic text layout with German Latin-1 characters.
* The default is in-app delivery. Customer opts in per company; a pending job rechecks opt-in, current account and current site access before sending the PDF. SMTP acceptance is not a guarantee of recipient delivery.
* Finance period must be closed. The upper limit equals 20% of positive net revenue minus ordinary costs, before income taxes and bonus. Amounts are euro cents rounded down.
* Score: customer stars 50%; for sites without fixed time: task completeness 25%, completed scheduled days 15%, complaints 10%. Fixed-time days: task completeness 20%, completed scheduled days 10%, complaints 5%, punctuality 15%. Mixed months weight the two variants by share of scheduled days with deadlines. Complaint score = one minus complaint count divided by scheduled days, bounded 0–1.
* The scored amount is split into planned daily shares; only fully checked and signed completed days earn the daily share. Split equally between actual signed participants; remaining cents go to lowest participant ID. Deleted employee references are not reassigned. No automatic payroll payout. Only admin approval reveals the employee's own total and sends the bonus notification.
* Customers get plan approvals, complaint changes and archived reports; mandatory evaluation status is included in notifications. Employees receive only bonus approval notifications.
* Regression tests cover archive and consent, scoped access/revocation, immutable PDF, bonus division, deadline scoring, loss and rounding. Browser tests execute actual Swagger UI operations; database backup tests exercise all six tables.
