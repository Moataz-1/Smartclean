# Auftrag Finder — independently deployable backend foundation

Draft module, based on main, without other AI modules. No production activation and no external network requests. This is a deterministic synthetic adapter and synthetic analysis harness, **not a live tender finder nor an LLM integration**.

## Scope

- 14 PostgreSQL tables, 3 views under `auftragfinder`; separate SQL-owned migration, unchanged EF entity model.
- 21 German-documented API operations at `/api/auftrag-finder`, JWT SuperAdmin only, existing CSRF protection.
- Candidate platforms: RIB, DTVP, TED, Deutsche eVergabe, Subreport, B_I Medien, evergabe.de, MyHammer, Kleinanzeigen, Cleanerportal and manually verified entries. These are candidates, not verified or connected providers. Each needs source-specific rights, access, retention, cost and permitted fields reviewed separately. Only wholly synthetic records accepted in this version.
- Priority Gifhorn, Wolfsburg, Braunschweig, Hannover; office and SME cleaning; excludes restaurants, hotels and oversized contracts. CPV filter configurable in future. Default maximum duration 6 months (configurable 1–36); minimum deadline 7 days; weekly capacity **unset** until user defines it. Missing data -> review, never assumed.
- Score v1: region 30/25/20/10, service 25, duration 20, capacity 15, deadline 10; deterministic fit score, not a probability.
- Pricing: retain optional explicitly supplied published budget with currency, tax and basis; no conversion, profitability, estimate or bid calculation. `profitability=not_calculated`. Separate Pricing Agent requires agreed cost and margin rules.
- Idempotent import with transaction and duplicate detection, manual qualification, revision checks, contact block, evidence-backed history, pagination and summary. Draft creation only for eligible shortlisted opportunities; approval never sends an email or submits a bid. No contact information is harvested.
- In-app API alerts; no external message delivery. Daily synthetic schedule defaults off at 09:00 Europe/Berlin; one completed run per day, database locks. Invalid/revoked/expired evidence hidden with no fallback; retention cascades to associated records.
- Synthetic AI limit defaults 0; explicit local limit 1–1000; strict fixed template and evidence checks. Reservations are transactional for this free synthetic adapter only; real provider cost accounting and failure recovery require separate design.

## Local activation / verification

Development ONLY, `AuftragFinder__AllowSynthetic=true`, optionally `AuftragFinder__SyntheticDailyAiLimit=1`. Production is always disabled. Approve synthetic source through policy endpoint, set capacity after agreed, then import fixtures or enable schedule. No API credentials, no external endpoints, no deployment.

The CI quality scenario runs rule and database integration tests. Swagger regression extends actual UI execution with synthetic isolated users. No data from actual customers or tender platforms is used.

## Next stages (approval required)

1. Decide allowed sources, official data access and budgets individually. Implement and verify one source adapter at a time; no credential sharing or unauthorized scraping.
2. Agree Pricing Agent computation (work hours, wages, contribution costs, supplies, overhead, travel, tax, margin, reserve); keep pricing separate and deterministic.
3. Choose and test live analysis provider with bounded costs, validated facts and explicit human approval. Test actual source contracts and delivery before production.
