namespace Smartclean.Contracts.DTO
{
    public class LoginResultDTO
    {
        public bool Success { get; set; }
        public string? Token { get; set; }
        public string? ErrorMessage { get; set; }
    }
}

