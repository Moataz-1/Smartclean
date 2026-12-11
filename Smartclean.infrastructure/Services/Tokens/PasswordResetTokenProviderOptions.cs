using Microsoft.AspNetCore.Identity;

namespace Smartclean.infrastructure.Services.Tokens
{
    public class PasswordResetTokenProviderOptions
        : DataProtectionTokenProviderOptions
    {
        public PasswordResetTokenProviderOptions()
        {
            Name = "Smartclean.PasswordReset.v1";

            TokenLifespan = TimeSpan.FromMinutes(30);
        }
    }
}