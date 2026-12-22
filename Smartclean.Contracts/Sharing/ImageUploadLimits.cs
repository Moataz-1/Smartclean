namespace Smartclean.Contracts.Sharing
{
    public static class ImageUploadLimits
    {
        public const int MaxFiles = 5;

        public const long MaxFileBytes = 5L * 1024 * 1024;

        public const long MaxRequestBytes = 26L * 1024 * 1024;
    }
}