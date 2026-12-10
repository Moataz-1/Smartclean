using Smartclean.Contracts.DTO;

namespace Smartclean.Application.Interfaces
{
    public interface IEmailReceiverService
    {
        Task<List<IncomingEmailDTO>> GetEmailAsync();
    }
}

