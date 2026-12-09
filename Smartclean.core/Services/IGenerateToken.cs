using Smartclean.core.Entities;

namespace Smartclean.core.Services
{
    public interface IGenerateToken
    {
        string GetAndCreateToken(
            AppUser user,
            IList<string> roles);
    }
}