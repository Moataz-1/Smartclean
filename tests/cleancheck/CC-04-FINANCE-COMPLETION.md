# Finanzmonate und Standortprämien (CC-04)

Die Administrator-Schnittstelle ergänzt vorhandene Tabellen und die nachgelagerte Prämienberechnung. Keine neue Migration erforderlich.

## Ablauf

Basisroute: `/api/companies/{companyId}/contracts/{contractId}/months`

1. `POST /` mit `{"month":"2027-01-01"}`: einen Finanzmonat eröffnen (201). Der Monat muss begonnen haben; mindestens ein wirksamer Vertragsstandort muss enthalten sein.
2. `GET /` und `GET /{contractMonthId}`: Übersicht mit erfassten und fehlenden Standortaufstellungen.
3. `GET /{contractMonthId}/locations`: alle erforderlichen Vertragsstandorte paginiert anzeigen; bei fehlender Aufstellung ist `finance` null. `contractLocationId` ist die Vertragszuordnung.
4. `PUT /{contractMonthId}/locations/{contractLocationId}`: tatsächlichen Nettoumsatz, Mitarbeiterkosten, Arbeitgeberkosten, Material-, Transport- und sonstige zugeordnete Kosten vollständig erfassen (201) oder aktualisieren (200). Nullbeträge ausdrücklich eingeben. Keine automatische Aufteilung für Teilmonate.
5. `PUT /{contractMonthId}/close`: einen vergangenen, vollständig erfassten Monat verbindlich abschließen. Zeitpunkt und ausführendes Konto werden gespeichert. Danach keine Änderungen.
6. Über `GET /{contractMonthId}/locations/{contractLocationId}` die archivierte Aufstellung samt `finance.id` abrufen. Diese Kennung wird für die bestehende Prämienberechnung benötigt. Diese setzt zusätzlich den archivierten Monatsbericht und fällige genehmigte Reinigungstage voraus.

## Berechnung

Gewinn vor Prämie und Steuern = Nettoumsatz − Summe aller fünf Kostenarten.
Prämienobergrenze je Standort = 20 % des positiven Gewinns, auf ganze Cent abgerundet. Bei Verlust oder Gewinn null: 0 Euro.

| Standort | Gewinn vor Prämie und Steuern | Prämienobergrenze |
| --- | ---: | ---: |
| A | 1.000,00 € | 200,00 € |
| B | −400,00 € | 0,00 € |
| Vertrag | 600,00 € | 200,00 € |

Die Prämienobergrenze des Vertrags ist ausdrücklich **nicht** 20 % des aggregierten Gewinns. Die tatsächliche Prämie wird separat nach den vereinbarten Qualitäts- und Einsatzkriterien ermittelt und genehmigt. Keine automatische Steuerberechnung oder Lohnabrechnung.

Administratorrechte werden serverseitig überprüft. Kunden und Mitarbeiter erhalten keine Finanzdaten. Abfragen sind paginiert; Schreibvorgänge verwenden serialisierbare Transaktionen.
