using Smartclean.Contracts.DTO.CleanCheck;

namespace Smartclean.Application.Interfaces.CleanCheck;

public interface IEvaluationWorkflow
{
    Task<WorkflowResult> ScheduleAsync(CleanCheckActor actor, EvaluationScheduleParams parameters, CancellationToken ct);
    Task<WorkflowResult> ListAsync(CleanCheckActor actor, int companyId, int locationId, EvaluationPageParams parameters, CancellationToken ct);
    Task<WorkflowResult> SubmitAsync(CleanCheckActor actor, int companyId, int locationId, EvaluationWriteDTO dto, CancellationToken ct);
    Task<WorkflowResult> PublicationAsync(CleanCheckActor actor, int companyId, int locationId, int evaluationId, EvaluationPublicationDTO dto, CancellationToken ct);
    Task<WorkflowResult> PublicAsync(EvaluationPageParams parameters, CancellationToken ct);
}
