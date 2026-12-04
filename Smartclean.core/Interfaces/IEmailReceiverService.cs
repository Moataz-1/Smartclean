using Smartclean.core.DTO;

namespace Smartclean.core.Interfaces
{
    public interface IEmailReceiverService
    {
        Task<List<IncomingEmailDTO>> GetEmailAsync();
    }
}
