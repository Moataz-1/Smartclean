# KI-Marktanalyse – Phase 2 (MI-04, MI-05, MI-15)

Branch: ai-market-intelligence. Keine Zusammenführung in main, keine externe API, keine Rechnung.

- PostgreSQL-Migration: zunächst 12 Tabellen und drei freigabegeschützte Views im Schema marketintelligence. Aus dem geprüften Phase-1-Entwurf abgeleitet; SQL-eigener Modulbereich, keine Änderung des bestehenden EF-Entitätsmodells/Snapshots. Die EF-Migration ist Teil der bestehenden Anwendungsmigrationshistorie; CI prüft zusätzlich die Wiederherstellung aller zwölf mit Testdaten befüllten Tabellen und der drei Views; produktive Backups müssen diese Tabellen mit umfassen.
- Eine explizite stabile UUID pro Unternehmen und Standort; eine neue Record-UUID für jede überprüfte Aktualisierung. Kein automatischer Dubletten-Merge. Gleiche Quellen-/Record-ID mit abweichenden Daten: 409. Mögliche Namens-/Ortsdubletten werden zur manuellen Prüfung abgewiesen. CSV-Vorschau ohne Schreiben, JSON/CSV-Import bis 50 Datensätze, atomare Transaktion.
- Freigaben werden versioniert, keine Google-/Web-Abfragen; bei neuer Version oder Sperre alte Daten sofort ausgeblendet. Quelle, Ablauf, Benutzerkennung und Feldherkunft werden gespeichert. Nur synthetische/überprüfte manuelle Geschäftsdaten, keine privaten Kontaktdaten oder Rohbewertungen. Die Vorschau prüft nur Struktur, nicht Quellenrechte oder Datenbankdubletten. Vollautomatische Retention-/Löschvorgänge für reale Daten folgen vor Produktivaktivierung (MI-16); in Phase 2 ausschließlich fiktive Testdaten verwenden.
- Listen: pro Aufruf zwei SQL-Abfragen für Count und Seite (keine Abfrage je Unternehmen im Anwendungscode), deterministisch regional priorisiert; eigene Standortliste. DB-Evidenz-Views verwerfen abgelaufene/gesperrte neueste Daten ohne Rückfall auf alte Daten.
- KI: `IMarketAnalysisProvider`, festes synthetisches Fixture mit strengem JSON-Vertrag, atomare Tagesquota in Europe/Berlin, Idempotenz und keine automatischen Retries. Nur der lokale synthetische Adapter ist registriert. Externe Gemini-/andere Live-Adapter sind **nicht** aktiviert oder Bestandteil dieses Testschritts; separater Schlüssel, Anbieterfreigabe, Datenrechte und tatsächliches Kostenlimit bleiben vor einer solchen Aktivierung erforderlich. Standardbudget 0; keine externen Aufrufe, keine echten Daten.

## Lokale Swagger-Verifikation (nur Development)
PowerShell, vor API-Start in derselben Shell:

```powershell
$env:MarketIntelligence__AllowSyntheticImport = "true"
$env:MarketIntelligence__SyntheticDailyLimit = "5"
```

Vorhandene lokale Datenbank und API wie gewohnt migrieren/starten; ausschließlich SuperAdmin. In Produktion bleiben die Flags wirkungslos. Keine echten Geschäftsdaten in dieser Phase erfassen.

| API | Zweck |
| --- | --- |
| GET /api/market-intelligence/catalog | Regionen, Branchen, Quellstatus |
| PUT /api/market-intelligence/sources/{sourceCode}/policy | Synthetische Quelle freigeben/entziehen (approved, retentionDays, termsReference, confirmSourceRights) |
| POST /api/market-intelligence/competitors/import | Bestätigte Geschäftsdaten als JSON |
| POST /api/market-intelligence/competitors/csv-preview | CSV-Format prüfen, ohne Speicherung |
| POST /api/market-intelligence/competitors/csv-import | CSV transaktional importieren |
| GET /api/market-intelligence/competitors | Eindeutige Firmen, Filter, Standortanzahl, Herkunft |
| GET /api/market-intelligence/competitors/{id}/sites | Standorte und Quellenbelege |
| PUT /api/market-intelligence/competitors/{id}/active | Statusänderung mit aktueller Revision |
| POST /api/market-intelligence/ai/synthetic-test | Festes synthetisches KI-Testsignal und Quota |

CSV-Kopfzeile: `organizationKey,siteKey,recordKey,name,sectorCode,regionCode,siteLabel,city,website,services,sourceReference`. Alle drei Kennungen sind UUIDs. Kein automatischer Zugriff auf gespeicherte Links. Für reine manuelle Testimporte wäre zusätzlich `MarketIntelligence__AllowManualImport=true` erforderlich; standardmäßig gesperrt.

Tests: Unit, PostgreSQL-Integration (Rechte, Dubletten, mehrere Standorte, Aktualisierung, Ablauf, Parallelität und Quota), bestehende CI-Qualitätsgates, Swagger UI Execute über ausschließlich synthetischen SuperAdmin im isolierten CI. CI-Ergebnis wird erst nach Abschluss als bestanden ausgewiesen.
