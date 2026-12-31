using System.Globalization;
using Smartclean.Contracts.DTO.EmailAgent;
using Smartclean.Domain.Entities.EmailAgent;

namespace Smartclean.infrastructure.Services.EmailAgent;

public static class AnalysisValidation
{
    public static (MailCategory Category, MailPriority Priority, DateOnly? ExplicitDueDate) Validate(
        MailAnalysis a, string reviewedText)
    {
        if (a.Summary is not { Length: > 0 and <= 4000 } || a.Purpose is not { Length: > 0 and <= 2000 } ||
            a.DraftSubject is null || a.DraftSubject.Length > 250 || a.DraftSubject.Contains('\r') || a.DraftSubject.Contains('\n') ||
            a.DraftText is null || a.DraftText.Length > 10000 ||
            a.Facts is null || a.Facts.Length > 30 || a.Deadlines is null || a.Deadlines.Length > 10 ||
            !Enum.TryParse<MailCategory>(a.Category, false, out var category) || category.ToString() != a.Category ||
            !Enum.TryParse<MailPriority>(a.Priority, false, out var priority) || priority.ToString() != a.Priority)
            throw new InvalidDataException("Invalid AI analysis.");
        bool EvidenceExists(string evidence) =>
            !string.IsNullOrWhiteSpace(evidence) && evidence.Length <= 2000 && reviewedText.Contains(evidence, StringComparison.Ordinal);
        foreach (var fact in a.Facts)
            if (fact is null || fact.Value is not { Length: > 0 and <= 2000 } || !EvidenceExists(fact.Evidence))
                throw new InvalidDataException("Fact without verifiable evidence.");

        DateOnly? explicitDue = null;
        foreach (var deadline in a.Deadlines)
        {
            if (deadline is null || deadline.Evidence is null || deadline.Evidence.Length > 2000 ||
                !DateOnly.TryParseExact(deadline.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new InvalidDataException("Invalid deadline.");
            if (!deadline.IsExplicit) continue;
            // Relative dates or inferred dates remain suggestions; only an exact quoted calendar date can qualify.
            if (!EvidenceExists(deadline.Evidence) ||
                !new[] { "yyyy-MM-dd", "dd.MM.yyyy", "d.M.yyyy" }.Any(format =>
                    deadline.Evidence.Contains(date.ToString(format, CultureInfo.InvariantCulture), StringComparison.Ordinal)))
                throw new InvalidDataException("Explicit deadline not supported by source text.");
            if (explicitDue is null || date < explicitDue.Value) explicitDue = date;
        }
        return (category, priority, explicitDue);
    }
}
