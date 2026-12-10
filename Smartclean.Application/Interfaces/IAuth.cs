using Smartclean.Contracts.DTO;

namespace Smartclean.Application.Interfaces
{
    public interface IAuth
    {
        Task<string> RegisterAsync(RegisterDTO registerDTO);
        Task<LoginResultDTO> LoginAsync(LoginDTO loginDTO);
        Task<bool> SendEmailForForgetPassword(string email);
        Task<string> ResetPasswort(ResetPasswordDTO resetPasswordDTO);
        Task<bool> ActiveAccount(ActiveAcountDTO activeAcountDTO);
    }
}

