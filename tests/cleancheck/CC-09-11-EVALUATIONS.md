# CleanCheck CC-09–CC-11 – Bewertungen

- Wöchentliche Bewertung freiwillig, jeweils ab Montag für die abgeschlossene Kalenderwoche, bis Sonntag.
- Monatliche Bewertung erforderlich für den späteren Bericht. Öffnet am Monatsersten für den Vormonat, fällig zum Ende des Folgemonats; verspätete Eingaben bleiben möglich. Der Bericht selbst folgt CC-16.
- Pro Standort und Zeitraum eine Bewertung, unabhängig von der Anzahl berechtigter Kundenkonten. Nur ein Kunde mit freigegebenem Konto und Standortzugriff kann abgeben; ein Vertrag muss sich mit dem Zeitraum überschneiden. Zeiträume folgen Europe/Berlin; keine Hintergrundaufgabe oder Benachrichtigung.
- Wochenbewertung: Gesamtsterne (1–5), optionaler interner Kommentar. Monatlich zusätzlich Sauberkeit, Gründlichkeit, Checklistenerfüllung (je 1–5). Keine Änderung nach Abgabe; Prämienberechnung bleibt CC-17.
- Mitarbeiter sehen Feedback für Zeiträume mit eigener bestätigter abgeschlossener Reinigung, ohne Kundenidentität, öffentlichen Text oder Finanzdaten.
- Monatliche Bewertung ist privat, außer der Kunde willigt ausdrücklich ein. Separater öffentlicher Kommentar und Sterne werden erst nach administrativer Freigabe anonym angezeigt. Alle Sternzahlen sind veröffentlichbar. Keine automatische Löschung negativer Bewertungen. Einwilligung zurückziehen oder Admin-Ausblendung entfernt den öffentlichen Kommentar, nicht die interne Bewertung. Keine erneute Veröffentlichung nach Rückzug. Freitext muss vor Veröffentlichung auf personenbezogene Angaben geprüft werden; Frontend zeigt ihn künftig als Text, nicht HTML.
- Öffentliche Liste liefert nur Monat, Sterne, öffentlichen Kommentar, Anzahl und Durchschnitt; keine Namen oder Standort-/Kundenkennungen. Löschung des Kundenkontos nimmt die veröffentlichte Bewertung automatisch aus der öffentlichen Ansicht.
- Ein globaler QR-Code (PNG) für das konfigurierte HTTPS-Frontend `AppSettings:FrontendBaseUrl` + `/bewertungen`. Keine API-/Kontolinks oder Geheimnisse, kein QR je Standort. Die geplante Angular-Seite mit Anmeldung/Registrierung wird später gebaut.

## Schnittstellen

- GET /api/cleancheck/evaluation-schedule?kind=0|1&periodStart=YYYY-MM-DD (Admin/Kunde; periodStart optional)
- GET /api/cleancheck/companies/{companyId}/locations/{locationId}/evaluations (Admin/Kunde/Mitarbeiter)
- POST gleiche Route (nur Kunde; 201, Duplikat 409)
- PUT gleiche Route + /{evaluationId}/publication: { "revision": 1, "publish": true } (Admin freigeben, Kunde eigene Einwilligung zurückziehen mit false, Admin ausblenden)
- GET /api/cleancheck/public/reviews (anonym, nur lesend)
- GET /api/cleancheck/public/reviews/qr (anonym, PNG)
