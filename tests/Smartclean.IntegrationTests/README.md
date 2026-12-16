# Smartclean integration tests

## PostgreSQL

PostgreSQL-backed tests require all four dedicated settings:

- `SMARTCLEAN_TEST_DB_CONNECTION_STRING`
- `SMARTCLEAN_TEST_DB_HOST`
- `SMARTCLEAN_TEST_DB_NAME`
- `SMARTCLEAN_TEST_DB_USERNAME`

The host, database name, and username in the connection string must exactly match their corresponding expected-value settings. Multi-host connection strings are rejected. The host must be loopback or explicitly test-named; the database and role must identify a test, integration, or QA environment. Production/development-like identifiers and empty database names are rejected (including identifiers containing `prod`, `development`, or `dev`). A safe local configuration can use host `localhost`, database `smartclean_test`, and role `smartclean_test`; for a remote test host, use a test-specific hostname such as `smartclean-test-db` and keep the database and role test-named. Tests never fall back to the API's normal `Smartclean` connection string. They apply pending EF Core migrations and clear only `EmailJobs` in the explicitly selected database.

Use a dedicated PostgreSQL test database and a dedicated, restricted test role. Grant that role access only to the test database, with only the schema/table privileges required to apply the test migrations, create test Identity users/roles, and manage `EmailJobs`. It should not be a superuser and should have no access to production or shared application databases. Keep the four values in the local test environment or a secure test-runner secret store; never commit or print the connection string.

## Real Redis

Real Redis tests require `SMARTCLEAN_TEST_REDIS_CONNECTION_STRING`, pointing to a dedicated test Redis instance. The tests use run-specific keys and user IDs; they do not issue `FLUSHDB` or `FLUSHALL`. Do not point this variable at production or a shared Redis database. Real cooldown-recovery tests additionally require the dedicated PostgreSQL configuration above.

## Local SMTP / MailKit

The MailKit integration tests run against a controlled SMTP server bound to loopback. Configure `SMARTCLEAN_TEST_SMTP_CERTIFICATE_PATH` with a currently valid, trusted PKCS#12 certificate that includes its private key and has `localhost` in its subject alternative names; set `SMARTCLEAN_TEST_SMTP_CERTIFICATE_PASSWORD` only if the certificate is password-protected. For Windows/Schannel, the test fixture imports the key into the current user's key store without requesting persistent storage; other platforms use ephemeral key storage. The certificate is disposed with the fixture. The fixture generates test-only SMTP credentials. No external SMTP host is configured or contacted, and no mail is sent to customers or employees. External SMTP testing is not implemented by this suite.

The PostgreSQL-to-SMTP end-to-end tests require the four PostgreSQL settings, `SMARTCLEAN_TEST_REDIS_CONNECTION_STRING`, and `SMARTCLEAN_TEST_SMTP_CERTIFICATE_PATH`. Store secrets only in the local test environment or a secure test-runner secret store.

## Cancellation and cooldown recovery

The enqueue operation's original exception, including its `OperationCanceledException`, is rethrown after best-effort cleanup. A cleanup cancellation/failure is logged by exception type and does not replace that original exception. If rollback cannot be confirmed, the cooldown is retained to avoid deleting a reservation for a possibly persisted job. A primary enqueue cancellation remains observable to its caller.

## Delivery semantics

Email jobs are processed at least once. If SMTP has accepted a message but the worker cannot confirm/persist the terminal job state, a retry after lock recovery may cause another SMTP acceptance. The system does not provide exactly-once delivery. `Sent` means the SMTP server accepted the message; it does not guarantee delivery to the recipient's inbox.

## Confirmation-link migration blocker

The repository contains no Angular/TypeScript frontend project, so the existing confirmation link is intentionally unchanged and still carries its token in query parameters. Before production release, backend and frontend changes must be coordinated: emit/read the token from a URL fragment, remove the fragment immediately from browser history after capture, submit the token to the backend in a request body, and prevent token logging/analytics/referrer leakage. Preserve the existing query-link flow until already-issued links have expired (or support both formats for that transition); do not deploy only one side of the change.

Email processor tests that do not exercise real infrastructure use controlled Redis and SMTP doubles. The suite does not use Docker or Testcontainers.
