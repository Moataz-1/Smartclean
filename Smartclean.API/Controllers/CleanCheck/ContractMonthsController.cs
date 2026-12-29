using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;

namespace Smartclean.API.Controllers.CleanCheck;

[Route("api/companies/{companyId:int:min(1)}/contracts/{contractId:int:min(1)}/months")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = Administrators)]
public sealed class ContractMonthsController(IContractFinanceWorkflow workflow) : CleanCheckControllerBase
{
    /// <summary>Finanzmonate eines Vertrags auflisten</summary>
    /// <remarks>**Deutsch**: Liefert Finanzmonate mit Einnahmen, Kosten, Gewinn vor Prämie und Steuern sowie der Summe der standortbezogenen Prämienobergrenzen. Nach offenem oder abgeschlossenem Status filterbar. Fehlende Standortaufstellungen sind erkennbar.</remarks>
    [HttpGet]
    [ProducesResponseType(typeof(ContractFinancePageDTO<ContractMonthDTO>), 200)]
    public async Task<IActionResult> List(int companyId, int contractId, [FromQuery] ContractMonthParams parameters, CancellationToken ct) =>
        Result(await workflow.ListAsync(Actor, companyId, contractId, parameters, ct));

    /// <summary>Finanzmonat eröffnen</summary>
    /// <remarks>**Deutsch**: Eröffnet einen Monat für einen wirksamen Vertrag mit mindestens einem im Monat enthaltenen Standort. Datum ist der Monatserste. Zukünftige Monate und doppelte Einträge werden abgelehnt.</remarks>
    [HttpPost]
    [ProducesResponseType(typeof(ContractMonthDTO), 201)]
    public async Task<IActionResult> Create(int companyId, int contractId, [FromBody] ContractMonthCreateDTO dto, CancellationToken ct)
    {
        var result = await workflow.CreateAsync(Actor, companyId, contractId, dto, ct);
        return result.StatusCode == 201 && result.Data is ContractMonthDTO month
            ? CreatedAtAction(nameof(Detail), new { companyId, contractId, contractMonthId = month.Id }, month)
            : Result(result);
    }

    /// <summary>Finanzübersicht eines Vertragsmonats anzeigen</summary>
    /// <remarks>**Deutsch**: Liefert die Summen aller erfassten Standorte, die Zahl der noch fehlenden Aufstellungen und den Abschlussstatus. Die Prämienobergrenze ist die Summe von jeweils 20 Prozent des positiven Standortgewinns, auf Cent abgerundet. Verluste anderer Standorte kürzen sie nicht.</remarks>
    [HttpGet("{contractMonthId:int:min(1)}")]
    [ProducesResponseType(typeof(ContractMonthDTO), 200)]
    public async Task<IActionResult> Detail(int companyId, int contractId, int contractMonthId, CancellationToken ct) =>
        Result(await workflow.DetailAsync(Actor, companyId, contractId, contractMonthId, ct));

    /// <summary>Standorte des Finanzmonats auflisten</summary>
    /// <remarks>**Deutsch**: Zeigt jeden enthaltenen Vertragsstandort, auch wenn noch keine Finanzdaten erfasst sind. Der vereinbarte Monatsumsatz ist im offenen Monat nur ein Vorschlag; anteilige Beträge bei Teilmonaten werden manuell erfasst. Abgeschlossene Monate zeigen ausschließlich archivierte Finanzaufstellungen.</remarks>
    [HttpGet("{contractMonthId:int:min(1)}/locations")]
    [ProducesResponseType(typeof(ContractFinancePageDTO<ContractMonthLocationDTO>), 200)]
    public async Task<IActionResult> ListLocations(int companyId, int contractId, int contractMonthId, [FromQuery] EvaluationPageParams parameters, CancellationToken ct) =>
        Result(await workflow.ListLocationsAsync(Actor, companyId, contractId, contractMonthId, parameters, ct));

    /// <summary>Finanzaufstellung eines Vertragsstandorts anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt die Finanzaufstellung und ihren Gewinn sowie die Prämienobergrenze. Ohne erfasste Beträge ist finance leer. contractLocationId bezeichnet die Zuordnung zum Vertrag, nicht die allgemeine Standortkennung.</remarks>
    [HttpGet("{contractMonthId:int:min(1)}/locations/{contractLocationId:int:min(1)}")]
    [ProducesResponseType(typeof(ContractMonthLocationDTO), 200)]
    public async Task<IActionResult> GetLocation(int companyId, int contractId, int contractMonthId, int contractLocationId, CancellationToken ct) =>
        Result(await workflow.GetLocationAsync(Actor, companyId, contractId, contractMonthId, contractLocationId, ct));

    /// <summary>Monatliche Einnahmen und Kosten eines Vertragsstandorts erfassen</summary>
    /// <remarks>**Deutsch**: Erfasst oder ersetzt sechs Geldbeträge in Euro. Alle Beträge sind erforderlich, nichtnegativ und haben höchstens zwei Nachkommastellen. Gewinn = Nettoumsatz abzüglich aller angegebenen Kosten vor Prämie und Steuern. Bei Verlust ist die Prämienobergrenze null. Nach Abschluss ist keine Änderung möglich.</remarks>
    [HttpPut("{contractMonthId:int:min(1)}/locations/{contractLocationId:int:min(1)}")]
    [ProducesResponseType(typeof(ContractLocationMonthDTO), 200)]
    [ProducesResponseType(typeof(ContractLocationMonthDTO), 201)]
    public async Task<IActionResult> SaveLocation(int companyId, int contractId, int contractMonthId, int contractLocationId,
        [FromBody] ContractLocationMonthWriteDTO dto, CancellationToken ct)
    {
        var result = await workflow.SaveLocationAsync(Actor, companyId, contractId, contractMonthId, contractLocationId, dto, ct);
        return result.StatusCode == 201
            ? CreatedAtAction(nameof(GetLocation), new { companyId, contractId, contractMonthId, contractLocationId }, result.Data)
            : Result(result);
    }

    /// <summary>Finanzmonat verbindlich abschließen</summary>
    /// <remarks>**Deutsch**: Schließt einen vergangenen Monat, wenn jeder wirksame Vertragsstandort vollständig erfasst ist. Speichert Abschlusszeitpunkt und ausführendes Konto. Erst danach kann die Standortprämie im zugehörigen Prämienablauf berechnet werden. Ein abgeschlossener Monat kann weder erneut abgeschlossen noch bearbeitet werden.</remarks>
    [HttpPut("{contractMonthId:int:min(1)}/close")]
    [ProducesResponseType(typeof(ContractMonthDTO), 200)]
    public async Task<IActionResult> Close(int companyId, int contractId, int contractMonthId, CancellationToken ct) =>
        Result(await workflow.CloseAsync(Actor, companyId, contractId, contractMonthId, ct));
}
