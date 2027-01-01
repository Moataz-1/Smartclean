# Smartclean – KI-Marktanalyse | Phase 1 (MI-01–MI-03)

Stand: 01.01.2027. Status: Fachkonzept und ausführbarer PostgreSQL-Entwurf.
Keine Produktivmigration, keine Aktivierung externer Dienste, keine echten Kundeninformationen.
Branch `ai-market-intelligence`, unabhängig vom noch nicht zusammengeführten E-Mail-Assistenten.

## MI-01 – Abgenommene Anforderungen

Ziel: dem SuperAdmin bei der Priorisierung der Kundenakquise und bei der Positionierung von Smartclean helfen. Die Anwendung soll überprüfbare Hinweise liefern, keine Vertragsabschlüsse versprechen.

| Priorität | Region |
| --- | --- |
| 1 | Gifhorn einschließlich umliegender Orte |
| 2 | Wolfsburg |
| 3 | Braunschweig |
| 4 | Hannover |

Die Reihenfolge ist später in der Administration änderbar. Zunächst 100 **eindeutige, geprüfte potenzielle Unternehmen**, mit Vorrang für Gifhorn; mehrere Standorte eines Unternehmens zählen nicht als mehrere Unternehmen. Das ist ein Ziel, kein Zwang zur Aufnahme ungeprüfter Treffer. Zielgruppen: Büros, Arztpraxen (nur öffentlich zugängliche gewerbliche Informationen, keine Patientendaten), Kanzleien, Versicherungsbüros, Autohäuser, KMU, Hausverwaltungen. Restaurants, Hotels und für die Startkapazität ungeeignete Großaufträge ausschließen. Hannover bleibt im Suchgebiet, nicht die erste Vertriebspriorität.

### Funktionen und Akzeptanzkriterien

| ID | Fachfunktion | Testbare Akzeptanz |
| --- | --- | --- |
| MI-01 | Einstellungen | Vier Regionen in genehmigter Reihenfolge; Branchen und Regionen konfigurierbar; Ziel 100 eindeutige Unternehmen |
| MI-02 | Quellen | Nur freigegebene Quellen und Nutzungszwecke, Herkunft/Prüfdatum dokumentiert; keine kostenpflichtige Schnittstelle ohne ausdrückliche Freigabe |
| MI-03 | Datenmodell | Schema marketintelligence, referenzielle Integrität, Indizes, testbare Grenzen, separater Entwurf ohne App-Migration |
| MI-04 | Wettbewerber | Ein Unternehmen mit mehreren Standorten; Leistungen und verifizierte Hinweise, keine Verdoppelung von Identitäten |
| MI-05 | Erfassung | Quellenbezogene Idempotenz, Aktualisierung, Nachweis der Herkunft, keine Sammlung gesperrter Daten |
| MI-06 | Bewertungen | Nur zulässige Bewertungsdaten; schriftliche negative Signale unter 5 Sternen nach Kategorien; keine Autorenprofile; keine Repräsentativität behaupten |
| MI-07 | Marktanalyse | Beobachtung ≠ bestätigte Tatsache ≠ Empfehlung; Quellen, Zeitfenster und Stichprobengröße sichtbar |
| MI-08 | Kundensuche | Geschäftliche Kontaktinformationen aus zulässigen Quellen, überprüfte Branche und Region; kein Rückschluss auf anonyme Bewertende |
| MI-09 | Priorisierung | 0–100 Punkte, versionierte erklärbare Einzelwerte, keine Abschlusswahrscheinlichkeit |
| MI-10 | Akquise | Statushistorie, manuelle Kontaktentscheidung, Widerspruch/Sperre, keine automatischen Nachrichten oder Anrufe |
| MI-11 | Angebote | Nur rechtmäßig erhaltene und zur Analyse geeignete Unterlagen; Netto/Brutto, Währung, Preisbasis, Fläche, Intervall und Vertragsdauer unterscheiden; unbekannte Werte bleiben unbekannt |
| MI-12 | Empfehlungen | Begründung und verifizierte Nachweise; keine erfundenen Unternehmen, Preise oder Behauptungen |
| MI-13 | Berichte | Kalenderwoche und Kalendermonat, regionale Filter, neue Firmen, Chancen, beobachtete Probleme, Datenstand; aus den geprüften Daten reproduzierbar |
| MI-14 | Automatisierung | Wöchentlich konfigurierbare Erfassung, Wiederanlauf/Idempotenz, Begrenzung, keine Übermittlung an nicht freigegebene Anbieter |
| MI-15 | KI | Anbieterabstraktion, strukturiertes JSON, Kosten-/Request-Limit; Entwicklung nur mit synthetischen Daten; kein Schlüssel im Repository |
| MI-16 | Schutz | SuperAdmin, granulare Quellenrechte, dokumentierte Löschung, sichere Dateiverarbeitung und sichere externe Verbindungen |
| MI-17 | API | Deutschsprachige Swagger-Beschreibungen, DTOs intern englisch; keine personenbezogenen Daten oder Provider-Schlüssel in Antworten/Logs |
| MI-18 | Qualität | Unit/Integration/Regression, Query-Anzahl unabhängig von Listengröße, Pagination, Parallelitäts- und Quota-Tests |
| MI-19 | Review | Keine Produktionsaktivierung/kein Merge ohne Freigabe, überprüfte Anbieter und Datenschutzeinstellungen |

