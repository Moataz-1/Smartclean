using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.infrastructure.Data;
using StackExchange.Redis;

namespace Smartclean.infrastructure.Repositories
{
    public class AuthRepository : IAuth
    {
        private readonly UserManager<AppUser> _userManager;

        private readonly SignInManager<AppUser> _signInManager;

        private readonly IGenerateToken _generateToken;

        private readonly IEmailQueueRepository _emailQueue;

        private readonly AppDbContext _context;

        private readonly IConnectionMultiplexer _redis;

        private readonly ILogger<AuthRepository>? _logger;

        public AuthRepository(
            UserManager<AppUser> userManager,
            SignInManager<AppUser> signInManager,
            IGenerateToken generateToken,
            IEmailQueueRepository emailQueue,
            AppDbContext context,
            IConnectionMultiplexer redis,
            ILogger<AuthRepository>? logger = null)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _generateToken = generateToken;
            _emailQueue = emailQueue;
            _context = context;
            _redis = redis;
            _logger = logger;
        }
        public async Task<string> RegisterAsync(RegisterDTO registerDTO)
        {
            if (registerDTO is null)
                return "Invalid registration data";

            if (await _userManager.FindByNameAsync(
                registerDTO.UserName) != null)
            {
                return "Username already exists";
            }

            if (await _userManager.FindByEmailAsync(
                registerDTO.Email) != null)
            {
                return "Email already exists";
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            var user = new AppUser
            {
                Name = registerDTO.Name,
                UserName = registerDTO.UserName,
                Email = registerDTO.Email,
                EmailConfirmed = false,
                IsApproved = false,
                LockoutEnabled = true
            };

            var result = await _userManager.CreateAsync(
                user, registerDTO.Password);

            if (!result.Succeeded)
            {
                return result.Errors.First().Description;
            }

            await _emailQueue.EnqueueEmailConfirmationAsync(user.Id);

            await transaction.CommitAsync();

            return "Registration successful";
        }

        private async Task<bool> SendConfirmationEmailAsync(
                        AppUser user)
        {
            var database = _redis.GetDatabase();

            var key = $"email-confirmation:{user.Id}";
            var result = await RedisCooldownEnqueue.TryEnqueueAsync(
                _context,
                database,
                key,
                TimeSpan.FromMinutes(5),
                () => _emailQueue.EnqueueEmailConfirmationAsync(user.Id),
                _logger);

            return result.Reserved;
        }



        public async Task<LoginResultDTO> LoginAsync(LoginDTO loginDTO)
        {
            if (loginDTO == null)
            {
                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage = "Invalid login data"
                };
            }

            var findUser = await _userManager
                .FindByEmailAsync(loginDTO.Email);

            if (findUser == null)
            {
                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage = "Invalid email or password"
                };
            }

            if (!await _userManager.HasPasswordAsync(findUser))
            {
                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage = "Invalid email or password"
                };
            }

            if (await _userManager.IsLockedOutAsync(findUser))
            {
                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage = "Invalid email or password"
                };
            }

            if (!findUser.EmailConfirmed)
            {
                var passwordValid = await _userManager
                    .CheckPasswordAsync(findUser, loginDTO.Password);

                if (!passwordValid)
                {
                    await _userManager.AccessFailedAsync(findUser);

                    return new LoginResultDTO
                    {
                        Success = false,
                        ErrorMessage = "Invalid email or password"
                    };
                }

                var resetResult = await _userManager
                .ResetAccessFailedCountAsync(findUser);

                if (!resetResult.Succeeded)
                {
                    return new LoginResultDTO
                    {
                        Success = false,
                        ErrorMessage = "Login failed"
                    };
                }

                var emailQueued = await SendConfirmationEmailAsync(findUser);

                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage = emailQueued
                        ? "Please confirm your email. A new email has been queued."
                        : "Please confirm your email or try again later."
                };
            }

            var result = await _signInManager.CheckPasswordSignInAsync(
                findUser,
                loginDTO.Password,
                lockoutOnFailure: true
             );

            if (!result.Succeeded)
            {
                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage = "Login failed"
                };
            }

            if (!findUser.IsApproved)
            {
                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage = "Your account is awaiting approval."
                };
            }

            var roles = await _userManager.GetRolesAsync(findUser);

            if (roles.Count != 1 ||
                !roles.Any(role =>
                    role == AppRoles.SuperAdmin ||
                    role == AppRoles.Admin ||
                    role == AppRoles.Employee ||
                    role == AppRoles.Customer))
            {
                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage =
                        "Invalid account role configuration."
                };
            }

            if (await _userManager.GetTwoFactorEnabledAsync(findUser))
            {
                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage = "Two-factor authentication is required."
                };
            }

            return new LoginResultDTO
            {
                Success = true,
                Token = _generateToken.GetAndCreateToken(findUser, roles)
            };
        }

        public async Task<bool> LogoutAsync(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                return false;
            }

            var user = await _userManager.FindByIdAsync(userId);

            if (user is null)
            {
                return false;
            }

            var result = await _userManager
                .UpdateSecurityStampAsync(user);

            return result.Succeeded;
        }

        public async Task SendEmailForForgetPassword(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                return;
            }
            await _emailQueue.EnqueuePasswordResetAsync(email.Trim());
        }

        public async Task<bool> ResetPasswort(
    ResetPasswordDTO resetPasswordDTO)
        {
            if (string.IsNullOrWhiteSpace(resetPasswordDTO.Email) ||
                string.IsNullOrWhiteSpace(resetPasswordDTO.Token) ||
                string.IsNullOrWhiteSpace(resetPasswordDTO.Password) ||
                resetPasswordDTO.Password != resetPasswordDTO.ConfirmPassword)
            {
                return false;
            }

            var user = await _userManager
                .FindByEmailAsync(resetPasswordDTO.Email.Trim());

            if (user is null ||
                !user.EmailConfirmed ||
                !await _userManager.HasPasswordAsync(user))
            {
                return false;
            }

            var result = await _userManager.ResetPasswordAsync(
                user,
                resetPasswordDTO.Token,
                resetPasswordDTO.Password);

            return result.Succeeded;
        }

        public async Task<bool> ActiveAccount(
            ActiveAcountDTO activeAcountDTO)
        {
            var findUser = await _userManager
                .FindByEmailAsync(activeAcountDTO.Email);

            if (findUser == null || !await _userManager.HasPasswordAsync(findUser))
            {
                return false;
            }

            var result = await _userManager.ConfirmEmailAsync(
                findUser,
                activeAcountDTO.Token
            );

            return result.Succeeded;
        }
    }
}

