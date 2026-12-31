# KI-E-Mail-Assistent (AI-E01–AI-E15)

## Betriebsmodell und Architektur

Separate PostgreSQL-Schema `emailagent`: MailboxCheckpoints (UIDVALIDITY/UID, initial UIDNEXT-1), Messages (verschlüsselte Originaldaten, Prüftext, freigegebener Input, Analyse, Entwurf; Status und Revision), Attachments (private verschlüsselte PDF-Dateien, Metadaten, Extraktionsstatus), DailyQuota (atomare tägliche Anfragenbegrenzung). Keine öffentlichen Anhangs-URLs. Listen laden nur verschlüsselte Kopfdaten und Metadaten; Details laden Anhänge separat ohne deren Binärinhalt. PostgreSQL ist die dauerhafte Quelle, Redis ist nicht als Speicher für vertrauliche Mail-Inhalte erforderlich. Indizes für UID-Eindeutigkeit, Status, Datum, Kategorie und Fristen. Die normale bestehende E-Mail-Funktion bleibt unverändert.

Der Assistent ist standardmäßig deaktiviert. Er liest Gmail per IMAP read-only und TLS, importiert bei der ersten erfolgreichen Aktivierung keine früheren Nachrichten. UIDVALIDITY-Wechsel stoppt die Synchronisierung; Bediener muss den Postfachwechsel prüfen und die Migration des Checkpoints planen (kein automatisches Überspringen). UID-Fenster maximal 1000 und maximal fünf Nachrichten pro Runde. Fehler werden ohne Nachrichteninhalte protokolliert. Keine dauerhaften Warteschlangen in RAM. Mehrere Instanzen teilen Sperre, Revisionen und Tageslimit. Eine nach SMTP verwaiste Zustellung bleibt unklar und darf nicht blind wiederholt werden.

## Konfiguration (nicht in Git eintragen)

Im .NET-Secret-Store des API-Projekts (Entwicklung) beziehungsweise im geheimen Host-Secret-Store (Betrieb):

- EmailAgent:Enabled = true (API und Hintergrundarbeit);
- EmailAgent:EncryptionKey = zufällig erzeugte Base64-kodierte 32 Bytes (AES-256-GCM mit zufälliger Nonce und an Datensatz/Feld gebundenen authentifizierten Daten); separat gesichertes Backup, nicht mit Datenbankdump verteilen. Schlüsselwechsel erfordert kontrollierte Migration/Reverschlüsselung, nicht einfach neuen Wert setzen.
- EmailAgent:MailboxSyncEnabled = true erst nach Wahl des neuen Postfachs; Gmail:Email und Gmail:Password aus bestehender Konfiguration.
- EmailAgent:PdfScannerPath = absoluter Pfad zum vertrauenswürdigen isolierten ClamAV-Wrapper; notwendig für jeden Anhangsdownload. Signaturen regelmäßig aktualisieren.
- EmailAgent:PdfExtractorPath = absoluter Pfad zum **installierten, vertrauenswürdigen** isolierten Wrapper, nicht relative Datei oder Benutzerinput.
- EmailAgent:CloudEnabled = true erst nach Prüfung der Anbieter-/Datenschutzeinstellungen, EmailAgent:ApiKey und EmailAgent:Model (konfigurierbar), EmailAgent:CloudRegion EU (freigeschaltetes Projekt erforderlich) oder ausdrücklich gewähltes Global.
- EmailAgent:SendingEnabled = true erst nach SMTP-Tests. EmailSettings:From muss der Gmail-Adresse entsprechen.
- EmailAgent:MaxDailyRequests (Standard 10, maximal 100), EmailAgent:PollSeconds (15–300).

Keine echten E-Mails in CI. LLM-API-Integration nutzt die Responses API mit strict JSON Schema, store=false, festem HTTPS-Ziel ohne Redirects, keiner Tool-Ausführung, begrenztem Input/Output und persistiertem täglichen Anfragelimit. Das Modell wird als Konfiguration behandelt; künftiger Ollama-Anbieter kann das Interface IEmailAnalysisProvider implementieren, ohne Datenbank- und Controllervertrag zu ersetzen. API-Kosten extra; store=false ist nicht dasselbe wie Zero Data Retention.

