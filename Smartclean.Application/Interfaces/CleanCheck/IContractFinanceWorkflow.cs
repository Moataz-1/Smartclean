using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;

namespace Smartclean.Application.Interfaces.CleanCheck;

public interface IContractFinanceWorkflow
{
    Task<WorkflowResult> ListAsync(CleanCheckActor actor, int companyId, int contractId, ContractMonthParams parameters, CancellationToken ct);
    Task<WorkflowResult> CreateAsync(CleanCheckActor actor, int companyId, int contractId, ContractMonthCreateDTO dto, CancellationToken ct);
    Task<WorkflowResult> DetailAsync(CleanCheckActor actor, int companyId, int contractId, int monthId, CancellationToken ct);
    Task<WorkflowResult> ListLocationsAsync(CleanCheckActor actor, int companyId, int contractId, int monthId, EvaluationPageParams parameters, CancellationToken ct);
    Task<WorkflowResult> GetLocationAsync(CleanCheckActor actor, int companyId, int contractId, int monthId, int linkId, CancellationToken ct);
    Task<WorkflowResult> SaveLocationAsync(CleanCheckActor actor, int companyId, int contractId, int monthId, int linkId, ContractLocationMonthWriteDTO dto, CancellationToken ct);
    Task<WorkflowResult> CloseAsync(CleanCheckActor actor, int companyId, int contractId, int monthId, CancellationToken ct);
}
