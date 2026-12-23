# Task 21 — Monitoring & Observability

- Request counter and latency histogram: final HTTP status, route template, bounded method and outcome; no raw URL, query, header, token, identity or body. Client cancellations are separate.
- PostgreSQL/Redis: periodic readiness checks and dependency status (0 unhealthy, 1 degraded, 2 healthy) plus check duration. Log only state changes, without exceptions or connection details. Liveness/readiness response formats unchanged. The PostgreSQL probe uses a dedicated non-pooled connection with bounded connection and command timeouts; normal application query timeouts are unchanged.
- Email worker: sent, skipped, retryable/permanent failure, state update failure, queue failure. Image cleanup: completed, failed, delete failed. Normal cancellation is not a failure.
- Native .NET runtime CPU time, working set, GC and thread pool metrics via System.Runtime.
- OpenTelemetry OTLP/HTTP metrics export is opt-in. Default endpoint is blank: no new network calls or public metrics route. To connect a local collector, set Observability__OtlpMetricsEndpoint to http://127.0.0.1:4318/v1/metrics. For non-loopback use HTTPS, no embedded credentials. Only metrics are exported; existing structured logs/trace IDs remain local. No production dashboard, alert delivery, distributed tracing or deployment is configured.
- The branch workflow runs full regression tests with disposable PostgreSQL, Redis and trusted local SMTP certificate; checks known vulnerable packages; separately exercises real API readiness loss and recovery for both dependencies, checks HTTP auth behavior, verifies actual OTLP exports and absence of raw request canary. The CI sink checks presence of metric names in binary envelopes; unit tests validate dimensions, values, statuses and outcome mapping.

No real account, production API, database or credentials are used.

## Verified on 2026-12-23

[Successful GitHub Actions run 51348784698](https://github.com/Moataz-1/Smartclean/actions/runs/51348784698), tested commit 17c67ea46e1663a5fa9dec892f4f4ebdf57b8903.

- Release build: passed.
- Unit tests: 55/55; integration tests: 102/102; total 157/157. Both projects passed, including 21 new observability test cases.
- NuGet dependency audit including transitive packages: no known vulnerable packages at time of run.
- Healthy liveness and readiness: 200; anonymous products and unmatched route: 401.
- Redis outage: liveness 200, readiness 503 (about 5 seconds); readiness 200 after recovery.
- PostgreSQL outage: liveness 200, readiness 503 (about 2 seconds); readiness 200 after recovery.
- Real OTLP/HTTP export: seven expected instrument names received (HTTP request count and duration, dependency status and duration, worker outcomes, process CPU time and working set). No raw request canary found in the captured binary exports. Unit tests separately verify metric dimensions, values, and worker outcome mapping.

First run [51348190929](https://github.com/Moataz-1/Smartclean/actions/runs/51348190929) passed 157 regression tests but timed out after 20 seconds during the PostgreSQL outage check. Replaced the readiness probe with a bounded non-pooled PostgreSQL connection and SELECT 1; the full second run passed. Existing application connection/query timeouts and rate limits were not changed. Results are from temporary CI services, not a production deployment.

Task 20 was merged to main (12c09eaef36411a4319bddfdd5bfa4e258f4cc41); Task 21 remains isolated on this branch. Production collector, dashboard, alert routing and distributed tracing remain outside this phase.
