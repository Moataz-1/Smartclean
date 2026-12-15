using Smartclean.Application.Services;
using Smartclean.Domain.Entities;

namespace Smartclean.Application.Interfaces
{
    public interface IEmailJobProcessor
    {
        Task<EmailJobResult> ProcessAsync(
            EmailJob job,
            CancellationToken cancellationToken = default);
    }
}