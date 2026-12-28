using Smartclean.Contracts.DTO.CleanCheck;

namespace Smartclean.Application.Interfaces.CleanCheck;

public interface IQualityManagement
{
    Task<WorkflowResult> ComplaintsAsync(CleanCheckActor a, int company, int location, ComplaintPageParams p, CancellationToken ct);
    Task<WorkflowResult> ComplaintEventsAsync(CleanCheckActor a, int company, int location, int id, EvaluationPageParams p, CancellationToken ct);
    Task<WorkflowResult> CreateComplaintAsync(CleanCheckActor a, int company, int location, ComplaintCreateDTO d, CancellationToken ct);
    Task<WorkflowResult> UpdateComplaintAsync(CleanCheckActor a, int company, int location, int id, ComplaintUpdateDTO d, CancellationToken ct);
    Task<WorkflowResult> AssignComplaintAsync(CleanCheckActor a, int company, int location, int id, ComplaintAssignmentDTO d, CancellationToken ct);
    Task<WorkflowResult> CompleteVisitAsync(CleanCheckActor a, int company, int location, int id, ComplaintVisitDTO d, CancellationToken ct);
    Task<WorkflowResult> InspectionsAsync(CleanCheckActor a, int company, int location, EvaluationPageParams p, CancellationToken ct);
    Task<WorkflowResult> InspectionAsync(CleanCheckActor a, int company, int location, int id, CancellationToken ct);
    Task<WorkflowResult> CreateInspectionAsync(CleanCheckActor a, int company, int location, OfficeInspectionWriteDTO d, CancellationToken ct);
    Task<WorkflowResult> AddPhotoAsync(CleanCheckActor a, int company, int location, int id, int item, byte[] jpeg, CancellationToken ct);
    Task<WorkflowResult> PhotoAsync(CleanCheckActor a, int company, int location, int id, int item, CancellationToken ct);
}
