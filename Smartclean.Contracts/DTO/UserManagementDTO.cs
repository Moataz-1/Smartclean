namespace Smartclean.Contracts.DTO
{
    public class UserManagementDTO
    {
        public string Id { get; set; } = string.Empty;

        public string? Name { get; set; }

        public string? UserName { get; set; }

        public string? Email { get; set; }

        public bool EmailConfirmed { get; set; }

        public bool IsApproved { get; set; }
    }
}
