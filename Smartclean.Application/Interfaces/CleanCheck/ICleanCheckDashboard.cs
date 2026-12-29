using Smartclean.Contracts.DTO.CleanCheck;

namespace Smartclean.Application.Interfaces.CleanCheck;

public interface ICleanCheckDashboard
{
    Task<WorkflowResult> DashboardAsync(CleanCheckActor actor, DashboardParams parameters, CancellationToken ct);
    Task<WorkflowResult> HistoryAsync(CleanCheckActor actor, int companyId, AuditHistoryParams parameters, CancellationToken ct);
}
