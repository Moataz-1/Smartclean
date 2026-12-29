namespace Smartclean.Domain.Entities.CleanCheck;

public sealed class SiteMonthlyReport : BaseEntity
{
    public int CompanyId { get; set; }
    public int LocationId { get; set; }
    public CleaningLocation Location { get; set; } = null!;
    public DateOnly Month { get; set; }
    public required string SnapshotJson { get; set; }
    public required byte[] Pdf { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string? CreatedByUserId { get; set; }
}

public sealed class ReportEmailPreference : BaseEntity
{
    public int CompanyCustomerId { get; set; }
    public CompanyCustomer CompanyCustomer { get; set; } = null!;
    public bool Enabled { get; set; }
}

public sealed class ReportEmailDelivery : BaseEntity
{
    public int ReportId { get; set; }
    public SiteMonthlyReport Report { get; set; } = null!;
    public int CompanyCustomerId { get; set; }
    public CompanyCustomer CompanyCustomer { get; set; } = null!;
    public Guid JobId { get; set; }
}

public sealed class MonthlyBonus : BaseEntity
{
    public int FinanceId { get; set; }
    public ContractLocationMonth Finance { get; set; } = null!;
    public int ReportId { get; set; }
    public SiteMonthlyReport Report { get; set; } = null!;
    public long MaximumCents { get; set; }
    public long AwardedCents { get; set; }
    public int QualityBasisPoints { get; set; }
    public int ScheduledDays { get; set; }
    public int CompletedDays { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string? CreatedByUserId { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public string? ApprovedByUserId { get; set; }
    public ICollection<MonthlyBonusShare> Shares { get; set; } = new List<MonthlyBonusShare>();
}

public sealed class MonthlyBonusShare : BaseEntity
{
    public int BonusId { get; set; }
    public MonthlyBonus Bonus { get; set; } = null!;
    public int ParticipantId { get; set; }
    public CleaningExecutionParticipant Participant { get; set; } = null!;
    public long AmountCents { get; set; }
}

public sealed class CleanCheckNotification : BaseEntity
{
    public required string RecipientUserId { get; set; }
    public required string RecipientRole { get; set; }
    public int CompanyId { get; set; }
    public int LocationId { get; set; }
    public CleaningLocation Location { get; set; } = null!;
    public required string EventKey { get; set; }
    public required string Message { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ReadAtUtc { get; set; }
}
