using Smartclean.core.Entities;
using System.Collections.Generic;

namespace Smartclean.core.Services
{
    public interface IGenerateToken
    {
        string GetAndCreateToken(
            AppUser user,
            IList<string> roles);
    }
}