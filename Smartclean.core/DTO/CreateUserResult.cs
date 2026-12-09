using Smartclean.core.Enums;

namespace Smartclean.core.DTO
{
    public record CreateUserResult(
        UserCreationStatus Status,
        string? UserId = null);
}