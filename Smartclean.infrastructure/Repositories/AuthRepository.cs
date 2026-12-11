using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;
using Smartclean.Contracts.Sharing;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using StackExchange.Redis;

namespace Smartclean.infrastructure.Repositories
{
    public class AuthRepository : IAuth
    {
        private readonly UserManager<AppUser> _userManager;
        private readonly IEmailService _emailService;
        private readonly SignInManager<AppUser> _signInManager;
        private readonly IGenerateToken _generateToken;
        private readonly IConfiguration _configuration;
        private readonly IConnectionMultiplexer _redis;
        private readonly ILogger<AuthRepository> _logger;
        private static readonly TimeSpan PasswordResetCooldown =
            TimeSpan.FromMinutes(5);

        public AuthRepository(UserManager<AppUser> userManager,
            IEmailService emailService,
            SignInManager<AppUser> signInManager,
            IGenerateToken generateToken,
            IConfiguration configuration,
            IConnectionMultiplexer redis,
            ILogger<AuthRepository> logger)
        {
            _userManager = userManager;
            _emailService = emailService;
            _signInManager = signInManager;
            _generateToken = generateToken;
            _configuration = configuration;
            _redis = redis;
            _logger = logger;
        }
        public async Task<string> RegisterAsync(RegisterDTO registerDTO)
        {
            if (registerDTO == null)
                return null;

            if (await _userManager.FindByNameAsync(registerDTO.UserName) != null)
                return "Username already exists";

            if (await _userManager.FindByEmailAsync(registerDTO.Email) != null)
                return "Email already exists";

            AppUser user = new AppUser()
            {
                Name = registerDTO.Name,
                UserName = registerDTO.UserName,
                Email = registerDTO.Email
            };

            var result = await _userManager.CreateAsync(user, registerDTO.Password);
            if (!result.Succeeded)
            {
                return result.Errors.ToList()[0].Description;
            }
            await SendConfirmationEmailAsync(user);
            return "Registration successful";
        }

        public async Task SendEmail(string email,
            string code,
            string component,
            string subject,
            string message)
        {
            var frontendUrl = _configuration["AppSettings:FrontendBaseUrl"]
                ?? throw new InvalidOperationException(
                    "Frontend URL is missing");

            var componentUrl =
                $"{frontendUrl.TrimEnd('/')}/{component.TrimStart('/')}";

            var result = new EmailDTO(email, "Moatazyazan86@gmail.com", subject,
                EmailStringBody.send(email, code, componentUrl, message));
            await _emailService.SendEmail(result);
        }

        private async Task<bool> SendConfirmationEmailAsync(AppUser user)
        {
            var database = _redis.GetDatabase();

            var key = $"email-confirmation:{user.Id}";

            var allowed = await database.StringSetAsync(
                key,
                "1",
                expiry: TimeSpan.FromMinutes(5),
                when: When.NotExists
            );

            if (!allowed)
            {
                return false;
            }

            var token = await _userManager
                .GenerateEmailConfirmationTokenAsync(user);

            await SendEmail(
                user.Email!,
                token,
                "activ",
                "Activate Account",
                "Please confirm your email address"
            );

            return true;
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

                var emailSent = await SendConfirmationEmailAsync(findUser);
                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage = emailSent
                    ? "Please confirm your email. A new email was sent."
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

            try
            {
                var user = await _userManager
                    .FindByEmailAsync(email.Trim());

                if (user is null ||
                    !user.EmailConfirmed ||
                    !await _userManager.HasPasswordAsync(user))
                {
                    return;
                }

                var database = _redis.GetDatabase();

                var key = $"smartclean:password-reset:{user.Id}";

                var allowed = await database.StringSetAsync(
                    key,
                    "1",
                    expiry: PasswordResetCooldown,
                    when: When.NotExists);

                if (!allowed)
                {
                    return;
                }

                var token = await _userManager
                    .GeneratePasswordResetTokenAsync(user);

                var frontendUrl =
                    _configuration["AppSettings:FrontendBaseUrl"];

                if (!Uri.TryCreate(
                        frontendUrl,
                        UriKind.Absolute,
                        out var frontendUri) ||
                    frontendUri.Scheme != Uri.UriSchemeHttps ||
                    !string.IsNullOrEmpty(frontendUri.Query) ||
                    !string.IsNullOrEmpty(frontendUri.Fragment) ||
                    !string.IsNullOrEmpty(frontendUri.UserInfo))
                {
                    throw new InvalidOperationException(
                        "Invalid frontend URL configuration.");
                }

                var encodedEmail =
                    Uri.EscapeDataString(user.Email!);

                var encodedToken =
                    Uri.EscapeDataString(token);

                var resetUrl =
                    $"{frontendUri.AbsoluteUri.TrimEnd('/')}/reset" +
                    $"#email={encodedEmail}&token={encodedToken}";

                var emailDto = new EmailDTO(
                    user.Email!,
                    _configuration["EmailSettings:From"]
                        ?? throw new InvalidOperationException(
                            "Sender email is missing."),
                    "SmartClean – Passwort zurücksetzen",
                    PasswordResetEmailBody.Create(resetUrl));

                await _emailService.SendEmail(emailDto);
            }
            catch (Exception ex)
                when (ex is not OperationCanceledException)
            {
                _logger.LogError(
                    "Password reset request failed. Error type: {ErrorType}",
                    ex.GetType().Name);
            }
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

