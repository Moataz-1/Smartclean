# Task 21 — Monitoring & Observability

- Request counter and latency histogram: final HTTP status, route template, bounded method and outcome; no raw URL, query, header, token, identity or body. Client cancellations are separate.
- PostgreSQL/Redis: periodic readiness checks and dependency status (0 unhealthy, 1 degraded, 2 healthy) plus check duration. Log only state changes, without exceptions or connection details. Liveness/readiness response formats unchanged. The PostgreSQL probe uses a dedicated non-pooled connection with bounded connection and command timeouts; normal application query timeouts are unchanged.
- Email worker: sent, skipped, retryable/permanent failure, state update failure, queue failure. Image cleanup: completed, failed, delete failed. Normal cancellation is not a failure.
- Native .NET runtime CPU time, working set, GC and thread pool metrics via System.Runtime.
- OpenTelemetry OTLP/HTTP metrics export is opt-in. Default endpoint is blank: no new network calls or public metrics route. To connect a local collector, set Observability__OtlpMetricsEndpoint to http://127.0.0.1:4318/v1/metrics. For non-loopback use HTTPS, no embedded credentials. Only metrics are exported; existing structured logs/trace IDs remain local. No production dashboard, alert delivery, distributed tracing or deployment is configured.
- The branch workflow runs full regression tests with disposable PostgreSQL, Redis and trusted local SMTP certificate; checks known vulnerable packages; separately exercises real API readiness loss and recovery for both dependencies, checks HTTP auth behavior, verifies actual OTLP exports and absence of raw request canary. The CI sink checks presence of metric names in binary envelopes; unit tests validate dimensions, values, statuses and outcome mapping.

No real account, production API, database or credentials are used.