## Ablauf im Frontend / Swagger (alle Routen unter /api/email-agent)

1. GET /messages (pageNumber, pageSize <= 50, stage, category, unread); GET /dashboard.
2. GET /messages/{id} zeigt Originaltext und Anhangsstatus sowie den vorgeschlagenen Datenschutz-Prüftext.
3. POST /messages/{id}/read markiert lokal als gelesen.
4. POST /messages/{id}/approve-analysis: revision, reviewText, confirmExternalProcessing. **Nur den ausdrücklich geprüften Text** freigeben. Namen, Adressen, indirekte Merkmale und sämtliche vertrauliche Inhalte manuell prüfen/entfernen. Der Filter ist keine garantierte Anonymisierung. Original-PDF, private Schlüssel und Ersetzungstabelle werden nicht übertragen. Extraktionsfehler und gekürzte Vorschau sind sichtbar. Das Modell verarbeitet erst nach Freigabe und schreibt belegte Fakten sowie ausdrücklich gekennzeichnete Fristen/Vorschläge. Keine gerichtsfeste Fristberechnung; menschliche Prüfung erforderlich.
5. POST /messages/{id}/reprepare mit revision kann nach einer Korrektur der lokalen Dokumentkonfiguration die Prüfung erneut starten; vorherige Freigabe wird verworfen. GET Detail erneut; PUT /messages/{id}/draft mit revision, subject, text. Reiner Text, ungeprüfte HTML-Inhalte niemals rendern; Antwortentwurf gegebenenfalls korrigieren.
6. POST /messages/{id}/send mit revision, recipient (ursprünglicher Absender), confirmSend=true. Nach Bearbeitung aktuelle Revision verwenden. Keine automatische Zustellung, keine Empfängerwahl durch KI.
7. GET /messages/{id}/attachments/{attachmentId}: standardmäßig deaktivierter Download (EmailAgent:AttachmentDownloadsEnabled erst nach Einrichtung der zusätzlichen Malwareprüfung freigeben) als Datei, untrusted PDF nicht als Inline-Webinhalt darstellen.
8. DELETE /messages/{id}?revision=... löscht lokal Nachricht und Anhänge; nicht das Original in Gmail/Backups. Gesetzliche Aufbewahrung vor Löschung organisatorisch prüfen.

Alle Endpunkte sind ausschließlich für einen aktuell freigegebenen, E-Mail-bestätigten SuperAdmin. Bestehende CSRF-Prüfung bei mutierenden Aktionen; kein Browser-/Mobile-Client bekommt SMTP- oder KI-Schlüssel. No-store. Frontend darf nur Escaping/Textbindung verwenden. Keine universelle Volltextsuche über verschlüsselte Inhalte; Kategorie-/Statusfilter, Seiten und Fristenübersicht vorhanden.

## Lokale Dokumentverarbeitung

