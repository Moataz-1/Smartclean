using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;

namespace Smartclean.Application.Services.CleanCheck;

public sealed class EmployeeAssignmentService(IEmployeeAssignmentRepository repository)
    : IEmployeeAssignmentService
{
    public Task<CompanyPage<EmployeeLookupDTO>> GetEligibleEmployeesAsync(EmployeeLookupParams parameters,
        CancellationToken cancellationToken = default)
        => repository.GetEligibleEmployeesAsync(parameters, cancellationToken);

    public Task<CompanyPage<EmployeeAssignmentDTO>?> GetForLocationAsync(int companyId,
        int locationId, EmployeeAssignmentParams parameters, CancellationToken cancellationToken = default)
        => repository.GetForLocationAsync(companyId, locationId, parameters, cancellationToken);

    public Task<CompanyPage<EmployeeAssignmentDTO>?> GetForEmployeeAsync(string employeeUserId,
        EmployeeAssignmentParams parameters, CancellationToken cancellationToken = default)
        => repository.GetForEmployeeAsync(employeeUserId, parameters, cancellationToken);

    public Task<EmployeeAssignmentDTO?> GetByIdAsync(int companyId, int locationId,
        int assignmentId, CancellationToken cancellationToken = default)
        => repository.GetByIdAsync(companyId, locationId, assignmentId, cancellationToken);

    public Task<EmployeeAssignmentResult> CreateAsync(int companyId, int locationId,
        EmployeeAssignmentCreateDTO dto, CancellationToken cancellationToken = default)
        => repository.CreateAsync(companyId, locationId, dto, cancellationToken);

    public Task<EmployeeAssignmentResult> EndAsync(int companyId, int locationId, int assignmentId,
        DateOnly? endDate, CancellationToken cancellationToken = default)
        => repository.EndAsync(companyId, locationId, assignmentId, endDate, cancellationToken);
}
