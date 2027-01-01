using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Smartclean.API.Filters;

// Presentation metadata only: do not rename routes, JSON keys, schema IDs,
// HTTP methods, role values, or any other part of the API contract.
public sealed class GermanSwaggerLabels : IOperationFilter, ISchemaFilter
{
    public static string ControllerTag(string? controller) => controller switch
    {
        "MarketIntelligence" => "KI-Marktanalyse",
        "Account" => "Benutzerkonto",
        "Basket" => "Warenkorb",
        "Categorys" => "Produktkategorien",
        "CleaningLocations" => "Reinigungsstandorte",
        "Companies" => "Unternehmen",
        "Contracts" => "Verträge",
        "ContractMonths" => "Vertragsfinanzen",
        "EmployeeAssignments" => "Mitarbeiterzuordnungen",
        "CleanCheckAccess" => "Standortzugriff",
        "CleaningPlans" => "Reinigungspläne",
        "CleaningExecutions" => "Reinigungsdurchführung",
        "Evaluations" => "Standortbewertungen",
        "Complaints" => "Reklamationen",
        "OfficeInspections" => "Büro-Zustandsprüfung",
        "CleanCheckDashboard" => "CleanCheck-Übersicht",
        "CleanCheckAudit" => "Unternehmensverlauf",
        "MonthlyReports" => "Monatsberichte",
        "MonthlyBonuses" => "Mitarbeiterprämien",
        "CleanCheckNotifications" => "Benachrichtigungen",
        "PublicReviews" => "Öffentliche Bewertungen",
        "Email" => "E-Mails",
        "Error" => "Fehlermeldungen",
        "Products" => "Produkte",
        "UserManagement" => "Benutzerverwaltung",
        _ => "Weitere Funktionen"
    };