Linux: Installiere aktuell gepatchte `bubblewrap`, `poppler-utils`, `tesseract-ocr`, Sprachdaten `deu` und `eng`. Installiere `tools/emailagent/extract-pdf-linux.sh` als vertrauenswürdiges Programm in einem nicht vom App-Benutzer änderbaren Verzeichnis. Ein PDF darf höchstens 5 MiB und 12 Seiten enthalten (gesamt Mail 12 MiB, acht Anhänge); aktive Inhalte werden nicht ausgeführt. Pro Seite wird Text extrahiert, bei fehlender Textebene erfolgt OCR. Gemischte Seiten mit Text und Raster können zusätzlichen manuellen Review benötigen. Der Wrapper muss eine funktionsfähige isolierte Linux-Umgebung haben; bei fehlender Isolation **keine unsandboxed Fallback-Ausführung**. Windows-Entwicklung: Agent kann ohne Wrapper alle nicht-PDF-Funktionen testen; für OCR eine isolierte Linux-Installation (z.B. VM) bzw. einen entsprechend vertrauenswürdigen kompatiblen Wrapper nutzen. Nicht auf dem Windows-Laptop direkt beliebige PDFs parsen. Keine DOCX-/ZIP-/Office-Ausführung. Bei nicht unterstützter/zu großer Datei Zugriff auf Originalpostfach zur manuellen Bearbeitung. Ein PDF-Header ist kein Virenscanner. Download verlangt explizite Aktivierung und einen erfolgreichen Scan über den vertrauenswürdigen konfigurierten Scanner; fehlende Signaturen oder Scanner-Fehler führen zur Ablehnung. Installiere optional ClamAV mit aktuellen Signaturen und den isolierten Wrapper tools/emailagent/scan-pdf-linux.sh. Die App startet bei fehlender Scanner-Konfiguration weiterhin, liefert aber keine Anhänge zum Download. Browser darf Anhang nicht automatisch öffnen.

## Modernisierung und Qualität

Stand 30.12.2026: Repository verwendet .NET 10 LTS, Microsoft-Pakete 10.0.16, SDK 10.0.405. Microsoft-Support: https://dotnet.microsoft.com/en-us/platform/support/policy ; .NET 10 LTS ist bewusst gewählt, nicht automatisch auf .NET 11 STS umstellen. CI: warn-as-error Release-Build, Deprecated-/Outdated-Report, NuGet-Vulnerability-Audit, Tests, Publish, HTTP, Datenbank-Backup/Restore, Redis/Job-Recovery, Storage, Telemetrie, Swagger; PDF/OCR-Sandbox-Smoke separat. Kein neuer NuGet-Paketbedarf für den Assistenten. Vor neuem Major-Upgrade API- und Migrationstests; nicht Blind-Upgrade aller Pakete.

## Korrekturen zur CI-Validierung (31.12.2026)

- xUnit.net v3 (Paket `xunit.v3.mtp-v2` 4.0.4) mit Microsoft Testing Platform und TRX-Erweiterung 2.5.3. Testprojekte ausführbar, asynchrone Fixtures mit `ValueTask`. .NET 10 wählt MTP in `global.json`; VSTest-Adapter und Test SDK wurden entfernt, da der bisherige VSTest-Aufruf im Runner nicht mehr unterstützt wird. Der bestehende TRX-Qualitätscheck und die Mindestzahl der Tests bleiben bestehen. Die optionale Analyzer-Patch-Diagnose läuft ausschließlich nach einem fehlgeschlagenen Build und kann die CI nicht grün machen.
- NuGet-Bericht des vorherigen CI-Laufs: MailKit/MimeKit 5.2.1, IdentityModel/JWT 8.26.0, StackExchange.Redis 3.6.0 aktualisiert. .NET 10 LTS und zugehörige EF Core/Npgsql-Versionen bewusst beibehalten; Swashbuckle 9.0.6 vorerst beibehalten (OpenAPI-v2-Migration der Filter und Generatorverträge ist eine separate Breaking-Change-Aufgabe). Keine Unterdrückung von Deprecation-/Vulnerability-Prüfungen.
- Offizielle GitHub Actions auf checkout v7, setup-dotnet v6 und upload-artifact v7 aktualisiert. PDF-Seitenzahl ohne awk/Alternatives-Symlink verarbeitet; Sandbox-, Ressourcen- und Seitenlimits bleiben bestehen. Smoke-Test um ungültige und übergroße Dokumente erweitert.
- Die erste v3-Kompilierung meldete 187 xUnit1051-Stellen. Die von CI erzeugten Änderungen wurden geprüft und übernommen; Test-Cancellation-Tokens werden weitergereicht, `finally`-Bereinigungen verwenden ein separates, begrenztes Zeitbudget. Ein älterer Latin-1-Quelltext wurde ohne Änderung des deutschen Testwerts in UTF-8 normalisiert.
- Die Änderungen gelten erst nach erfolgreichen GitHub-Actions-Läufen als verifiziert; echte Mail-/KI-/SMTP-Anbindung bleibt separat deaktiviert und ungetestet.

