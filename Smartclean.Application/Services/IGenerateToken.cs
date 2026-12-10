using Smartclean.Domain.Entities;

namespace Smartclean.Application.Services
{
    public interface IGenerateToken
    {
        string GetAndCreateToken(
            AppUser user,
            IList<string> roles);
    }
}
