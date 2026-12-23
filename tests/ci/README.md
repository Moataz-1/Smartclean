# Smartclean CI quality gates — Task 23

The reusable repository CI workflow runs on pushes to main and designated stabilization branches, pull requests targeting main, and manual dispatch. Jobs use independent GitHub-hosted runners and generated localhost-only PostgreSQL/Redis/SMTP test fixtures. Credentials are generated at runtime; no deployment credentials, external mail or production services are used.

Quality gates:
- Restore, Release build with warnings treated as errors, and whitespace check.
- Both .NET test projects must execute at least the existing regression baseline (157 cases), with no failures or skipped tests.
- Audit direct and transitive NuGet packages.
- Release publish validation (output is not deployed).
- HTTP regression suite against the actual API (13 test cases).
- Monitoring smoke, real dependency outages/recovery and OTLP export validation.
- Result summaries attached to each run. Raw telemetry and server logs are not uploaded.

Older task-specific workflows remain historical branch-only workflows. The CI itself fails when a gate fails. Repository settings must separately require the workflow's checks for protected merges; no branch protection or hosting changes have been made under this task.

The CD/deployment portion is deliberately deferred until hosting is selected.
