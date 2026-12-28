using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;

namespace Smartclean.API.Controllers.CleanCheck;

[Route("api/cleancheck")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AllRoles)]
public sealed class ComplaintsController(IQualityManagement quality) : CleanCheckControllerBase
{
    /// <summary>Reklamationen aller Standorte überwachen</summary>
    /// <remarks>**Deutsch**: Administratoren sehen statusgefilterte Reklamationen aller aktiven Standorte. needsAttention=true zeigt unbeantwortete überfällige Fälle und offene Kontrollbesuche.</remarks>
    [HttpGet("complaints")]
    [Authorize(Roles = Administrators)]
    public async Task<IActionResult> All([FromQuery] ComplaintPageParams p, CancellationToken ct) =>
        Result(await quality.ComplaintsAsync(Actor,0,0,p,ct));

    /// <summary>Reklamationen eines Standorts auflisten</summary>
    /// <remarks>**Deutsch**: Kunden sehen die Reklamationen ihrer Standorte; Mitarbeiter nur aktuell zugewiesene eigene Fälle. Antwortfrist, Antwortzeit und erforderlicher Kontrollbesuch sind ersichtlich. Keine öffentliche Veröffentlichung.</remarks>
    [HttpGet("companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/complaints")]
    public async Task<IActionResult> List(int companyId,int locationId,[FromQuery] ComplaintPageParams p,CancellationToken ct) =>
        Result(await quality.ComplaintsAsync(Actor,companyId,locationId,p,ct));

    /// <summary>Reklamation erfassen</summary>
    /// <remarks>**Deutsch**: Kunde oder Administrator erfasst eine normale Reklamation, wahlweise zu einer abgeschlossenen Reinigung. Dringende Probleme telefonisch melden. Sechs Arbeitsstunden Antwortfrist; gleicher Standort, gleiche Kategorie und gleicher normalisierter Titel innerhalb 30 Tagen lösen einen Kontrollbesuch aus.</remarks>
    [HttpPost("companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/complaints")]
    [Authorize(Roles = Planners)]
    public async Task<IActionResult> Create(int companyId,int locationId,[FromBody] ComplaintCreateDTO dto,CancellationToken ct) =>
        Result(await quality.CreateComplaintAsync(Actor,companyId,locationId,dto,ct));

    /// <summary>Verlauf einer Reklamation anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt die Zeitpunkte und Notizen der Statuswechsel, Zuordnungen und Kontrollbesuche chronologisch. Nur berechtigte Konten; keine privaten Kontokennungen.</remarks>
    [HttpGet("companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/complaints/{complaintId:int:min(1)}/history")]
    public async Task<IActionResult> History(int companyId,int locationId,int complaintId,[FromQuery] EvaluationPageParams p,CancellationToken ct) =>
        Result(await quality.ComplaintEventsAsync(Actor,companyId,locationId,complaintId,p,ct));

    /// <summary>Reklamationsstatus ändern</summary>
    /// <remarks>**Deutsch**: 0 Offen, 1 Bestätigt, 2 In Bearbeitung, 3 Gelöst, 4 Geschlossen, 5 Wiedereröffnet. Administrator bestätigt; zuständiger Mitarbeiter kann bearbeiten und lösen; Kunde kann gelöste Fälle schließen oder wiedereröffnen. Revision verhindert verlorene Änderungen.</remarks>
    [HttpPut("companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/complaints/{complaintId:int:min(1)}/status")]
    public async Task<IActionResult> StatusChange(int companyId,int locationId,int complaintId,[FromBody] ComplaintUpdateDTO dto,CancellationToken ct) =>
        Result(await quality.UpdateComplaintAsync(Actor,companyId,locationId,complaintId,dto,ct));

    /// <summary>Zuständigen Mitarbeiter einer Reklamation festlegen</summary>
    /// <remarks>**Deutsch**: Nur Administrator, nur aktuell zugeordneter freigegebener Mitarbeiter dieses Standorts. employeeUserId=null hebt die Zuordnung auf. Keine automatische Arbeitnehmerbenachrichtigung.</remarks>
    [HttpPut("companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/complaints/{complaintId:int:min(1)}/assignment")]
    [Authorize(Roles = Administrators)]
    public async Task<IActionResult> Assign(int companyId,int locationId,int complaintId,[FromBody] ComplaintAssignmentDTO dto,CancellationToken ct) =>
        Result(await quality.AssignComplaintAsync(Actor,companyId,locationId,complaintId,dto,ct));

