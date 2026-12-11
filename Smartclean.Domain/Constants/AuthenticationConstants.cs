namespace Smartclean.Domain.Constants
{
    public static class AuthenticationConstants
    {
        public const string CookieName =
            "__Host-Smartclean.Auth";

        public static readonly TimeSpan TokenLifetime =
            TimeSpan.FromHours(1);
    }
}