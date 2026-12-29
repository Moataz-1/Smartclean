using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.CleanCheck;

public sealed class DashboardParams
{
    [Range(1,int.MaxValue)] public int? CompanyId { get; set; }
    [Range(1,10000)] public int PageNumber { get; set; } = 1;
    [Range(1,50)] public int PageSize { get; set; } = 20;
}

public sealed class AuditHistoryParams
{
    [Range(1,int.MaxValue)] public int? LocationId { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    [Range(1,10000)] public int PageNumber { get; set; } = 1;
    [Range(1,50)] public int PageSize { get; set; } = 20;
}