MI-15 wird wie vereinbart bereits in Phase 2 (nach MI-04/05, vor MI-06) implementiert. MI-16 und Tests laufen querschnittlich; Phase 6 ist die Abschlussprüfung.

### Vertriebsregeln

Status: Neu gefunden → Geprüft → Kontakt geplant → Kontaktiert → Angebot erstellt → In Verhandlung → Gewonnen/Verloren. Rücksprünge/Korrekturen müssen als neue Ereignisse protokolliert werden; gesperrte Kontakte werden nicht zur Ansprache empfohlen. Mehrere Standorte bleiben einer Unternehmensidentität zugeordnet. Ein späterer Vertrag in CleanCheck wird nur durch einen ausdrücklichen, autorisierten Geschäftsvorgang angelegt; keine automatische Übernahme von Leads in die Identity-/Kundentabellen.

Vorgeschlagene und fachlich bestätigte Scoring-Aufteilung aus der Planung: Branchenpassung 25, geografische Priorität 20, belegter Reinigungsbedarf 25, Kapazitätspassung 15, Aktualität/Verlässlichkeit 15. 80–100 hoch, 60–79 mittel, 0–59 niedrig. Fehlende Evidenz erhält keine erfundenen Punkte; unbekannte Kriterien müssen begründet werden. Keine persönliche Profilbildung, kein individuelles Verbraucher-Scoring. Nur betriebliches Interesse, nicht Eigenschaften einzelner Menschen. Ein hoher Score ist kein Nachweis eines bestehenden Bedarfs und keine Einwilligung zur Werbung.

Bewertungskategorien: Reinigungsqualität, Pünktlichkeit, Erreichbarkeit, Kommunikation, Zuverlässigkeit, Preis, Personalwechsel. Nur bei zulässigen Daten und mit nachvollziehbarem Nachweis. Öffentliche Bewertungen sind keine bestätigten Tatsachen; die Identität eines anonymen Rezensenten wird nicht recherchiert, keine Kontaktaufnahme aufgrund einer vermuteten Identität.

### Abgrenzung

Auftragssuche (Ausschreibungs-/Vergabeplattformen) und Preisberechnung bleiben eigene spätere Agents. Market Intelligence erfasst nur relevante Vergleichsdaten und qualifizierte Unternehmenshinweise. Keine automatische E-Mail-Versendung, keine autonomen KI-Aktionen, keine rechtlichen Zusagen, keine automatische Vertragsanlage. Tests nutzen ausschließlich erfundene Daten.

## MI-02 – Datenquellen

Verbindliche vorläufige Auswahl und Sperren siehe [sources.md](sources.md). Das Design ist nicht abhängig von Google oder einem bestimmten KI-Anbieter.

