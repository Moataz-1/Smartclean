using Smartclean.Domain.Constants;

namespace Smartclean.API.Helper
{
    public static class AuthCookieHelper
    {
        public static CookieOptions CreateOptions()
        {
            return new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Path = "/",
                IsEssential = true
            };
        }

        public static CookieOptions CreateLoginOptions()
        {
            var options = CreateOptions();

            options.Expires = DateTimeOffset.UtcNow
                .Add(AuthenticationConstants.TokenLifetime);

            return options;
        }
    }
}