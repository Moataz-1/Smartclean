using Smartclean.Contracts.DTO;

namespace Smartclean.Application.Services
{
    public interface IEmailService
    {
        Task SendEmail(
            EmailDTO emailDTO,
            CancellationToken cancellationToken = default);
    }
}