namespace Smartclean.Application.Services
{
    public enum EmailJobResult
    {
        Sent = 0,
        Skipped = 1,
        RetryableFailure = 2,
        PermanentFailure = 3
    }
}