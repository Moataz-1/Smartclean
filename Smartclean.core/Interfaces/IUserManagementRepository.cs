using Smartclean.core.DTO;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Smartclean.core.Interfaces
{
    public interface IUserManagementRepository
    {
        Task<List<UserManagementDTO>>
            GetPendingUsersAsync();
    }
}