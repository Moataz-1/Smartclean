# MI-02 – Datenquellen und Schnittstellenentscheidung

Stand und offizielle Dokumentation geprüft: 01.01.2027. Kein externer Schlüssel, kein Live-Abruf, keine Abrechnung. Die Matrix ist eine technische Freigabepolitik, keine juristische Einzelfallprüfung.

| Quelle | Geplante Nutzung | Freigabestatus / Kosten |
| --- | --- | --- |
| Synthetische Datensätze | Entwicklung/CI, fiktive Unternehmen, Angebote und Beschwerden | freigegeben nur für Test; 0 EUR |
| Manuell erfasste eigene Unternehmensrecherche / eigene CSV | vom Betreiber geprüfte, zulässig speicherbare Geschäftsfakten mit Quellenbeleg | V1-Import vorgesehen, reale Datensätze nur nach Einzelfreigabe; keine externe API-Gebühr |
| Rechtmäßig erhaltene Angebote (PDF/CSV/manuell) | Vergleich von Leistungen, Netto-/Bruttopreisen und Laufzeiten, vertrauliche Daten redigieren | V1 vorgesehen; keine Weitergabe ohne Prüfung von Vertraulichkeit/Rechten |
| Offizielle Unternehmenswebseiten | öffentlich bereitgestellte Geschäftsfakten, keine privaten Kontaktdaten; manuell/erlaubte Schnittstelle | automatischer Abruf gesperrt, bis Nutzungsrecht, Robots/Rate Limit und erlaubte Felder pro Quelle dokumentiert |
| Lizenzierter Geschäfts-/Bewertungsdatenanbieter oder erlaubter Open-Data-Feed | mögliche wiederkehrende Erfassung, Insights und Bewertungen | **Kandidat**, keine Auswahl oder Aktivierung; schriftlich erlaubte Speicherung, Ableitungen und KI-Auswertung, vertragliche Kostenobergrenze |
| OpenStreetMap-Regionalextract | möglicher ergänzender Standort-/Branchenkandidat, keine Rezensionen; Verifikation an autorisierter Quelle | **Kandidat**; ODbL/Attribution und Datenbank-Trennung vor Freigabe prüfen, kein systematischer Abruf von öffentlichem Nominatim |
| Google Places API / Maps Rezensionen | mögliche Anzeige bei vertraglich zulässigem Anwendungsfall | **gesperrt für Bulk-Import, Speicherung und geplante Markt-KI-Auswertung**, bis geeignete Rechte ausdrücklich geklärt; keine Billing-Aktivierung |
| Vergabeplattformen | nur erlaubte Quellenverweise; umfassende Suche später im Auftrag Finder | nicht Teil der ersten Implementierung |

## Warum keine Google-Rezensionssammlung?

Die Places API liefert laut offizieller Referenz maximal fünf, nach Relevanz ausgewählte Rezensionen pro Ort; keine vollständige oder repräsentative Stichprobe negativer Bewertungen. Für EWR-Abrechnung gelten gesonderte Maps-Platform-Bedingungen und zulässige Nutzungszwecke; Google schränkt insbesondere Bulk-Download, Speicherung und aus Maps-Inhalten erzeugte Inhalte ein. Die vorgesehene dauerhaft gespeicherte Wettbewerbsanalyse mit KI ist **nicht als freigegeben nachgewiesen**. Daher werden weder API noch Scraping, Browser-Automation, öffentliche Rezensionstexte von Hand als Umgehung, inoffizielle Endpoints oder wechselnde Konten eingesetzt. Auch die Ablage bloßer Zusammenfassungen ersetzt kein Nutzungsrecht. Eine spätere positive Freigabe erfordert Abgleich konkreter Vertragsbedingungen und tatsächlicher Verfügbarkeit, sonst alternative lizenzierte Daten/erlaubte eigene Recherche. Orte/IDs werden erst bei einer rechtlich und vertraglich zulässigen Quelle eingebunden.

Referenzen:

- https://developers.google.com/maps/documentation/places/web-service/reference/rpc/google.maps.places.v1 (Place.reviews)
- https://developers.google.com/maps/documentation/places/web-service/policies
- https://cloud.google.com/terms/maps-platform/eea
- https://cloud.google.com/terms/maps-platform/eea-places-api-permitted-uses
- https://operations.osmfoundation.org/policies/nominatim/ (systematische vollständige POI-Listen nicht über öffentliche API)
- https://osmfoundation.org/wiki/Licence und https://osmfoundation.org/wiki/Licence/Attribution_Guidelines (ODbL)

