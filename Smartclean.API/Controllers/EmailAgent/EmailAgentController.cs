using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Smartclean.Contracts.DTO.EmailAgent;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Entities.EmailAgent;
using Smartclean.infrastructure.Services.EmailAgent;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace Smartclean.API.Controllers.EmailAgent;

[ApiController]
[Route("api/email-agent")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.SuperAdmin)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EmailAgentController(AgentWorkflow workflow, UserManager<AppUser> users, IConfiguration configuration) : ControllerBase
{
    private async Task<string?> ActorAsync()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(id)) return null;
        var user = await users.FindByIdAsync(id);
        return user is { IsApproved: true, EmailConfirmed: true } && await users.IsInRoleAsync(user, AppRoles.SuperAdmin)
            ? id : null;
    }
    private bool Enabled => configuration.GetValue<bool>("EmailAgent:Enabled");

    /// <summary>Nachrichten im E-Mail-Assistenten auflisten</summary>
    /// <remarks>**Deutsch**: Liefert gespeicherte Nachrichten seitenweise nach Status, Kategorie und Lesestatus. Greift nicht auf Gmail oder die KI zu.</remarks>
    [HttpGet("messages")]
    public async Task<ActionResult<MailPage>> List([FromQuery, Range(1, 10000)] int pageNumber = 1,
        [FromQuery, Range(1, 50)] int pageSize = 20, [FromQuery] AgentStage? stage = null,
        [FromQuery] MailCategory? category = null, [FromQuery] bool? unread = null, CancellationToken ct = default)
    {
        if (await ActorAsync() is null) return Forbid();
        if (!Enabled) return StatusCode(503);
        if ((stage.HasValue && !Enum.IsDefined(stage.Value)) || (category.HasValue && !Enum.IsDefined(category.Value))) return BadRequest();
        return Ok(await workflow.ListAsync(pageNumber, pageSize, stage, category, unread, ct));
    }

    /// <summary>Posteingang und Fristen im Überblick anzeigen</summary>
    /// <remarks>**Deutsch**: Zählt ungelesene Nachrichten, Freigaben, laufende Vorgänge, Fehler und ausstehende ausdrückliche Fristen. Vorschläge der KI zählen nicht als Fristen.</remarks>
    [HttpGet("dashboard")]
    public async Task<ActionResult<MailDashboard>> Dashboard(CancellationToken ct)
    {
        if (await ActorAsync() is null) return Forbid();
        if (!Enabled) return StatusCode(503);
        return Ok(await workflow.DashboardAsync(ct));
    }

    /// <summary>E-Mail, Analyse und Antwortentwurf anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt Originaltext, Anhangsstatus, Datenschutz-Prüftext, KI-Analyse und Entwurf. Die Texte sind nicht als HTML auszuführen.</remarks>
    [HttpGet("messages/{id:guid}")]
    public async Task<ActionResult<MailDetail>> Detail(Guid id, CancellationToken ct)
    {
        if (await ActorAsync() is null) return Forbid();
        if (!Enabled) return StatusCode(503);
        var detail = await workflow.GetAsync(id, ct);
        return detail is null ? NotFound() : Ok(detail);
    }

    /// <summary>Nachricht als gelesen markieren</summary>
    /// <remarks>**Deutsch**: Markiert die lokale Nachricht als gelesen; das Gmail-Postfach bleibt unverändert. Wiederholungen sind unschädlich.</remarks>
    [HttpPost("messages/{id:guid}/read")]
    public async Task<IActionResult> Read(Guid id, CancellationToken ct)
    {
        if (await ActorAsync() is null) return Forbid();
        if (!Enabled) return StatusCode(503);
        await workflow.MarkReadAsync(id, ct);
        return NoContent();
    }

    /// <summary>Geprüften Text zur externen KI-Analyse freigeben</summary>
    /// <remarks>**Deutsch**: Prüfen und gegebenenfalls personenbezogene Daten aus reviewText entfernen. Nur der ausdrücklich freigegebene Text dieser Revision wird verarbeitet. Ein Fehler oder eine veraltete Revision führt zu 409; keine automatische Übertragung von Originaldokumenten.</remarks>
    [HttpPost("messages/{id:guid}/approve-analysis")]
    public async Task<IActionResult> Approve(Guid id, ApproveMailInput input, CancellationToken ct)
    {
        var actor = await ActorAsync();
        if (actor is null) return Forbid();
        if (!Enabled) return StatusCode(503);
        return await workflow.ApproveAsync(id, input, actor, ct) ? Accepted() : Conflict(new { message = "Freigabe nicht möglich; Text, Konfiguration und Revision prüfen." });
    }

    /// <summary>Datenschutzprüfung erneut vorbereiten</summary>
    /// <remarks>**Deutsch**: Startet nach Korrektur der lokalen Konfiguration die Dokument- und Datenschutzvorbereitung erneut. Verwirft die alte Freigabe und sendet nichts an die KI.</remarks>
    [HttpPost("messages/{id:guid}/reprepare")]
    public async Task<IActionResult> Reprepare(Guid id, MailRevision input, CancellationToken ct)
    {
        if (await ActorAsync() is null) return Forbid();
        if (!Enabled) return StatusCode(503);
        return await workflow.ReprepareAsync(id, input.Revision, ct) ? Accepted() : Conflict();
    }

    /// <summary>Antwortentwurf bearbeiten</summary>
    /// <remarks>**Deutsch**: Speichert Betreff und reinen Nachrichtentext mit Revisionsprüfung. Versendet keine E-Mail.</remarks>
    [HttpPut("messages/{id:guid}/draft")]
    public async Task<IActionResult> Edit(Guid id, ReviseDraftInput input, CancellationToken ct)
    {
        if (await ActorAsync() is null) return Forbid();
        if (!Enabled) return StatusCode(503);
        return await workflow.EditDraftAsync(id, input, ct) ? NoContent() : Conflict();
    }

    /// <summary>Geprüften Antwortentwurf versenden</summary>
    /// <remarks>**Deutsch**: Versendet nur die ausdrücklich bestätigte aktuelle Revision an den ursprünglichen Absender. Bei unklarem SMTP-Ergebnis wird nicht automatisch erneut gesendet. Status im Detail prüfen.</remarks>
    [HttpPost("messages/{id:guid}/send")]
    public async Task<IActionResult> Send(Guid id, SendMailInput input, CancellationToken ct)
    {
        var actor = await ActorAsync();
        if (actor is null) return Forbid();
        if (!Enabled) return StatusCode(503);
        return await workflow.SendAsync(id, input, actor, ct) ? NoContent() : Conflict();
    }

    /// <summary>PDF-Anhang als Datei herunterladen</summary>
    /// <remarks>**Deutsch**: Lädt den privaten Anhang nur nach Berechtigungsprüfung, expliziter Downloadfreigabe und erfolgreicher lokaler Malwareprüfung als Datei herunter. Kein öffentlicher Web-Zugriff.</remarks>
    [HttpGet("messages/{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> Download(Guid id, Guid attachmentId, CancellationToken ct)
    {
        if (await ActorAsync() is null) return Forbid();
        if (!Enabled) return StatusCode(503);
        var result = await workflow.DownloadAsync(id, attachmentId, ct);
        return result is null ? NotFound() : File(result.Value.Content, "application/octet-stream", result.Value.Name);
    }

    /// <summary>Lokale Nachricht und zugehörige Daten löschen</summary>
    /// <remarks>**Deutsch**: Löscht Original, Anhänge, Analyse und Entwurf der aktuellen Revision aus Smartclean, nicht aus Gmail. Während einer laufenden Verarbeitung oder Zustellung nicht möglich. Aufbewahrungspflichten vor Löschung prüfen.</remarks>
    [HttpDelete("messages/{id:guid}")]
    public async Task<IActionResult> Remove(Guid id, [FromQuery, Range(0, int.MaxValue)] int revision, CancellationToken ct)
    {
        if (await ActorAsync() is null) return Forbid();
        if (!Enabled) return StatusCode(503);
        return await workflow.DeleteAsync(id, revision, ct) == 1 ? NoContent() : Conflict();
    }
}
