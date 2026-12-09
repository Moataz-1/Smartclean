using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Smartclean.core.DTO;
using Smartclean.core.Entities;
using Smartclean.core.Interfaces;
using Smartclean.core.Services;
using Smartclean.core.Sharing;

namespace Smartclean.infrastructure.Repositories
{
    public class AuthRepository : IAuth
    {
        private readonly UserManager<AppUser> _userManager;
        private readonly IEmailService _emailService;
        private readonly SignInManager<AppUser> _signInManager;
        private readonly IGenerateToken _generateToken;
        private readonly IConfiguration _configuration;

        public AuthRepository(UserManager<AppUser> userManager,
            IEmailService emailService,
            SignInManager<AppUser> signInManager,
            IGenerateToken generateToken,
            IConfiguration configuration)
        {
            _userManager = userManager;
            _emailService = emailService;
            _signInManager = signInManager;
            _generateToken = generateToken;
            _configuration = configuration;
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
            string token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            await SendEmail(user.Email, token, "activ", "Active Acount", "Please active your E-Mail, Click on Button to Active");
            return "Registration successful";
        }

        public async Task SendEmail(string email, string code, string component, string subject, string message)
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

            if (!findUser.EmailConfirmed)
            {
                var passwordValid = await _userManager
                    .CheckPasswordAsync(findUser, loginDTO.Password);

                if (!passwordValid)
                {
                    return new LoginResultDTO
                    {
                        Success = false,
                        ErrorMessage = "Invalid email or password"
                    };
                }

                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage = "Please confirm your email first"
                };
            }

            var result = await _signInManager.PasswordSignInAsync(
                findUser,
                loginDTO.Password,
                true,
                false
            );

            if (!result.Succeeded)
            {
                return new LoginResultDTO
                {
                    Success = false,
                    ErrorMessage = "Login failed"
                };
            }

            return new LoginResultDTO
            {
                Success = true,
                Token = _generateToken.GetAndCreateToken(findUser)
            };
        }

        public async Task<bool> SendEmailForForgetPassword(string email)
        {
            var findUser = await _userManager.FindByEmailAsync(email);
            if (findUser == null)
                return false;

            string token = await _userManager.GeneratePasswordResetTokenAsync(findUser);
            await SendEmail(findUser.Email, token, "reset", "Reset Password", "Please reset your password, Click on Button to Reset");
            return true;
        }

        public async Task<string> ResetPasswort(ResetPasswordDTO resetPasswordDTO)
        {
            var findUser = await _userManager.FindByEmailAsync(resetPasswordDTO.Email);
            if (findUser == null)
                return "User not found";

            var result = await _userManager.ResetPasswordAsync(findUser, resetPasswordDTO.Token, resetPasswordDTO.Password);
            if (!result.Succeeded)
            {
                return result.Errors.ToList()[0].Description;
            }
            return "Password reset successful";
        }

        public async Task<bool> ActiveAccount(
    ActiveAcountDTO activeAcountDTO)
        {
            var findUser = await _userManager
                .FindByEmailAsync(activeAcountDTO.Email);

            if (findUser == null)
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
