using Smartclean.Contracts.DTO;

namespace Smartclean.Application.Interfaces
{
    public interface IAuth
    {
        Task<string> RegisterAsync(RegisterDTO registerDTO);
        Task<LoginResultDTO> LoginAsync(LoginDTO loginDTO);
        Task SendEmailForForgetPassword(string email);
        Task<bool> ResetPasswort(ResetPasswordDTO resetPasswordDTO);
        Task<bool> ActiveAccount(ActiveAcountDTO activeAcountDTO);
        Task<bool> LogoutAsync(string userId);
    }
}