    private static readonly IReadOnlyDictionary<string, string> Fields =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["sourceCode"] = "Kennung der freigegebenen Datenquelle.",
            ["allowDerivedAnalysis"] = "Erlaubnis zur lokalen Ableitung aus explizit freigegebenen synthetischen Daten.",
            ["categories"] = "Geprüfte Kategorien eines fiktiven negativen Bewertungssignals.",
            ["confirmBusinessContactRights"] = "Bestätigung der konkreten Rechte an den fiktiven Geschäftskontakten.",
            ["toExclusive"] = "Exklusives Ende des Analysezeitraums in Europe/Berlin.",
            ["leadId"] = "Kennung des Standort-Akquise-Kandidaten.",
            ["contactBlocked"] = "Dauerhafte Kontaktsperre bei dokumentiertem Widerspruch.",
            ["taxBasis"] = "Steuerbasis net, gross oder unknown; nicht vermischen.",
            ["priceBasis"] = "Vergleichbare Preisbasis pro Stunde, Monat, Besuch, Fläche oder Festpreis.",
            ["capacityFit"] = "Belegte Kapazitätspassung fit, not_fit oder unknown.",
            ["publicBusinessEmail"] = "Fiktive freigegebene Geschäftsadresse mit .invalid-Domain.",
            ["publicBusinessPhone"] = "Fiktive freigegebene Telefonnummer im Testformat.",
            ["organizationKey"] = "Stabile UUID des Unternehmens in der Quelle.",
            ["siteKey"] = "Stabile UUID des Standorts.",
            ["recordKey"] = "UUID der unveränderlichen Erfassung.",
            ["sourceReference"] = "Herkunftsnachweis; kein automatischer Abruf.",
            ["regionCode"] = "Kennung des Suchgebiets.",
            ["sectorCode"] = "Kennung der Branche.",
            ["retentionDays"] = "Aufbewahrung und Freigabe in Tagen (1–90).",
            ["confirmSourceRights"] = "Bestätigung der konkreten Nutzungsrechte.",
            ["termsReference"] = "Dokumentation der geprüften Quellenrechte.",
            ["csv"] = "Kommagetrennte Daten mit fester Kopfzeile (maximal 50 Datensätze).",
            ["fromDate"] = "Erster deutscher Kalendertag des Verlaufs (einschließlich).",
            ["toDate"] = "Letzter deutscher Kalendertag des Verlaufs (einschließlich).",
            ["reportId"] = "Kennung des archivierten Monatsberichts.",
            ["financeId"] = "Kennung der monatlichen Standort-Finanzdaten.",
            ["finance"] = "Erfasste Standortfinanzen; null, solange noch keine Aufstellung vorhanden ist.",
            ["bonusId"] = "Kennung der Prämienberechnung.",
            ["notificationId"] = "Kennung der eigenen Benachrichtigung.",
            ["emailEnabled"] = "Monatsberichte zusätzlich per E-Mail erhalten (true) oder nur im Programm (false).",
            ["complaintId"] = "Kennung der Reklamation.",
            ["inspectionId"] = "Kennung der monatlichen Büroprüfung.",
            ["itemId"] = "Kennung des Prüfbereichs.",
            ["needsAttention"] = "Überfällige Antworten oder offene Kontrollbesuche filtern.",
            ["urgent"] = "Dringend: telefonisch melden, nicht als normale Reklamation erfassen.",
            ["condition"] = "0 = Gut, 1 = Handlungsbedarf, 2 = Dringend.",
            ["base64Image"] = "Base64-kodiertes JPEG, PNG oder WebP (maximal 1 MB).",
            ["observation"] = "Beobachtung während des Kontrollbesuchs.",
            ["recommendation"] = "Empfehlung zur Verbesserung.",
            ["note"] = "Notiz zur Bearbeitung beziehungsweise zum Kontrollbesuch.",
            ["kind"] = "0 = Wochenbewertung, 1 = Monatsbewertung.",
            ["periodStart"] = "Erster Tag des abgeschlossenen Bewertungszeitraums (Montag oder Monatserster).",
            ["periodEnd"] = "Letzter Tag des Bewertungszeitraums.",
            ["stars"] = "Gesamtbewertung von 1 bis 5 Sternen.",
            ["cleanlinessStars"] = "Sauberkeit, 1 bis 5 Sterne (monatlich).",
            ["thoroughnessStars"] = "Gründlichkeit, 1 bis 5 Sterne (monatlich).",
            ["checklistStars"] = "Erfüllung der vereinbarten Checkliste, 1 bis 5 Sterne (monatlich).",
            ["comment"] = "Interner Kommentar zur Reinigungsqualität.",
            ["consentToPublish"] = "Ausdrückliche Einwilligung zur anonymen Veröffentlichung (nur monatlich).",
            ["publicComment"] = "Separater, zur Veröffentlichung bestimmter Kommentar ohne personenbezogene Daten.",
            ["publication"] = "0 = Privat, 1 = Prüfung ausstehend, 2 = Veröffentlicht, 3 = Ausgeblendet.",
            ["evaluationId"] = "Numerische Kennung der Standortbewertung.",
            ["publish"] = "Freigeben (true) oder ausblenden bzw. Einwilligung zurückziehen (false).",
            ["id"] = "Eindeutige Kennung des Datensatzes.",
            ["userId"] = "Kennung des Benutzerkontos (GUID).",
            ["employeeUserId"] = "Kennung des Mitarbeiterkontos (GUID).",
            ["employeeName"] = "Name des Mitarbeiters.",
            ["planId"] = "Numerische Kennung des Reinigungsplans.",
            ["basedOnPlanId"] = "Kennung der zuletzt genehmigten Version für eine Änderungsanfrage.",
            ["revision"] = "Aktuelle Revision des Entwurfs zum Schutz vor gleichzeitigen Änderungen.",
            ["version"] = "Fortlaufende Version des Reinigungsplans.",
            ["workdays"] = "Arbeitstage: 1 = Montag bis 7 = Sonntag.",
            ["deadline"] = "Optionale vereinbarte Endzeit in deutscher Ortszeit.",
            ["effectiveFrom"] = "Gültigkeitsbeginn der genehmigten Version einschließlich.",
            ["frequency"] = "0 = täglich, 1 = wöchentlich, 2 = monatlich.",
            ["day"] = "Wochentag (1–7) oder Monatstag (1–28); täglich leer.",
            ["area"] = "Reinigungsbereich, beispielsweise Büroräume.",
            ["workDate"] = "Kalendertag der Reinigung in deutscher Ortszeit.",
            ["executionId"] = "Kennung der tatsächlichen Reinigung.",
            ["checkId"] = "Kennung der Aufgabe in der begonnenen Reinigung.",
            ["planItemId"] = "Kennung der Aufgabe in der genehmigten Version.",
            ["isDone"] = "Aufgabe erledigt (true) oder eigene Bestätigung zurücknehmen (false).",
            ["confirmed"] = "Persönliche Bestätigung der Reinigung (true).",
            ["completedOnTime"] = "Pünktlich abgeschlossen; ohne Endzeit leer.",
            ["assignmentId"] = "Numerische Kennung der Mitarbeiterzuordnung.",
            ["assignmentType"] = "0 = Stammkraft, 1 = Vertretung.",
            ["onDate"] = "Stichtag der Zuordnung, einschließlich Start- und Enddatum.",
            ["companyName"] = "Name des Unternehmens.",
            ["companyId"] = "Numerische Kennung des Unternehmens.",
            ["customerUserId"] = "Kennung des Kundenkontos (GUID).",
            ["companyCustomerId"] = "Numerische Kennung der Kundenzuordnung zum Unternehmen, nicht die Konto-ID.",
            ["locationId"] = "Numerische Kennung des Reinigungsstandorts.",
            ["contractId"] = "Numerische Kennung des Vertrags.",
            ["contractLocationId"] = "Numerische Kennung der Standortzuordnung zum Vertrag.",
            ["contractMonthId"] = "Numerische Kennung des Vertragsmonats.",
            ["categoryId"] = "Numerische Kennung der Produktkategorie.",
            ["productId"] = "Numerische Kennung des Produkts.",
            ["name"] = "Name oder Bezeichnung.",
            ["userName"] = "Benutzername.",
            ["email"] = "E-Mail-Adresse.",
            ["phone"] = "Telefonnummer.",
            ["password"] = "Passwort.",
            ["confirmPassword"] = "Passwortbestätigung.",
            ["token"] = "Sicherheitsschlüssel aus dem entsprechenden Bestätigungslink.",
            ["role"] = "Benutzerrolle: Customer = Kunde, Employee = Mitarbeiter, Admin = Administrator, SuperAdmin = Hauptadministrator. Die technischen Rollenwerte bleiben unverändert.",
            ["emailConfirmed"] = "Gibt an, ob die E-Mail-Adresse bestätigt wurde.",
            ["isApproved"] = "Gibt an, ob das Benutzerkonto freigegeben wurde.",
            ["street"] = "Straße.",
            ["houseNumber"] = "Hausnummer.",
            ["zipCode"] = "Postleitzahl.",
            ["city"] = "Ort.",
            ["areaInSquareMeters"] = "Fläche in Quadratmetern.",
            ["isActive"] = "Aktiv (true) oder inaktiv (false).",
            ["createdAtUtc"] = "Erstellungszeitpunkt in koordinierter Weltzeit (UTC).",
            ["grantedAtUtc"] = "Zeitpunkt der Berechtigungsvergabe (UTC).",
            ["closedAtUtc"] = "Zeitpunkt des Monatsabschlusses (UTC).",
            ["closedByUserId"] = "Kennung des Benutzerkontos, das den Monat abgeschlossen hat.",
            ["contractNumber"] = "Eindeutige Vertragsnummer.",
            ["startDate"] = "Beginn der vereinbarten Laufzeit.",
            ["actualEndDate"] = "Letzter tatsächlicher Vertragstag bei Vertragsende; bei nicht aktiviertem Entwurf leer.",
            ["excusedAtUtc"] = "Zeitpunkt der administrativen Entschuldigung (UTC).",
            ["excuseReason"] = "Begründung der Entschuldigung; nur für Administratoren sichtbar.",
            ["endDate"] = "Ende der vereinbarten Laufzeit; optional, wenn kein Enddatum festgelegt wurde.",
            ["currency"] = "Währung, beispielsweise EUR.",
            ["status"] = "Aktueller Status des Datensatzes.",
            ["customerCount"] = "Anzahl zugeordneter Kunden.",
            ["locationCount"] = "Anzahl zugeordneter Standorte.",
            ["locationName"] = "Name des Reinigungsstandorts.",
            ["agreedMonthlyRevenue"] = "Vereinbarter monatlicher Nettoerlös des Standorts in Euro.",
            ["month"] = "Abrechnungsmonat, angegeben als erster Kalendertag des Monats.",
            ["revenueNet"] = "Nettoerlös in Euro.",
            ["employeeCosts"] = "Lohnkosten der Mitarbeiter in Euro.",
            ["employerCosts"] = "Arbeitgeberkosten in Euro.",
            ["materialCosts"] = "Materialkosten in Euro.",
            ["transportCosts"] = "Fahrtkosten in Euro.",
            ["otherAllocatedCosts"] = "Sonstige zugeordnete Kosten in Euro.",
            ["totalCosts"] = "Gesamtkosten in Euro.",
            ["profitBeforeBonusAndTaxes"] = "Gewinn vor Prämie und Steuern in Euro.",
            ["maximumBonus"] = "Höchstprämie: je Standort 20 Prozent des positiven Gewinns vor Prämie und Steuern, auf Cent abgerundet; Verluste anderer Standorte werden nicht verrechnet.",
            ["recordedLocationCount"] = "Anzahl bereits erfasster Standortfinanzen.",
            ["missingLocationCount"] = "Anzahl noch fehlender Standortaufstellungen.",
            ["suggestedMonthlyRevenue"] = "Vereinbarter Monatsumsatz als unverbindlicher Vorschlag bei offenem Finanzmonat.",
            ["description"] = "Beschreibung.",
            ["newPrice"] = "Aktueller Produktpreis.",
            ["price"] = "Preis.",
            ["categoryName"] = "Name der Produktkategorie.",
            ["photo"] = "Optionale Bilddateien zum Hochladen.",
            ["photos"] = "Produktbilder.",
            ["imageName"] = "Name der Bilddatei.",
            ["image"] = "Produktbild.",
            ["quantity"] = "Menge.",
            ["items"] = "Positionen des Warenkorbs.",
            ["pageNumber"] = "Seitennummer.",
            ["pageSize"] = "Anzahl der Einträge pro Seite.",
            ["search"] = "Suchbegriff zur Filterung der Ergebnisse.",
            ["sort"] = "Sortierreihenfolge.",
            ["totalCount"] = "Gesamtzahl der gefundenen Einträge.",
            ["data"] = "Datensätze der aktuellen Seite.",
            ["statusCode"] = "Numerischer HTTP- oder Ergebnisstatus.",
            ["statusMessage"] = "Textmeldung zum Ergebnis.",
            ["traceId"] = "Kennung zur Nachverfolgung der Anfrage.",
            ["csrfToken"] = "CSRF-Anfragetoken.",
            ["success"] = "Gibt an, ob die Verarbeitung erfolgreich war.",
            ["errorMessage"] = "Fehlermeldung.",
            ["from"] = "Absender.",
            ["to"] = "Empfänger.",
            ["subject"] = "Betreff.",
            ["content"] = "Nachrichteninhalt.",
            ["receivedAt"] = "Empfangszeitpunkt.",
            ["isAnalyzed"] = "Gibt an, ob die Nachricht ausgewertet wurde.",
            ["category"] = "Kategorie.",
            ["summery"] = "Zusammenfassung."
        };

    private static readonly IReadOnlyDictionary<string, string> SchemaTitles =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["MarketImportRequest"] = "Wettbewerberimport",
            ["MarketImportRow"] = "Geschäftsdaten mit Herkunft",
            ["MarketCsvRequest"] = "CSV-Import",
            ["MarketPolicyRequest"] = "Quellenfreigabe",
            ["MarketCompetitorStatus"] = "Wettbewerberstatus",
            ["MarketAiRequest"] = "Synthetische KI-Testanfrage",
            ["LoginDTO"] = "Anmeldedaten",
            ["RegisterDTO"] = "Registrierungsdaten",
            ["ActiveAcountDTO"] = "E-Mail-Bestätigung",
            ["AcceptInvitationDTO"] = "Einladungsannahme",
            ["ForgotPasswordDTO"] = "Anfrage zum Zurücksetzen des Passworts",
            ["ResetPasswordDTO"] = "Neues Passwort",
            ["AssignRoleDTO"] = "Rollenzuweisung",
            ["ApproveUserDTO"] = "Kontofreigabe",
            ["CreateUserDTO"] = "Neues Benutzerkonto",
            ["UserManagementDTO"] = "Benutzerkonto",
            ["CategoryDTO"] = "Produktkategorie",
            ["UpdateCategoryDTO"] = "Produktkategorie bearbeiten",
            ["ProductDTO"] = "Produkt",
            ["AddProductDTO"] = "Neues Produkt",
            ["UpdateProductDTO"] = "Produkt bearbeiten",
            ["PhotoDTO"] = "Produktbild",
            ["UpdateBasketDTO"] = "Warenkorbdaten",
            ["BasketUpdateItemDTO"] = "Warenkorbposition",
            ["CompanyDTO"] = "Unternehmen",
            ["CompanyWriteDTO"] = "Unternehmensdaten",
            ["CompanyListItemDTO"] = "Unternehmensübersicht",
            ["CompanyCustomerDTO"] = "Unternehmenskunde",
            ["LinkCompanyCustomerDTO"] = "Kundenzuordnung",
            ["SetCompanyStatusDTO"] = "Unternehmensstatus",
            ["CleaningLocationDTO"] = "Reinigungsstandort",
            ["CleaningLocationListItemDTO"] = "Standortübersicht",
            ["CleaningLocationWriteDTO"] = "Standortdaten",
            ["SetLocationStatusDTO"] = "Standortstatus",
            ["CustomerLocationAccessDTO"] = "Kundenzugriff auf Standort",
            ["GrantCustomerLocationAccessDTO"] = "Standortberechtigung",
            ["EmployeeLookupDTO"] = "Mitarbeiterauswahl",
            ["EmployeeAssignmentDTO"] = "Mitarbeiterzuordnung",
            ["EmployeeAssignmentCreateDTO"] = "Neue Mitarbeiterzuordnung",
            ["EndEmployeeAssignmentDTO"] = "Mitarbeiterzuordnung beenden",
            ["EmployeeAssignmentType"] = "Zuordnungsart",
            ["CleaningPlanWriteDTO"] = "Reinigungsplan bearbeiten",
            ["CleaningPlanItemWriteDTO"] = "Reinigungsaufgabe",
            ["CleaningPlanApprovalDTO"] = "Reinigungsplan genehmigen",
            ["CleaningFrequency"] = "Reinigungsintervall",
            ["ComplaintCreateDTO"] = "Reklamation erfassen",
            ["ComplaintUpdateDTO"] = "Reklamationsstatus",
            ["ComplaintAssignmentDTO"] = "Mitarbeiterzuordnung",
            ["ComplaintVisitDTO"] = "Kontrollbesuch",
            ["ComplaintPageParams"] = "Reklamationsfilter",
            ["OfficeInspectionWriteDTO"] = "Monatliche Büroprüfung",
            ["OfficeInspectionItemWriteDTO"] = "Prüfbereich",
            ["OfficePhotoDTO"] = "Privates Foto",
            ["EvaluationKind"] = "Bewertungsintervall",
            ["EvaluationWriteDTO"] = "Bewertung abgeben",
            ["EvaluationPageParams"] = "Bewertungsübersicht",
            ["EvaluationScheduleParams"] = "Bewertungszeitraum",
            ["EvaluationPublicationDTO"] = "Veröffentlichungsentscheidung",
            ["CleaningCheckWriteDTO"] = "Aufgabe bestätigen",
            ["CleaningExcuseDTO"] = "Fehlende Teilnahme begründet entschuldigen",
            ["CleaningSignatureDTO"] = "Persönliche Reinigungsbestätigung",
            ["AccessibleLocationDTO"] = "Berechtigter Reinigungsstandort",
            ["DailyCleaningDTO"] = "Tagescheckliste",
            ["CleaningWorkflowPageParams"] = "Standortfilter",
            ["ContractDTO"] = "Vertrag",
            ["ContractListItemDTO"] = "Vertragsübersicht",
            ["ContractWriteDTO"] = "Vertragsdaten",
            ["ContractLocationDTO"] = "Vertragsstandort",
            ["ContractLocationCreateDTO"] = "Neue Standortzuordnung zum Vertrag",
            ["ContractLocationWriteDTO"] = "Vertragsstandortdaten",
            ["ContractMonthDTO"] = "Vertragsmonat",
            ["ContractMonthCreateDTO"] = "Neuer Vertragsmonat",
            ["ContractMonthLocationDTO"] = "Vertragsstandort im Finanzmonat",
            ["ContractLocationMonthDTO"] = "Monatliche Standortfinanzen",
            ["ContractLocationMonthWriteDTO"] = "Monatliche Finanzdaten",
            ["SetContractStatusDTO"] = "Vertragsstatus ändern",
            ["ContractStatus"] = "Vertragsstatus",
            ["ContractMonthStatus"] = "Status des Vertragsmonats",
            ["IncomingEmailDTO"] = "Eingegangene E-Mail",
            ["ResponseAPI"] = "Ergebnis der Anfrage",
            ["ProblemDetails"] = "Fehlerdetails",
            ["ValidationProblemDetails"] = "Validierungsfehler"
        };

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (operation.Parameters is not null)
        {
            foreach (var parameter in operation.Parameters)
            {
                if (Fields.TryGetValue(parameter.Name, out var description) &&
                    string.IsNullOrWhiteSpace(parameter.Description))
                {
                    parameter.Description = description;
                }
            }
        }

        if (operation.RequestBody is not null &&
            string.IsNullOrWhiteSpace(operation.RequestBody.Description))
        {
            operation.RequestBody.Description = "Daten für diese Anfrage.";
        }

        foreach (var response in operation.Responses)
        {
            response.Value.Description = response.Key switch
            {
                "200" => "Erfolgreich verarbeitet",
                "201" => "Ressource erstellt",
                "202" => "Anfrage angenommen",
                "204" => "Erfolgreich, ohne Antwortinhalt",
                "307" => "Vorübergehende Weiterleitung",
                "400" => "Ungültige Anfrage",
                "401" => "Anmeldung erforderlich",
                "403" => "Zugriff verweigert",
                "404" => "Ressource nicht gefunden",
                "405" => "HTTP-Methode nicht erlaubt",
                "409" => "Konflikt mit dem aktuellen Datenbestand",
                "413" => "Anfrage zu groß",
                "415" => "Medientyp nicht unterstützt",
                "422" => "Daten können nicht verarbeitet werden",
                "429" => "Zu viele Anfragen",
                "500" => "Interner Serverfehler",
                "503" => "Dienst nicht verfügbar",
                "default" => "Sonstige Antwort",
                _ => "HTTP-Antwort " + response.Key
            };
        }
    }

    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (SchemaTitles.TryGetValue(context.Type.Name, out var title))
        {
            schema.Title = title;
        }

        if (context.Type.Name == "EvaluationKind")
        {
            schema.Description = "0 = wöchentlich, 1 = monatlich.";
        }
        else if (context.Type.Name == "CleaningFrequency")
        {
            schema.Description = "0 = täglich, 1 = wöchentlich, 2 = monatlich.";
        }
        else if (context.Type.Name == "EmployeeAssignmentType")
        {
            schema.Description = "0 = Stammkraft, 1 = Vertretung.";
        }
        else if (context.Type.Name == "ContractStatus")
        {
            schema.Description = "0 = Entwurf, 1 = Aktiv, 2 = Abgelaufen, 3 = Gekündigt.";
        }
        else if (context.Type.Name == "ContractMonthStatus")
        {
            schema.Description = "0 = Offen, 1 = Abgeschlossen.";
        }

        if (schema.Properties is null)
        {
            return;
        }

        foreach (var property in schema.Properties)
        {
            if (Fields.TryGetValue(property.Key, out var description) &&
                property.Value.Reference is null &&
                string.IsNullOrWhiteSpace(property.Value.Description))
            {
                property.Value.Description = description;
            }
        }
    }
}
