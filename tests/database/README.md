# Task 24 — database migrations, backup and recovery

The CI database job runs only against a fresh labelled local test PostgreSQL container. It:
1. Applies the complete migration chain with the existing synthetic seeder.
2. Creates a custom-format pg_dump backup, restores it into a new database (never overwrites another database), and compares row counts plus deterministic fingerprints of 13 relevant tables.
3. Verifies the restored single-role unique index and restrictive category foreign key.
4. Uses EF Core to verify no pending migrations and idempotent migration execution on the restored database.
5. Applies the penultimate migration to another fresh database, creates a synthetic category/product and checks that upgrading to the latest migration preserves those records.
6. Starts the Release API against the restored database and confirms ready, customer login and catalog read.

The archive is deleted and is never published as an artifact. CI prints only pass/fail and table names. No real data, real backup, credentials, or destructive production command is involved. Redis and files are separate recovery concerns (Tasks 25–26).

Before launch: schedule encrypted off-host backups using the hosting provider, choose retention/RPO/RTO, restrict access, and perform a timed restore drill with appropriate production-like volume. This test proves the procedure on synthetic data, not those operating guarantees.
