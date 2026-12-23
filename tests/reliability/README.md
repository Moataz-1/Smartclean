# Task 25 — Redis and background worker reliability

- Three real Redis integration tests cover 30-day basket TTL, refresh, expiration, isolation across customers and repository instances, and idempotent deletion.
- The CI reliability job runs a standalone test Redis with AOF enabled and appendfsync always (in CI only), updates a real authenticated basket, restarts that Redis container and verifies that the same API process reconnects and reads the saved quantity and server price.
- Before the API starts, persist one pending email job and one expired claim in the dedicated PostgreSQL database. The actual hosted worker must process both, using only nonexistent synthetic recipients so no mail is sent, and clear payloads and locks with correct attempts.
- The full .NET integration suite also exercises existing SMTP failures/retries, exhausted retries, concurrent claims, cooldown locking and lease safety; those tests run using local disposable services.

No production Redis settings or business code changes. AOF is explicitly test configuration, not a guarantee of persistence on the current Memurai installation or future hosting. Choose production Redis persistence, backup and recovery policy before launch; email delivery is at-least-once, not asserted exactly-once.
