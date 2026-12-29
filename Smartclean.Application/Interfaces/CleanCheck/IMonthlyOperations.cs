using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.DTO;

namespace Smartclean.Application.Interfaces.CleanCheck;

public interface IMonthlyOperations
{
    Task<WorkflowResult> ReportsAsync(CleanCheckActor a,int companyId,EvaluationPageParams p,CancellationToken ct);
    Task<WorkflowResult> ReportAsync(CleanCheckActor a,int companyId,int id,bool pdf,CancellationToken ct);
    Task<WorkflowResult> CreateReportAsync(CleanCheckActor a,int companyId,int locationId,ReportMonthDTO d,CancellationToken ct);
    Task<WorkflowResult> PreferenceAsync(CleanCheckActor a,int companyId,bool? enabled,CancellationToken ct);
    Task<WorkflowResult> CreateBonusAsync(CleanCheckActor a,int companyId,int financeId,CancellationToken ct);
    Task<WorkflowResult> BonusAsync(CleanCheckActor a,int companyId,int id,CancellationToken ct);
    Task<WorkflowResult> ApproveBonusAsync(CleanCheckActor a,int companyId,int id,CancellationToken ct);
    Task<WorkflowResult> MyBonusesAsync(CleanCheckActor a,EvaluationPageParams p,CancellationToken ct);
    Task<WorkflowResult> NotificationsAsync(CleanCheckActor a,EvaluationPageParams p,CancellationToken ct);
    Task<WorkflowResult> MarkReadAsync(CleanCheckActor a,int id,CancellationToken ct);
}
public interface IReportMailSource
{
    Task<EmailDTO?> PrepareAsync(Guid jobId,string sender,CancellationToken ct);
}
