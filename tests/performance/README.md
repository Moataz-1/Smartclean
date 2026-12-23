# Task 20: bounded API performance tests

Dedicated GitHub Actions branch only; no production traffic, real credentials or customer data. A fresh loopback PostgreSQL database and Redis instance are seeded with 1000 synthetic products, 20 categories, and one customer basket plus migration seed data. Tests run against the Release API using HTTPS.

- Smoke: 5 iterations, 10 health requests.
- Catalog/basket baseline: 5 VUs × 10 iterations, 200 measured read requests.
- Load: 10 VUs × 10 iterations, 400 measured read requests.
- Higher load: 20 VUs × 10 iterations, 800 measured read requests.

Each catalog run logs three warm-up rounds separately (including first-use latency) and validates response payloads, counts, zero failed HTTP requests and p95 below 500 ms for each of four read endpoints. Health thresholds are 500 ms liveness and 1000 ms readiness. Setup/warm-up is not in the endpoint latency metrics but remains in the overall error rate. No threshold is relaxed to cover a failed measurement.

The same synthetic customer is shared by the VUs; login and warm-up are outside measured iterations. Basket reads exercise PostgreSQL and Redis. This is a bounded early baseline, not a saturation test, separate-user login benchmark, write-load benchmark, or production capacity claim. Re-run with realistic datasets, user mix, write workloads and deployment resources before launch. The test scripts intentionally target localhost only.

Historical local results supplied by the owner: smoke 10/10 HTTP requests, zero failures; 5-VU health baseline liveness p95 3.16 ms, readiness p95 136.75 ms; 5-VU catalog Release run categories p95 47.61 ms, products p95 531.85 ms with no HTTP failures (products threshold failed). These are not CI results.
