# Marktanalyse – verbleibende Backend-Funktionen (MI-06 bis MI-19)

Stand: 01.01.2027, Draft-Branch ai-market-intelligence. Umsetzung für **synthetische, freigegebene Entwicklungsdaten**. Keine Live-Provider, keine externen Abrufe, keine Kosten, keine Produktionsaktivierung, kein Merge ohne Freigabe. Die Bewertung dieser Umsetzung erfolgt erst anhand der CI-Ergebnisse.

| Aufgabe | Umsetzung / Abgrenzung |
| --- | --- |
| MI-06 | Strukturierte synthetische schriftliche Negativsignale (1–4 Sterne, sieben Kategorien), mit Belegkennung und Ablauf; keine Rohbewertungen oder Autorenprofile. |
| MI-07 | Deterministische regionale Marktanalyse: Zeitraum Europe/Berlin, Stichprobengröße, Anzahl Wettbewerber, Kategoriehäufigkeit und bis zu 50 Belegkennungen pro Kategorie. Mehrfachkategorien sind zulässig; keine Repräsentativitätsbehauptung. |
| MI-08 | Geprüfter synthetischer JSON-Import von Akquise-Kandidaten separat von Wettbewerbern. Eindeutige Firma, mehrere Standorte; Branchenfilter; Firmen-Webseite und optionale fiktive Geschäftskontaktdaten (explizite Freigabe und Beleg). Ziel 100 eindeutige Firmen, keine erfundenen Ergebnisse im Echtbetrieb. |
| MI-09 | Score v1: Branche 25, Region 20/15/10/5, belegter Bedarf 25, Kapazität 15, Aktualität 15/10/5. Unbekannter Bedarf/Kapazität = 0. Ausgabe der Einzelwerte und aktuellen Belege; kein Abschlusswahrscheinlichkeitswert. Ungültige neue Einstufung führt nicht zum Rückgriff auf vorherige Einstufung. |
| MI-10 | Revisionsgeschützte Statusänderung und unveränderliche Ereignishistorie. Kontaktsperre dauerhaft und kein automatischer Kontakt. Kontaktfreigabe nach Widerspruch ist kein Bestandteil dieser Testversion. |
| MI-11 | Strukturierte fiktive Angebote, Preisbasis, Währung, Netto-/Bruttopreis, Intervall, Fläche, Laufzeit; unbekannt bleibt null. Nur vergleichbare Gruppen im Bericht, keine automatische Umrechnung oder PDF-Extraktion. |
| MI-12 | Regelbasierte, beleggebundene Empfehlungen je beobachteter Kategorie; keine KI-Halluzination, kein automatisches Akquise-Handeln. |
| MI-13 | Wochen- und Monatsbericht mit überprüfbaren Daten, eindeutigen Leads, aktuellen offenen Chancen und Preisgruppen (max. 100 Gruppen). Bericht wird aus aktuell gültigen Daten und gewähltem Zeitraum reproduzierbar berechnet; bei Widerruf ändern sich Ergebnisse. Kein dauerhaftes Archiv abgelaufener Ableitungen. |
| MI-14 | Konfigurierbarer lokaler Wochenplan, Europe/Berlin, ein Lauf pro Kalenderwoche, Wiederanlauf nach Fehlern; überprüft Aufbewahrung, erfasst vier stabile fiktive Kandidaten bei ausdrücklicher synthetischer Ableitungsfreigabe und erstellt den lokalen Bericht. **Automatischer externer Quellenabruf bleibt gesperrt**, kein Ersatz-Scraper. |
| MI-15 | Vorhandener synthetischer KI-Adapter mit atomarer Tagesquota und strengem JSON bleibt bestehen. Empfehlungen der Folgemodule sind deterministische C#-/SQL-Logik. Live-KI ist nicht aktiviert; erlaubte Quelle, Anbieter, Kostenobergrenze und Datenschutz sind separate Freigaben. |
| MI-16 | SuperAdmin, Development-only, positive Quellen- und Ableitungsfreigabe, revisionsgeschützte Operationen, keine ungeprüften Links/Uploads. Transaktionale Löschung nicht mehr zulässiger synthetischer Nachweise und verwaister Datensätze, keine alte Beleg-Wiederbelebung. Für echte Daten bleiben Löschpflichten bzw. gesetzlich zulässige Sperrlisten und Quellenrechte vor Produktionsaktivierung zu prüfen. |
| MI-17 | Deutsche Swagger-Beschreibungen, englische API/DTOs, keine Produktiv- oder Provider-Schlüssel. |
| MI-18 | Zusätzliche Unit-, PostgreSQL-Integrations- und Swagger-UI-Tests; Backups/Restore umfassen alle 19 befüllten Tabellen und 4 Views. Regression-Gate bleibt bestehen. |
| MI-19 | Draft-PR bleibt getrennt; technische Prüfung und CI erforderlich. Live-Quellen, vollständige externe Automatisierung, Produktivbereitschaft und Merge bleiben ausdrücklich offen. |

