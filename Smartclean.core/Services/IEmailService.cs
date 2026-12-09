using Smartclean.core.DTO;

namespace Smartclean.core.Services
{
    public interface IEmailService
    {
        Task SendEmail(EmailDTO emailDTO);
    }
}
