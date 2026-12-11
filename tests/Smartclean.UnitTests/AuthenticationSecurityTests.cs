using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Smartclean.API.Controllers;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.infrastructure.Services;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Smartclean.UnitTests;

public class AuthenticationSecurityTests
{
    private const string SigningSecret = "test-only-signing-key-with-at-least-64-characters-for-hmac-sha256";
    private const string Issuer = "https://smartclean.test";
    private const string Audience = "Smartclean.API";

    [Fact]
    public void GeneratedJwt_HasValidSignatureIssuerExpiryRoleAndAuthVersion()
    {
        var beforeGeneration = DateTime.UtcNow;
        var generator = new GenerateToken(CreateConfiguration());
        var token = generator.GetAndCreateToken(
            new AppUser
            {
                Id = "test-user",
                UserName = "test-user",
                Email = "test@example.invalid",
                SecurityStamp = "test-security-stamp"
            },
            [AppRoles.Employee]);
        var afterGeneration = DateTime.UtcNow;

        var handler = new JwtSecurityTokenHandler();
        var principal = handler.ValidateToken(
            token,
            new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(SigningSecret)),
                ValidateIssuer = true,
                ValidIssuer = Issuer,
                ValidateAudience = true,
                ValidAudience = Audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero,
                RoleClaimType = ClaimTypes.Role
            },
            out var validatedToken);

        var jwt = Assert.IsType<JwtSecurityToken>(
    validatedToken);

        Assert.Contains(Audience, jwt.Audiences);
        Assert.InRange(
            validatedToken.ValidTo,
            beforeGeneration.AddMinutes(59),
            afterGeneration.AddHours(1).AddSeconds(2));
        Assert.Equal(AppRoles.Employee, principal.FindFirst(ClaimTypes.Role)?.Value);

        var authVersion = principal.FindFirst("auth_version")?.Value;
        var expectedAuthVersion = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes("test-security-stamp")));
        Assert.Equal(expectedAuthVersion, authVersion);
    }

    [Fact]
    public void GeneratedJwt_RejectsModifiedSignature()
    {
        var generator = new GenerateToken(CreateConfiguration());
        var token = generator.GetAndCreateToken(
            new AppUser
            {
                Id = "test-user",
                UserName = "test-user",
                Email = "test@example.invalid",
                SecurityStamp = "test-security-stamp"
            },
            [AppRoles.Customer]);

        var segments = token.Split('.');
        var firstSignatureCharacter = segments[2][0];
        segments[2] = (firstSignatureCharacter == 'A' ? "B" : "A") + segments[2][1..];
        var modifiedToken = string.Join('.', segments);
        var handler = new JwtSecurityTokenHandler();

        Assert.ThrowsAny<SecurityTokenException>(() =>
            handler.ValidateToken(
                modifiedToken,
                new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(SigningSecret)),
                    ValidateIssuer = true,
                    ValidIssuer = Issuer,
                    ValidateAudience = true,
                    ValidAudience = Audience
                },
                out _));
    }

    [Fact]
    public void GeneratedJwt_RequiresSecurityStamp()
    {
        var generator = new GenerateToken(CreateConfiguration());

        Assert.Throws<InvalidOperationException>(() =>
            generator.GetAndCreateToken(
                new AppUser
                {
                    Id = "test-user",
                    UserName = "test-user",
                    Email = "test@example.invalid",
                    SecurityStamp = string.Empty
                },
                [AppRoles.Customer]));
    }

    [Fact]
    public void UserManagementController_DeclaresAdminAndSuperAdminAccess()
    {
        var authorization = Assert.Single(
            typeof(UserManagementController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>());

        Assert.Equal(
            $"{AppRoles.SuperAdmin},{AppRoles.Admin}",
            authorization.Roles);
    }

    [Fact]
    public void DeleteUserAction_RequiresSuperAdminInAdditionToControllerPolicy()
    {
        var method = typeof(UserManagementController)
            .GetMethod(nameof(UserManagementController.DeleteUser));
        Assert.NotNull(method);

        var authorization = Assert.Single(
            method!.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>());

        Assert.Equal(AppRoles.SuperAdmin, authorization.Roles);
    }

    [Fact]
    public void EmailController_DeclaresSuperAdminOnlyAccess()
    {
        var authorization = Assert.Single(
            typeof(EmailController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>());

        Assert.Equal(AppRoles.SuperAdmin, authorization.Roles);
    }

    private static IConfiguration CreateConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Token:Secret"] = SigningSecret,
                ["Token:Issuer"] = Issuer,
                ["Token:Audience"] = Audience
            })
            .Build();
}
