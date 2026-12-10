using Smartclean.Domain.Enums;

namespace Smartclean.Contracts.DTO
{
    public record CreateUserResult(
        UserCreationStatus Status,
        string? UserId = null);
}