    /// <summary>Erforderlichen Kontrollbesuch dokumentieren</summary>
    /// <remarks>**Deutsch**: Administrator bestätigt den persönlichen Kontrollbesuch bei einer wiederholten Reklamation mit einer Notiz. Der tatsächliche Zeitpunkt wird gespeichert; vor einem offenen Pflichtbesuch darf der Fall nicht geschlossen werden.</remarks>
    [HttpPut("companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/complaints/{complaintId:int:min(1)}/visit")]
    [Authorize(Roles = Administrators)]
    public async Task<IActionResult> Visit(int companyId,int locationId,int complaintId,[FromBody] ComplaintVisitDTO dto,CancellationToken ct) =>
        Result(await quality.CompleteVisitAsync(Actor,companyId,locationId,complaintId,dto,ct));
}

[Route("api/cleancheck/companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/office-inspections")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = Planners)]
public sealed class OfficeInspectionsController(IQualityManagement quality) : CleanCheckControllerBase
{
    /// <summary>Monatliche Büro-Zustandsprüfungen auflisten</summary>
    /// <remarks>**Deutsch**: Kunde und Administrator sehen die monatlichen vorbeugenden Büroprüfungen ihres berechtigten Standorts. Die Übersicht enthält keine Bilddaten.</remarks>
    [HttpGet]
    public async Task<IActionResult> List(int companyId,int locationId,[FromQuery] EvaluationPageParams p,CancellationToken ct) =>
        Result(await quality.InspectionsAsync(Actor,companyId,locationId,p,ct));

    /// <summary>Ergebnisse einer Büro-Zustandsprüfung anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt alle sechs Bereiche mit Zustand, Beobachtung, Empfehlung und Hinweis auf ein optionales Foto.</remarks>
    [HttpGet("{inspectionId:int:min(1)}")]
    public async Task<IActionResult> Detail(int companyId,int locationId,int inspectionId,CancellationToken ct) =>
        Result(await quality.InspectionAsync(Actor,companyId,locationId,inspectionId,ct));

    /// <summary>Monatliche Büro-Zustandsprüfung erfassen</summary>
    /// <remarks>**Deutsch**: Nur Administrator erfasst den tatsächlichen vorbeugenden Kontrollbesuch im laufenden deutschen Kalendermonat. Sechs Bereiche jeweils einmal: 0 Sanitär, 1 Küche, 2 Büro, 3 Boden, 4 Eingang, 5 Verbrauchsmaterial. Zustand: 0 Gut, 1 Handlungsbedarf, 2 Dringend.</remarks>
    [HttpPost]
    [Authorize(Roles = Administrators)]
    public async Task<IActionResult> Create(int companyId,int locationId,[FromBody] OfficeInspectionWriteDTO dto,CancellationToken ct) =>
        Result(await quality.CreateInspectionAsync(Actor,companyId,locationId,dto,ct));

    /// <summary>Optionales Foto zu einem Prüfbereich hinzufügen</summary>
    /// <remarks>**Deutsch**: Nur Administrator. Base64-kodiertes JPEG, PNG oder WebP bis 1 MB. Bild wird mit begrenzter Auflösung neu als JPEG ohne Metadaten gespeichert; höchstens ein Foto pro Bereich. Keine öffentlichen Dateipfade.</remarks>
    [HttpPost("{inspectionId:int:min(1)}/items/{itemId:int:min(1)}/photo")]
    [Authorize(Roles = Administrators)]
    [RequestSizeLimit(1500000)]
    public async Task<IActionResult> Upload(int companyId,int locationId,int inspectionId,int itemId,[FromBody] OfficePhotoDTO dto,CancellationToken ct)
    {
        var access = await quality.InspectionAsync(Actor,companyId,locationId,inspectionId,ct);
        if (access.StatusCode != 200) return Result(access);
        var jpeg = OfficePhotoSanitizer.Reencode(dto.Base64Image);
        return jpeg is null ? BadRequest(new ResponseAPI(400,"Ungültiges Bild oder Größenlimit überschritten")) :
            Result(await quality.AddPhotoAsync(Actor,companyId,locationId,inspectionId,itemId,jpeg,ct));
    }

    /// <summary>Privates Foto einer Büroprüfung abrufen</summary>
    /// <remarks>**Deutsch**: Authentifizierter Kunde des Standorts oder Administrator kann das neu kodierte JPEG abrufen. Keine öffentlichen URLs und keine personenbezogenen Dateinamen.</remarks>
    [HttpGet("{inspectionId:int:min(1)}/items/{itemId:int:min(1)}/photo")]
    public async Task<IActionResult> Photo(int companyId,int locationId,int inspectionId,int itemId,CancellationToken ct)
    {
        var result = await quality.PhotoAsync(Actor,companyId,locationId,inspectionId,itemId,ct);
        return result.Data is byte[] jpeg ? File(jpeg,"image/jpeg") : Result(result);
    }
}