## Schnittstellenkonzept (Phase 2, nicht implementiert)

- `IMarketDataSource`: paging, cancellation, feste Quellenkennung, capability manifest, cursor, eindeutige IDs für zulässige Records, typed fetch-result. Adapter liefern keine unkontrollierten URLs ans HTTP-Client-System.
- `IMarketSourcePolicy`: verifizierter, versionierter Grant für konkreten Zweck, Felder, Speicherung, Ableitung/Weitergabe, Aktualisierung, Gültigkeit und maximale Aufbewahrung. Im Zweifel deny; Policy-Version und Zeit an jedem Nachweis. Deny bei abgelaufener Prüfung, nicht freigegebenem Host oder Kostenlimit.
- `IMarketAnalysisProvider`: strukturierte, begrenzte Auswertung eines explizit geprüften Evidenz-Sets; deterministische Zahlen/Score in C#, KI begründet nur. Kein Tool Use, keine autonomen Aktionen. Mock/SyntheticProvider in CI.
- `Import`: manuelle strukturierte Eingabe/CSV und synthetische Fixtures zuerst; CSV-Schema/Datensatz- und Größenlimit, Duplikat- und Feldprüfung, Importvorschau und Bestätigung. Sanitization gegen Formel-Injection für spätere CSV-Exporte und untrusted HTML. Keine automatisierte Webseitenabfrage in dieser Phase.
- Quellenverträge: dokumentierte Quelle/URL, erlaubte Endpunkte und Felder, Abrufhäufigkeit, erlaubte Speicherung, Verwendung/Ableitung, KI-Verarbeitung bei Dritten, Kostenlimit, Rechteinhaber, Prüfer, Prüfdatum/Expiry, Datenschutz und Löschpflichten. Kein Secret in Datenbankmetadaten/Git/Logs; Secret Store beim späteren Adapter.

## Datenschutz, Direktwerbung und Betrieb

Für personenbezogene Daten gelten u.a. Zweckbindung, Datenminimierung, Speicherbegrenzung und nachweisbare Rechtsgrundlage (DSGVO Art. 5 und 6: https://eur-lex.europa.eu/eli/reg/2016/679/oj). Vor echter Datenerfassung: konkrete Rechtsgrundlage, Informationspflichten, Betroffenenrechte und Löschkonzept prüfen; kein Sammeln persönlicher Bewertungsprofile oder privater Kontaktdaten. Auch geschäftliche Adressen können Personen betreffen. Automatisierte Bewertungen beziehen sich nur auf Unternehmen und dürfen kein individuelles Profiling von Rezensenten erzeugen.

Manuelle Freigabe allein macht Werbung nicht rechtmäßig. Vor Telefon-/E-Mail-Ansprache insbesondere § 7 UWG (https://www.gesetze-im-internet.de/uwg_2004/__7.html) beachten; erforderliche Einwilligung/Ausnahmen je Kanal separat prüfen. In der App keine automatische Werbung, keine Kontaktfunktion ohne Betreiberentscheidung, Widersprüche respektieren.

KI-Entwicklungsprojekt ohne Cloud Billing nur mit synthetischer Eingabe. Bevor echte Daten an einen Anbieter übermittelt werden: Anbieterbedingungen, Auftragsverarbeitung, zulässige Verarbeitungsorte, Aufbewahrung/Deletion, Datentransfer und Quellenrechte prüfen. Keine echte KI-Anfrage in Phase 1. Neue Kosten nur nach ausdrücklicher Genehmigung; ein Request-Limit ist kein garantierter Geldbetrag und die App kann nicht allein aus einem Schlüssel auf den Abrechnungstarif schließen.

**Erste Freigabestufe:** ausschließlich synthetischer Datengenerator und lokale, vom Betreiber bestätigte strukturierte Imports. Ein realer automatischer Anbieter bleibt offen und ist ein Produktions-Freigabepunkt. Diese Einschränkung schützt das Projekt und darf bei der späteren Implementierung nicht durch einen ungeprüften Ersatzanbieter umgangen werden.
