using Smartclean.Contracts.DTO;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.UnitTests;

public class AuthenticationDtoValidationTests
{
    [Fact]
    public void RegisterDto_AcceptsValidNameAndUsername()
    {
        var dto = new RegisterDTO
        {
            Name = "Max Müller",
            UserName = "max.mueller",
            Email = "test@example.invalid",
            Password = "Test1234!"
        };

        AssertValid(dto);
    }

    [Fact]
    public void CreateUserDto_AcceptsValidNameAndUsername()
    {
        var dto = new CreateUserDTO
        {
            Name = "Max Müller",
            UserName = "max.mueller",
            Email = "test@example.invalid",
            Role = "Employee"
        };

        AssertValid(dto);
    }

    [Fact]
    public void AcceptInvitationDto_AcceptsGuidUserId()
    {
        var dto = new AcceptInvitationDTO
        {
            UserId = Guid.NewGuid().ToString(),
            Token = "test-token",
            Password = "Test1234!",
            ConfirmPassword = "Test1234!"
        };

        AssertValid(dto);
    }

    private static void AssertValid(object dto)
    {
        var results = new List<ValidationResult>();

        var valid = Validator.TryValidateObject(
            dto,
            new ValidationContext(dto),
            results,
            validateAllProperties: true);

        Assert.True(
            valid,
            string.Join("; ", results.Select(r => r.ErrorMessage)));
    }
}