## MI-03 – Datenmodell

Der ausführbare Entwurf liegt unter [schema.sql](../../tests/marketintelligence/schema.sql). Er läuft absichtlich **nur** in einer Datenbank namens `smartclean_market_design_test`. Kein EF-Migrationsskript und kein Bestandteil der AppDbContext-Migrationen. In Phase 2 werden die zunächst benötigten Entitäten und Migrationen schrittweise aus dem geprüften Design abgeleitet. Technische Entscheidungen zu späteren Funktionen sind Entwürfe, keine aktive Produktionsfunktion.

```mermaid
erDiagram
    REGIONS ||--o{ ORGANIZATION_SITES : located_in
    SECTORS ||--o{ ORGANIZATIONS : classifies
    ORGANIZATIONS ||--o{ ORGANIZATION_SITES : has
    ORGANIZATIONS ||--o| COMPETITORS : competes
    ORGANIZATIONS ||--o{ EVIDENCE : relates_to
    ORGANIZATION_SITES ||--o{ LEADS : prospect
    SOURCES ||--o{ SOURCE_POLICIES : governs
    SOURCE_POLICIES ||--o{ EVIDENCE : licenses
    SOURCES ||--o{ SOURCE_IDENTITIES : identifies
    ORGANIZATIONS ||--o{ SOURCE_IDENTITIES : maps
    EVIDENCE ||--o{ FIELD_EVIDENCE : provenance
    EVIDENCE ||--o| REVIEW_SIGNALS : supports
    REVIEW_SIGNALS ||--o{ REVIEW_ISSUES : classifies
    ISSUE_CATEGORIES ||--o{ REVIEW_ISSUES : category
    EVIDENCE ||--o| OFFER_OBSERVATIONS : supports
    LEADS ||--o{ LEAD_EVENTS : records
    LEADS ||--o{ LEAD_SCORES : evaluates
    LEAD_SCORES ||--o{ SCORE_EVIDENCE : substantiated
    EVIDENCE ||--o{ SCORE_EVIDENCE : proof
    SOURCES ||--o{ COLLECTION_RUNS : collects
    REGIONS ||--o{ COLLECTION_RUNS : scopes
    AI_DAILY_QUOTAS ||--o{ AI_RUNS : limits
    AI_RUNS ||--o{ FINDINGS : produces
    FINDINGS ||--o{ FINDING_EVIDENCE : supported_by
    EVIDENCE ||--o{ FINDING_EVIDENCE : proof
    REPORTS ||--o{ REPORT_FINDINGS : contains
    FINDINGS ||--o{ REPORT_FINDINGS : contributes
```

| Tabelle | Zweck | Schlüsselregeln |
| --- | --- | --- |
| regions / sectors | Suchgebiete, Branchen | stabile Codes; Rang eindeutig, änderbar in Transaktion |
| organizations / organization_sites | Firma und Betriebsstandorte | keine Eindeutigkeit nur auf Namen/Website; Standorte gehören genau einer Firma; Suchindex für Dubletten-Kandidaten |
| competitors | Markierung als Wettbewerber | 1:0..1 je Unternehmen; getrennt von Lead |
| sources / source_policies | Quellregister, versionierte Rechte | deaktiviert als Standard; gesperrte Speicherrechte technisch abgelehnt; weitere Rechte/Fristen im Zugriffs- und Importdienst prüfen |
| source_identities | erlaubte stabile externe Unternehmens-ID | unique (source, external_key); keine Roh-IDs, wenn Quelle ihre Speicherung nicht erlaubt |
| evidence / field_evidence | überprüfbarer Nachweis und feldbezogene Herkunft | Ablaufdatum, Status, Quelle, Abrufzeit; keine Schlüssel, anonymen Autoren, kompletten HTML-Seiten oder unberechtigten Review-Kopien |
| review_signals / issue_categories / review_issues | erlaubtes negatives Signal, Kategorien | 1–4 Sterne; mehrfach klassifizierbar, keine doppelte Kategorie pro Signal |
| offer_observations | strukturierte Vergleichsangebote | Preis, Währung, Steuer-/Preisbasis, Intervall, Fläche, Laufzeit; unbekannt nullable |
| leads / lead_events | Akquise und Statushistorie | ein Lead je Standort; Kontaktblockade; optimistic concurrency über Revision |
| lead_scores / score_evidence | versionierter Score und Nachweis | komponentengeprüft, Summe generiert; nur Nachweise derselben Firma für dessen Score |
| collection_runs | geplante Erfassungsversuche | idempotente (Quelle, Region, Zeitfenster)-Identität; Wiederaufnahme mit begrenzten Versuchen |
| ai_daily_quotas / ai_runs | Request-/Budgetreservierung und Aufrufmetadaten | atomare Reservierung in Transaktion; kein Raw Prompt/Output, keine automatischen Wiederholungen nach unklarer Abrechnung |
| findings / finding_evidence | Marktbeobachtung und Empfehlung | Evidenzverknüpfung, Stichprobe, Reviewstatus; keine Veröffentlichung ohne zulässigen Nachweis |
| reports / report_findings | Wochen-/Monatsbericht und Befunde | eindeutiges Perioden-/Regionspaar; UTC-Timestamps, Ortszeit Europe/Berlin für Kalendergrenzen |

