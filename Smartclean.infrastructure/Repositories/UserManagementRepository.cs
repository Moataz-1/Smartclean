using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Smartclean.core.DTO;
using Smartclean.core.Entities;
using Smartclean.core.Interfaces;

namespace Smartclean.infrastructure.Repositories
{
    public class UserManagementRepository
        : IUserManagementRepository
    {
        private readonly UserManager<AppUser> _userManager;

        public UserManagementRepository(
            UserManager<AppUser> userManager)
        {
            _userManager = userManager;
        }

        public async Task<List<UserManagementDTO>>
            GetPendingUsersAsync()
        {
            return await _userManager.Users
                .AsNoTracking()
                .Where(user =>
                    user.EmailConfirmed &&
                    !user.IsApproved)
                .OrderBy(user => user.UserName)
                .Select(user => new UserManagementDTO
                {
                    Id = user.Id,
                    Name = user.Name,
                    UserName = user.UserName,
                    Email = user.Email,
                    EmailConfirmed = user.EmailConfirmed,
                    IsApproved = user.IsApproved
                })
                .ToListAsync();
        }
    }
}