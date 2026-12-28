using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;

namespace Smartclean.Application.Interfaces.CleanCheck;

public enum EmployeeAssignmentStatus
{
    Success, InvalidData, LocationNotFound, EmployeeNotFound, AssignmentNotFound,
    CompanyInactive, LocationInactive, EmployeeNotEligible, Overlap, AlreadyEnded,
    ConcurrencyConflict
}

public sealed record EmployeeAssignmentResult(EmployeeAssignmentStatus Status, int? Id = null);

public interface IEmployeeAssignmentRepository
{
    Task<CompanyPage<EmployeeLookupDTO>> GetEligibleEmployeesAsync(EmployeeLookupParams parameters,
        CancellationToken cancellationToken = default);
    Task<CompanyPage<EmployeeAssignmentDTO>?> GetForLocationAsync(int companyId, int locationId,
        EmployeeAssignmentParams parameters, CancellationToken cancellationToken = default);
    Task<CompanyPage<EmployeeAssignmentDTO>?> GetForEmployeeAsync(string employeeUserId,
        EmployeeAssignmentParams parameters, CancellationToken cancellationToken = default);
    Task<EmployeeAssignmentDTO?> GetByIdAsync(int companyId, int locationId, int assignmentId,
        CancellationToken cancellationToken = default);
    Task<EmployeeAssignmentResult> CreateAsync(int companyId, int locationId,
        EmployeeAssignmentCreateDTO dto, CancellationToken cancellationToken = default);
    Task<EmployeeAssignmentResult> EndAsync(int companyId, int locationId, int assignmentId,
        DateOnly? endDate, CancellationToken cancellationToken = default);
}
