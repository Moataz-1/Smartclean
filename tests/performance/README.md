# Task 20: bounded API performance tests

Dedicated GitHub Actions branch only; no production traffic, real credentials or customer data. A fresh loopback PostgreSQL database and Redis instance are seeded per job with 1000 synthetic products, 20 categories, and one customer basket plus migration seed data. Tests run against the Release API in Production configuration using HTTPS with a runner-local trusted certificate.

- Smoke: 5 iterations, 10 health requests.
- Health baseline: 5 VUs × 10 iterations, 100 health requests.
- Catalog/basket baseline: 5 VUs × 5 iterations, 100 measured read requests.
- Load: 10 VUs × 5 iterations, 200 measured read requests.
- Higher load: 20 VUs × 5 iterations, 400 measured read requests.

Each catalog run logs three warm-up rounds separately (including first-use latency) and validates response payloads, counts, zero failed HTTP requests and p95 below 500 ms for each of four read endpoints. Health thresholds are 500 ms liveness and 1000 ms readiness. Setup/warm-up is not in the endpoint latency metrics but remains in the overall error rate (14 extra requests per catalog job). No threshold is relaxed. Catalog waves at 10 and 20 VUs are separated by 32 and 65 seconds respectively to respect the existing 120 requests/minute/IP limiter. No production application code or security policies were changed.

## Verified CI results — 2026-12-23

[Successful GitHub Actions run 51344135712](https://github.com/Moataz-1/Smartclean/actions/runs/51344135712), tested commit 869a2c0b29d2c0156d1cf0cda21af921d85a1d58. Four jobs succeeded (Release build, seed, HTTPS readiness, all k6 thresholds). k6 2.4.0, GitHub-hosted Linux runner. See the run logs and artifacts for full measurements.

| Scenario | HTTP requests (including setup) | Failed requests | Checks passed | Result |
| --- | ---: | ---: | ---: | --- |
| Smoke | 10 | 0 | 10/10 | PASS |
| Health | 100 | 0 | 100/100 | PASS |
| Catalog 5 VUs | 114 | 0 | 100/100 | PASS |
| Catalog 10 VUs | 214 | 0 | 200/200 | PASS |
| Catalog 20 VUs | 414 | 0 | 400/400 | PASS |
| Total | 852 | 0 | 810/810 | PASS |

| Endpoint p95 (ms) | 5 VUs | 10 VUs | 20 VUs | Target |
| --- | ---: | ---: | ---: | --- |
| Products | 38.89 | 56.80 | 82.11 | <500 |
| Search & sort | 8.40 | 20.05 | 44.17 | <500 |
| Categories | 4.45 | 11.45 | 20.01 | <500 |
| Basket | 5.39 | 13.10 | 21.99 | <500 |

Health p95: smoke live 5.24 ms / ready 3.93 ms; 5-VU baseline live 1.95 ms / ready 10.27 ms. In the 20-VU job the first products warm-up request took 130.49 ms; second 6.09 ms; third 4.23 ms. This demonstrates first-use overhead in this isolated environment, but does not prove the cause of the earlier Windows result.

Historical local results supplied by the owner: smoke 10/10 HTTP requests, zero failures; 5-VU health baseline liveness p95 3.16 ms, readiness 136.75 ms; 5-VU catalog Release run categories p95 47.61 ms, products p95 531.85 ms with no HTTP failures (products threshold failed).

The same synthetic customer is shared by the VUs; login and warm-up are outside measured iterations. Basket reads exercise PostgreSQL and Redis. This is a bounded early baseline, not a saturation test, separate-user login benchmark, write-load benchmark, or production capacity claim. Hardware, load pattern, and datasets differ from the earlier Windows run, so a direct speedup claim is not justified. Re-run with realistic datasets, user mix, write workloads and deployment resources before launch. The test scripts intentionally target localhost only.