## Entwicklung

Bestehende Phase-2-Umgebung verwenden und Datenbank migrieren. Erweiterten Workflow nur mit `MarketIntelligence__AllowSyntheticImport=true` testen. Quellenfreigabe: `allowDerivedAnalysis=true` zusätzlich zum bestätigten Nutzungsrecht. Ein neuer Freigabestand macht frühere Belege unsichtbar; neue geprüfte Datensatzkennungen verwenden. Für den optionalen Hintergrundworker zusätzlich `MarketIntelligence__EnableWeeklyWorker=true` und einen aktivierten Datenbank-Wochenplan einstellen. Standardmäßig ist beides aus. Quellenrechte werden nicht durch Konfiguration ersetzt.

## Neue API-Routen

Alle unter `/api/market-intelligence`, ausschließlich SuperAdmin.

| Methode und Pfad | Zweck |
| --- | --- |
| POST /reviews | Strukturierte kategorisierte Bewertung mit Beleg |
| GET /reviews | Paginierte Belege, regionaler Filter |
| GET /analysis | from, toExclusive, regionCode; Beobachtungen und Vorschläge |
| POST /leads/import | Separate synthetische Lead-Erfassung (bekanntes Import-DTO) |
| GET /leads | Region/Seite; eindeutige Firmen, Standort-Leads und Score |
| POST /leads/{leadId}/assessments | Bedarf, Kapazität und bestätigte fiktive Kontakte belegen |
| PUT /leads/{leadId}/status | Revision, Status und Kontaktsperre |
| GET /leads/{leadId}/history | Ereignisse, paginiert |
| POST /offers | Strukturierte Angebote (keine Rohdateien) |
| GET /offers | Paginierte Angebotsbelege |
| GET /reports | period=week/month, start (Montag/Monatserster), regionCode |
| POST /retention | Nicht mehr zulässige synthetische Daten löschen |
| GET /schedule | Wochenplan lesen |
| PUT /schedule | Wochenplan festlegen (0 Sonntag, 1 Montag …) |
| POST /schedule/run | Fällige lokale Prüfung idempotent durchführen |

Alle Zeitfenster sind Ende-exklusiv. Die Tabelle `collection_runs` enthält nur den erfolgreichen lokalen Wochenlauf; kein gespeicherter Rohinhalt und kein externer Request. Preise werden nur bei gleicher Leistung, Währung, Steuer- und Preisbasis, Intervall, Fläche und Vertragsdauer gruppiert. Abgelaufene/gesperrte Daten erscheinen weder in Analyse noch Score oder Bericht. Neue Bewertung/Angebot ersetzt nicht den aktuellen Unternehmensnachweis.

## Verbleibende Inbetriebnahme-Freigaben

- Geeigneter lizenzierter Anbieter oder nachweislich zulässige eigene Datenquellen für echte Marktbelege, keine Google-Places-Scraping-Umgehung.
- Reale KI mit zulässiger Quellen-/Anbietervereinbarung, Datenschutz und vertraglichem Kostenlimit.
- Produktiv-Retention, Sperrlisten und Rechtmäßigkeit von Kontaktaufnahme bei echten Geschäftsdaten sowie manuelle Abnahme, reale Daten separat testen.
- Angular-UI und Integrationsprüfung mit Email Agent; gemeinsamer Merge erst nach Betreiberfreigabe.