### Integritäts-, Datenschutz- und Performance-Regeln

- UTC für Ereigniszeit; Periodengrenzen als DATE (Europe/Berlin). Beträge als NUMERIC, keine Fließkommazahlen; fehlender Preis bleibt NULL. Zeitintervall [Start, Ende).
- Jede externe Aussage hat Herkunft auf Feldebene oder beleggebundene Beobachtung. Normalisierte Firmennamen und Orte dienen Kandidatensuche, nicht blindem Merge. Verifizierte externe IDs nur bei erlaubter Speicherung. Deduplizierung, Firmenzusammenführung und Statusübergänge transaktional, manuell überprüfbar; keine Dubletten allein nach Domain entfernen.
- Quellpolicy-Versionen unveränderlich nach Freigabe; neue Version bei Rechteänderung. Kein Live-Import aus deaktivierten Quellen. Der SQL-Entwurf prüft Speicherrecht über zusammengesetzten Fremdschlüssel; Quellaktivierung, Ablauf, Zwecke, weitere Freigaben, Host-Allowlist, Nutzungsbedingungen und Aufbewahrungsobergrenzen werden **zusätzlich** im späteren Import-/Lese-/KI-Dienst geprüft. Ohne aktuelle positive Freigabe kein Zugriff.
- Für Rohinhalte standardmäßig keine Speicherung. Unterlagen nur nach Prüfung, Sandbox/Größenlimit/privatem Speicher; nur erforderliche strukturierte Werte im Modell. Keine Autorenprofile, privaten Telefonnummern, persönlichen Mailadressen, Patientendaten oder Zugriff hinter Login ohne Erlaubnis. Geschäftskontakte von Einzelunternehmern können personenbezogen sein; nicht pauschal als unkritisch behandeln.
- Bei Ablauf, Rechteentzug oder Löschanfrage Quelle/Beleg unverfügbar machen; zugehörige Scorings/Befunde/Berichte invalidieren und ggf. neu berechnen. Abgeleitete Daten nur behalten, wenn die konkrete Quelle dies erlaubt; kein Cache als Umgehung. Im Entwurf verhindern RESTRICT-Referenzen unbemerkten Verlust wichtiger Nachweise und erzwingen geplante Invalidierung/Löschung in einer Transaktion. Lösch- und Retention-Jobs vor realer Nutzung implementieren und testen. Kontaktwiderspruch mit minimaler Sperrinformation getrennt von Marketingdaten berücksichtigen; Löschfrist/rechtliche Grundlage vor Inbetriebnahme definieren.
- Listen mit Projektion, AsNoTracking, deterministischer Sortierung und maximal 50 Zeilen/Seite; keine Include-Kaskade über mehrere Collections. Aggregationen in SQL, Batch-Joins statt N+1, tiefe Listen per Keyset (Datum/ID oder sortierter Score/ID). Indizes passend zu Firmen-/Regionsstatus, Ereignissen, Nachweisen, Reportperiode und Jobzustand.
- Redis später nur für erlaubte temporäre DTOs/Keys; keine Rohbewertungen, personenbezogenen Kontaktdaten oder KI-Schlüssel. PostgreSQL ist Quelle der Wahrheit; nach Änderungen invalidieren. Keine Replikation/Sharding/Microservices für das Startvolumen erforderlich.
- Background Jobs: feste Region-/Quellen-/Fenster-ID, transaktionale Claims mit Lease und Skip-Locked oder Concurrency-Token; API-Timeout, Rate Limit, begrenzte Retry-Strategie, UTC, Scheduler-Wiederanlauf. Kein unbeschränkter Crawl. Pro Job nur kleine paginierte Batches.
- KI: nur geprüfte und für Drittanbieter-Analyse erlaubte Daten, freigegebene Textfelder, kein HTML/Tool-Aufrufe; Inhalt als untrusted input. Prompt- und Modellversion, begrenztes JSON, Belege und erlaubte Kategorie prüfen. Gemini kostenlos nur synthetische Entwicklung; echter Produktionsanbieter erst nach Datenschutz-/Kostenfreigabe. Quota atomar vor Request reservieren, kein stilles Fallback; standardmäßig kein reales Budget.
- Alle Endpoints, Trigger und Dateien später nur unter autorisiertem SuperAdmin; idempotente Writes, Optimistic Concurrency, no-store für sensible Antworten, anonymisierte Telemetrie. Änderungen an Geschäftsdaten durch genuine lokale Akteure dokumentieren. Keine Koppelung an ungemergte E-Mail-Agent-Dateien.
- Scoring muss bei abgelaufenen/entzogenen Belegen neu validiert werden; für Empfehlung/Publikation mindestens ein gültiger Nachweis. Diese Mehrtabellenregeln (und Statusübergänge) werden in Phase 2+ als Transaktionslogik/Integrationstests umgesetzt, nicht durch den Entwurf als fertig behauptet.

