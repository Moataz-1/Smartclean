using Smartclean.Contracts.DTO.EmailAgent;

namespace Smartclean.Application.Interfaces.EmailAgent;

public interface IEmailAnalysisProvider
{
    Task<MailAnalysis> AnalyzeAsync(string reviewedText, CancellationToken cancellationToken);
}
