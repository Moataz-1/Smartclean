using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Smartclean.Domain.Entities;

namespace Smartclean.infrastructure.Services.Tokens
{
    public class PasswordResetTokenProvider
        : DataProtectorTokenProvider<AppUser>
    {
        public const string ProviderName =
            "SmartcleanPasswordReset";

        public PasswordResetTokenProvider(
            IDataProtectionProvider dataProtectionProvider,
            IOptions<PasswordResetTokenProviderOptions> options,
            ILogger<DataProtectorTokenProvider<AppUser>> logger)
            : base(dataProtectionProvider, options, logger)
        {
        }
    }
}