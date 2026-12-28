namespace Smartclean.Application.Interfaces.CleanCheck
{
    public enum ContractOperationStatus
    {
        Success,
        InvalidData,

        CompanyNotFound,
        CompanyInactive,

        ContractNotFound,
        ContractNumberAlreadyExists,
        ContractNotEditable,
        ContractHasNoLocations,
        ContractHasFinancialHistory,
        InvalidStatusTransition,

        LocationNotFound,
        LocationInactive,
        LocationAlreadyLinked,
        ContractLocationNotFound,
        ContractLocationHasFinancialHistory,

        DatesOutsideContract,
        ConcurrencyConflict
    }

    public sealed record ContractOperationResult(
        ContractOperationStatus Status,
        int? Id = null
    );
}