Lokale Ausführung: `dotnet test --solution Smartclean.sln --configuration Release` (einzelnes Projekt: `dotnet test --project tests/Smartclean.UnitTests/Smartclean.UnitTests.csproj --configuration Release`). Die CI prüft weiterhin beide TRX-Berichte, exakte Erfolgszahlen ohne übersprungene Tests und unveränderte Mindestanzahlen; die MTP-eigene Mindestanzahl ist zusätzlich aktiv.

## Vor Produktionsaktivierung und Mobile-Release (offene Freigabepunkte)

- Echte Kundenmails erst nach Prüfung Rechtsgrundlage, AVV/DPA, Lösch- und Aufbewahrungskonzept, Verarbeitungslokation, Zugriffshärtung, geeigneter Anbieter-Retention (Zero Data Retention ist abhängig von Vertrag und Endpunkt), dokumentiertem Review. Provider: https://developers.openai.com/api/docs/guides/your-data und https://developers.openai.com/api/docs/guides/data-residency . Administratorfreigabe des Prüftexts ersetzt keine erforderliche Einwilligung betroffener Personen.
- Separates Testpostfach mit synthetischen E-Mails, PDF, Scan, Rechnung, Vertrag; Erstsync, Neustart, keine doppelten Einträge; Live-API-Qualitätsvergleich mit 50 synthetischen Beispielen und Bewertung von Belegen, Fristen, Entwurfsqualität. Testschlüssel und Konten nicht in Git. SMTP-Test mit eigenem Testpostfach.
- App Store (Apple, https://developer.apple.com/app-store/review/guidelines/): Datenschutzerklärung in App und Store, Offenlegung Drittanbieter-KI und erforderliche ausdrückliche Erlaubnis vor personenbezogener Weitergabe, Kontolöschfunktion für App mit Kontoerstellung, Reviewer-Zugang/Testkonto, tatsächliche Datenflüsse in App Privacy erklären.
- Google Play (https://support.google.com/googleplay/android-developer/answer/10144311 und https://support.google.com/googleplay/android-developer/answer/13327111): Datenschutzerklärung, Data Safety, bei Kontoerstellung Löschpfad in App sowie externer Web-Link und angemessene Datenlöschung, korrekte Angaben zu SDKs/Datenweitergabe.
- Die vorhandene Benutzerverwaltung löscht Konten administrativ; eine selbst bedienbare Kontolöschanfrage für Kunden/Mitarbeiter muss noch separat mit den CleanCheck-Aufbewahrungsregeln umgesetzt werden. Native/mobile Cookie/CSRF-Integration und sichere Speicherung von Sitzungsdaten mit Angular/Capacitor bzw. gewähltem Mobile-Stack separat auf echten Geräten prüfen; Backend allein garantiert keine App-Store-Abnahme. Kein KI- oder Mail-Zugriff von Mitarbeiter-/Kundenrollen. Gegebenenfalls Assistent nur in interner Admin-Webanwendung.
- Betriebsfreigabe: Wiederherstellung inkl. Schlüsselbackup, Netzwerk-/Host-Härtung, Pakete/OS-/PDF-Tool-Patches, Monitoring ohne personenbezogene Payloads, Datenschutz-Audit, tatsächliche Lastmessung.

## Gemini: kostenloses lokales Entwicklungsprofil (31.12.2026)

Die bestehende OpenAI-Konfiguration bleibt Standard, deaktiviert und unverändert. Neu:
`EmailAgent:Provider=Gemini` verwendet ausschließlich die stabile Google Interactions API
(`POST https://generativelanguage.googleapis.com/v1/interactions`) mit Modell
`gemini-3.1-flash-lite`, JSON-Schema, `store=false`, deaktivierten Cache-Schreibvorgängen,
ohne Tools, ohne Gesprächshistorie, ohne Hintergrundausführung. Keine automatische Wiederholung
oder Umschaltung auf einen anderen Anbieter bei Fehlern. Der bisherige Datenschutz-Review,
die Belegprüfung, die Fristvalidierung und das persistierte Tageslimit bleiben unverändert.

Der kostenlose Schlüssel muss selbst in einem **nicht mit Cloud Billing verbundenen**
Google-Projekt über https://aistudio.google.com/apikey erstellt werden. Er gehört niemals ins Git,
in Angular, in eine URL, in ein Ticket oder in einen Chat. Verfügbarkeit und Gratis-Kontingent
des Modells im eigenen Google-Projekt prüfen. Die lokale Integration kann nicht erkennen,
ob der Schlüssel zu einem abrechnenden Projekt gehört. Kein echtes Postfach und keine realen
Kunden-, Vertrags-, Rechnungs- oder Mitarbeiterdaten für die Entwicklungsversuche verwenden.
`store=false` ist keine Löschgarantie oder EU-Residenz. Google-API-Nutzungsbedingungen:
https://ai.google.dev/gemini-api/terms (insbesondere Bezahlpflicht beim Bereitstellen von
API-Clients an Nutzer im EWR, der Schweiz und dem Vereinigten Königreich).

Gemini wird im regulären Anbieter nur zugelassen, wenn die tatsächliche ASP.NET-Hostumgebung
`Development` ist, `EmailAgent:CloudEnabled=true`, `EmailAgent:Provider=Gemini`,
`EmailAgent:GeminiSyntheticDataOnly=true`, `EmailAgent:CloudRegion=Global`,
`EmailAgent:GeminiModel=gemini-3.1-flash-lite`, `EmailAgent:MailboxSyncEnabled=false`
und `EmailAgent:SendingEnabled=false` gesetzt sind. Das bedeutet eine ausdrückliche
Bestätigung durch den Entwickler, dass nur synthetische Daten verwendet werden, keine
automatische Anonymisierungsbescheinigung. Eine getrennte Testdatenbank verwenden,
keine Kopie eines echten Postfachs. Ohne diese Freigaben findet kein Gemini-Aufruf statt.
In Produktion, Staging und ohne gültige Hostumgebung wird Gemini abgelehnt.

### Einzelner echter Testaufruf nach Erstellen des Schlüssels (PowerShell)

Der folgende isolierte Probe-Aufruf verwendet ausschließlich einen fest eingebauten erfundenen
Angebotstext, dieselbe Provider-Klasse wie die API, kein Postfach und keine Datenbank.
Er benötigt einen Schlüssel aus einem kostenlosen Projekt; es wird genau ein Request versucht.
Die Eingabe wird nicht angezeigt und der temporäre Prozesswert anschließend entfernt.

```powershell
cd D:\Smartclean
& {
    $secret = Read-Host "Gemini-Testschlüssel (kostenloses Projekt)" -AsSecureString
    if ($secret.Length -eq 0) { throw "Testschlüssel fehlt" }
    try {
        $env:EmailAgent__GeminiApiKey = [System.Net.NetworkCredential]::new("", $secret).Password
        dotnet run --project .\tests\emailagent\GeminiProbe\Smartclean.GeminiProbe.csproj --configuration Release -- --live-synthetic
        if ($LASTEXITCODE -ne 0) { throw "Gemini-Test fehlgeschlagen." }
    }
    finally {
        Remove-Item Env:EmailAgent__GeminiApiKey -ErrorAction SilentlyContinue
        $secret.Dispose()
    }
}
```

Der automatisierte CI-Test nutzt ausschließlich lokale simulierte HTTP-Antworten und testet den
Probe-Start ohne Live-Argument. Er erzeugt keine echten API-Aufrufe und benötigt keinen Schlüssel.
Erst ein erfolgreicher echter Probe-Aufruf bestätigt Schlüssel, Modell und tatsächliche API-Kompatibilität;
die Qualität mit mehreren synthetischen Testfällen und die Datenschutzfreigabe bleiben getrennt.
