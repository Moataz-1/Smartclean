using Smartclean.Contracts.DTO.CleanCheck;

namespace Smartclean.Application.Interfaces.CleanCheck;

// The authenticated subject and role are supplied by the server, never by the client.
public sealed record CleanCheckActor(string UserId, string Role);
public sealed record WorkflowResult(int StatusCode, object? Data = null, string? Message = null);

public interface ICleaningWorkflow
{
    Task<WorkflowResult> GetLocationsAsync(CleanCheckActor actor, CleaningWorkflowPageParams parameters, CancellationToken ct);
    Task<WorkflowResult> GetLocationAsync(CleanCheckActor actor, int companyId, int locationId, DateOnly? onDate, CancellationToken ct);
    Task<WorkflowResult> GetWorkersAsync(CleanCheckActor actor, int companyId, int locationId, CleaningWorkflowPageParams parameters, CancellationToken ct);
    Task<WorkflowResult> GetPlansAsync(CleanCheckActor actor, int companyId, int locationId, CleaningWorkflowPageParams parameters, CancellationToken ct);
    Task<WorkflowResult> GetPlanAsync(CleanCheckActor actor, int companyId, int locationId, int planId, CancellationToken ct);
    Task<WorkflowResult> CreatePlanAsync(CleanCheckActor actor, int companyId, int locationId, CleaningPlanWriteDTO dto, CancellationToken ct);
    Task<WorkflowResult> UpdatePlanAsync(CleanCheckActor actor, int companyId, int locationId, int planId, CleaningPlanWriteDTO dto, CancellationToken ct);
    Task<WorkflowResult> ApprovePlanAsync(CleanCheckActor actor, int companyId, int locationId, int planId, CleaningPlanApprovalDTO dto, CancellationToken ct);
    Task<WorkflowResult> GetDailyAsync(CleanCheckActor actor, int companyId, int locationId, DateOnly? onDate, CancellationToken ct);
    Task<WorkflowResult> StartAsync(CleanCheckActor actor, int companyId, int locationId, CancellationToken ct);
    Task<WorkflowResult> CheckAsync(CleanCheckActor actor, int companyId, int locationId, int executionId, int checkId, CleaningCheckWriteDTO dto, CancellationToken ct);
    Task<WorkflowResult> ExcuseAsync(CleanCheckActor actor, int companyId, int locationId, int executionId, int participantId, CleaningExcuseDTO dto, CancellationToken ct);
    Task<WorkflowResult> SignAsync(CleanCheckActor actor, int companyId, int locationId, int executionId, CleaningSignatureDTO dto, CancellationToken ct);
}
