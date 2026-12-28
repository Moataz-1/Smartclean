# CleanCheck CC-06–CC-08 – Swagger-Abnahme

Nur lokale Testdaten verwenden. Keine echten Kundendaten in der CI.
Alle neuen Pfade sind unter **Standortzugriff**, **Reinigungspläne** und **Reinigungsdurchführung** gruppiert. Die JSON-Feldnamen sind technische englische Namen; Swagger-Beschreibungen sind deutsch.

## Voraussetzungen
- Aktives Unternehmen und zwei aktive Standorte (CC-02/03).
- Freigegebener Kundenaccount, mit dem Unternehmen verknüpft; über die numerische companyCustomerId Zugang zu beiden Standorten gewähren (CC-03).
- Aktiver Vertrag mit Standortzuordnung und heute gültigem Zeitraum (CC-04).
- Zwei freigegebene Mitarbeiterkonten; beide heute am ersten Standort zuordnen (CC-05). Für eine Zukunftsvorschau einen Mitarbeiter ab morgen auch dem zweiten Standort zuordnen.
- Auf jeder Anmeldung in Swagger den vorhandenen CSRF-Ablauf verwenden: GET /api/Account/csrf-token, POST /api/Account/login, anschließend GET /api/Account/csrf-token erneut. Den neuen csrfToken im X-CSRF-TOKEN-Feld für Schreiboperationen eintragen. Bei Rollenwechsel ausloggen bzw. getrennten Browserkontext verwenden.

## CC-06: Zugriff
- Als Kunde GET /api/cleancheck/me/locations: 200, genau die beiden freigegebenen Standorte.
- Basis S = /api/cleancheck/companies/{companyId}/locations/{locationId}.
- GET S: 200; fremde Unternehmens-/Standortkombination 404.
- GET S/employees: 200, nur zugeordnete Mitarbeiter für heute oder onDate, keine E-Mail/Passwort/Finanzdaten.
- Als Mitarbeiter GET /api/cleancheck/me/locations (heute); onDate morgen für Vorschau. GET S nur bei Zuordnung zum Stichtag; Start einer morgigen Zuordnung heute 404.

## CC-07: Plan
Als Kunde POST S/plans (201), Beispiel:
```json
{
  "workdays": [1,2,3,4,5,6,7],
  "deadline": "21:00:00",
  "items": [
    {"area":"Büroräume","description":"Boden wischen","frequency":0},
    {"area":"Sanitäranlagen","description":"Toiletten reinigen","frequency":0}
  ]
}
```
- Plan-ID und revision aus der Antwort notieren. workdays 1 = Montag, 7 = Sonntag; frequency 0 = täglich an Arbeitstagen (day leer); 1 = wöchentlich (day 1–7 muss Arbeitstag sein); 2 = monatlich (day 1–28, nächster Arbeitstag im selben Monat, falls nicht verfügbar letzter Arbeitstag).
- GET S/plans bzw. S/plans/{planId}: 200.
- PUT S/plans/{planId}: 200 mit vollständiger Checkliste und aktueller revision. Veraltete revision: 409.
- Kunde PUT S/plans/{planId}/approve: 403. Als Administrator gleiche Route mit {"revision": <aktuelle Revision>, "effectiveFrom": "<heutiges Datum YYYY-MM-DD>"}: 200.
- Genehmigte Pläne nicht ändern (409). Änderungsanfrage: POST S/plans mit vollständiger neuer Checkliste und "basedOnPlanId": <zuletzt genehmigte Plan-ID>. Administrator genehmigt mit späterem Gültigkeitsbeginn. Alte Version bleibt unverändert.
- Pro Standort und Tag eine gültige Version, pro Standort maximal ein offener Entwurf. Keine rückwirkende Genehmigung oder Änderung eines bereits begonnenen Reinigungstags.

## CC-08: Ausführung
- Mitarbeiter: GET S/daily-checklist, onDate leer = heute. 200, canStart=true bei Auftrag und fälliger Checkliste; executionId zunächst leer. Vorschau des Folgetags gestattet, Ausführung erst am zugeordneten Tag.
- Als Mitarbeiter 1 POST S/executions: 201 beim ersten Start. executionId und checkIds der items notieren. Wiederholung desselben Mitarbeiters: 200 mit derselben executionId.
- Als Mitarbeiter 2 POST S/executions am selben Standort: 200, dieselbe executionId, zwei Teilnehmer.
- Vor Abschluss PUT S/executions/{executionId}/signature mit {"confirmed":true}: 409.
- PUT S/executions/{executionId}/checks/{checkId} mit {"isDone":true}: 200 je Aufgabe. Andere Teilnehmer dürfen fremde Häkchen nicht entfernen. Mit {"isDone":false} kann der bestätigende Mitarbeiter vor der ersten Unterschrift korrigieren.
- Jeder beigetretene Mitarbeiter PUT S/executions/{executionId}/signature mit {"confirmed":true}: 200. Erst nach allen Aufgaben und Bestätigungen ist completedAtUtc gesetzt. Wiederholung der Bestätigung ändert den Zeitpunkt nicht.
- Kunde GET S/daily-checklist: 200, erledigte Aufgaben, Teilnehmer, signierte Zeitstempel, Abschlussstatus; keine Kosten oder Prämien. completedOnTime ist true/false bei vereinbarter Endzeit, sonst null.
- Nach Abschluss können Aufgaben nicht geändert werden (409). Kunde/Mitarbeiter dürfen sich nicht administrative Rechte geben; neue Route prüft Rollen und Standortzuordnung frisch aus PostgreSQL.

## Grenzen dieser Version
- Elektronische persönliche Bestätigung des angemeldeten Kontos, keine gezeichnete oder qualifizierte elektronische Signatur.
- Ausführung bezieht sich auf den deutschen Kalendertag (Europe/Berlin); keine frei rückdatierte Ausführung, kein Schichtwechsel über Mitternacht. Verspätungen innerhalb des Tages werden gespeichert.
- Ein Mitarbeiter meldet sich tatsächlich zur gemeinsamen Reinigung an; eine bloße Zuordnung ist kein Leistungsnachweis. Ein beigetretener Teilnehmer muss selbst bestätigen, keine automatische Unterschrift oder administrative Korrektur. Sonderfälle (Abbruch/Ausfall nach Beitritt) benötigen später einen kontrollierten Korrekturprozess.
- Bei Benutzerlöschung bleiben die tatsächlichen Bestätigungszeiten erhalten, die Benutzerreferenz wird auf null gesetzt. Keine zusätzliche Kopie des Namens.
- Vergangene Standortreinigungen sind für berechtigte Kunden/Administratoren sichtbar. Mitarbeiter haben aktuelle und zukünftige Standortvorschau, keine pauschale Einsicht in historische Standortdaten nach Ende der Zuordnung.
- Bonus, Bewertungen, Beschwerden und Berichte bleiben separate spätere Aufgaben. Kein Redis-Cache für Berechtigungen.