## Prüfplan / Definition of Done

1. SQL-Entwurf in separater leeren PostgreSQL-16-Testdatenbank ausführen. Ablehnung in falsch benannter Datenbank.
2. Synthetische Daten für Region, Unternehmen, Quellpolitik, Nachweis, Standort, Lead, Score, Angebot, Job und Report erzeugen; Positiv-/Negativtests für FK, Dubletten, Grenzwerte, Cross-Company-Isolation, Quellrechte und Zeitfenster.
3. Konfiguration/Workflow statisch prüfen; bestehende App-Regressionsprüfungen auf Draft-PR auslösen. Keine produktive DB, echte externe Anfrage oder Abrechnung.
4. Phase-2-Umsetzung erst nach Rückmeldung; vor Produktion insbesondere Freigabe tatsächlich nutzbarer automatischer Quellen und Live-Provider/Datenschutzprüfung.

Noch offene externe Abhängigkeit: keine automatisch abrufbare Quelle mit umfassenden, speicher- und KI-auswertbaren fremden Google-Rezensionen freigegeben. Die erste funktionsfähige Stufe basiert auf erlaubtem Import und synthetischen Fixtures, nicht auf einem Google-Scraper. Echtbetrieb benötigt die in sources.md beschriebenen Freigaben. Produktivrechte für einzelne Quellen, Aufbewahrungsdauer und konkretes Budget bewusst nicht ohne Betreiberfreigabe festgelegt.

Erste Designprüfung auf Commit `94f09fe`: PostgreSQL 16, 51 synthetische Schema-Assertions und zusätzlicher Wrong-Database-Guard erfolgreich. Die erneute Prüfung mit Aktivierung der bestehenden allgemeinen CI für den neuen Branch bleibt erforderlich. Die reguläre Backend-CI stammt unverändert aus `main` (nur Branch-Filter hinzugefügt); keine Übernahme aus dem separaten E-Mail-PR.
