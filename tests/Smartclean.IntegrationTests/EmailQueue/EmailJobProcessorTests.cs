using MailKit.Net.Smtp;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Repositories;
using Smartclean.infrastructure.Services;
using Smartclean.IntegrationTests.Fixtures;
using System.Net;

namespace Smartclean.IntegrationTests.EmailQueue;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class EmailJobProcessorTests : PostgreSqlIntegrationTestBase
{
    public EmailJobProcessorTests(PostgreSqlDatabaseFixture database)
        : base(database)
    {
    }

    [Fact]
    public async Task PasswordReset_EligibleUserReceivesUsableSingleUseToken()
    {
        var user = await CreateUserAsync(role: AppRoles.Customer);
        var userId = user.Id;
        var userEmail = user.Email!;
        var job = new EmailJob
        {
            Type = EmailJobType.PasswordReset,
            RecipientEmail = userEmail
        };

        EmailJobResult result;
        using (var processingScope = CreateScope())
        {
            var processor = processingScope.ServiceProvider
                .GetRequiredService<EmailJobProcessor>();
            result = await processor.ProcessAsync(job, TestContext.Current.CancellationToken);
        }

        Assert.Equal(EmailJobResult.Sent, result);
        var email = Assert.Single(EmailService.Messages);
        Assert.Equal(userEmail, email.To);
        Assert.Contains("reset", email.Content, StringComparison.OrdinalIgnoreCase);

        var token = ExtractFragmentValue(email.Content, "token");
        using var validationScope = CreateScope();
        var userManager = validationScope.ServiceProvider
            .GetRequiredService<UserManager<AppUser>>();
        var validationUser = await userManager.FindByIdAsync(userId);
        Assert.NotNull(validationUser);

        var reset = await userManager.ResetPasswordAsync(
            validationUser!,
            token,
            "Changed!Password-123");
        var replay = await userManager.ResetPasswordAsync(
            validationUser!,
            token,
            "Another!Password-123");

        Assert.True(reset.Succeeded);
        Assert.False(replay.Succeeded);
    }

    [Fact]
    public async Task PasswordReset_NonexistentUserIsSkippedWithoutSending()
    {
        var result = await ProcessAsync(new EmailJob
        {
            Type = EmailJobType.PasswordReset,
            RecipientEmail = "missing@example.invalid"
        });

        Assert.Equal(EmailJobResult.Skipped, result);
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task PasswordReset_UnconfirmedUserIsSkipped()
    {
        var user = await CreateUserAsync(
            role: AppRoles.Customer,
            emailConfirmed: false);

        var result = await ProcessAsync(new EmailJob
        {
            Type = EmailJobType.PasswordReset,
            RecipientEmail = user.Email
        });

        Assert.Equal(EmailJobResult.Skipped, result);
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task PasswordReset_UserWithoutPasswordIsSkipped()
    {
        var user = await CreateUserAsync(
            role: AppRoles.Customer,
            withPassword: false);

        var result = await ProcessAsync(new EmailJob
        {
            Type = EmailJobType.PasswordReset,
            RecipientEmail = user.Email
        });

        Assert.Equal(EmailJobResult.Skipped, result);
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task PasswordReset_RequestOlderThanThirtyMinutesIsSkipped()
    {
        var result = await ProcessAsync(new EmailJob
        {
            Type = EmailJobType.PasswordReset,
            RecipientEmail = "old@example.invalid",
            CreatedAtUtc = DateTime.UtcNow.AddMinutes(-31)
        });

        Assert.Equal(EmailJobResult.Skipped, result);
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task PasswordReset_CooldownBlocksDifferentJobAndAllowsSameJob()
    {
        var user = await CreateUserAsync(role: AppRoles.Customer);
        var firstJob = new EmailJob
        {
            Id = Guid.NewGuid(),
            Type = EmailJobType.PasswordReset,
            RecipientEmail = user.Email
        };
        var conflictingJob = new EmailJob
        {
            Id = Guid.NewGuid(),
            Type = EmailJobType.PasswordReset,
            RecipientEmail = user.Email
        };

        var expectedCooldownKey = $"smartclean:password-reset:{user.Id}";
        Assert.Equal(EmailJobResult.Sent, await ProcessAsync(firstJob));
        Assert.Equal(expectedCooldownKey, Assert.Single(Redis.Keys));
        Assert.Equal(EmailJobResult.Sent, await ProcessAsync(firstJob));
        Assert.Equal(EmailJobResult.Skipped, await ProcessAsync(conflictingJob));

        Redis.Expire(expectedCooldownKey);
        Assert.Equal(EmailJobResult.Sent, await ProcessAsync(conflictingJob));
        Assert.Equal(expectedCooldownKey, Assert.Single(Redis.Keys));
        Assert.Equal(3, EmailService.Messages.Count);
    }

    [Fact]
    public async Task EmailConfirmation_ValidTokenConfirmsEmailWithoutAdminApproval()
    {
        var user = await CreateUserAsync(
            role: null,
            emailConfirmed: false,
            isApproved: false);
        var userId = user.Id;
        var result = await ProcessAsync(new EmailJob
        {
            Type = EmailJobType.EmailConfirmation,
            UserId = userId
        });

        Assert.Equal(EmailJobResult.Sent, result);
        Assert.Equal(
            $"smartclean:email-send:confirmation:{userId}",
            Assert.Single(Redis.Keys));
        var email = Assert.Single(EmailService.Messages);
        var token = ExtractQueryValue(email.Content, "token");

        using (var confirmationScope = CreateScope())
        {
            var confirmationUserManager = confirmationScope.ServiceProvider
                .GetRequiredService<UserManager<AppUser>>();
            var validationUser = await confirmationUserManager
                .FindByIdAsync(userId);
            Assert.NotNull(validationUser);

            var confirmation = await confirmationUserManager.ConfirmEmailAsync(
                validationUser!,
                token);
            Assert.True(confirmation.Succeeded);
        }

        using var persistenceScope = CreateScope();
        var persistenceUserManager = persistenceScope.ServiceProvider
            .GetRequiredService<UserManager<AppUser>>();
        var persisted = await persistenceUserManager.FindByIdAsync(userId);

        Assert.NotNull(persisted);
        Assert.True(persisted!.EmailConfirmed);
        Assert.False(persisted.IsApproved);
        Assert.Empty(await persistenceUserManager.GetRolesAsync(persisted));
    }

    [Fact]
    public async Task ActiveEmailConfirmationCooldown_DoesNotBlockPasswordResetAfterConfirmation()
    {
        var user = await CreateUserAsync(
            role: null,
            emailConfirmed: false,
            isApproved: false);
        var confirmationResult = await ProcessAsync(new EmailJob
        {
            Id = Guid.NewGuid(),
            Type = EmailJobType.EmailConfirmation,
            UserId = user.Id
        });

        Assert.Equal(EmailJobResult.Sent, confirmationResult);
        var confirmationCooldownKey =
            $"smartclean:email-send:confirmation:{user.Id}";
        Assert.Equal(confirmationCooldownKey, Assert.Single(Redis.Keys));

        var confirmationEmail = Assert.Single(EmailService.Messages);
        var token = ExtractQueryValue(confirmationEmail.Content, "token");
        using (var confirmationScope = CreateScope())
        {
            var userManager = confirmationScope.ServiceProvider
                .GetRequiredService<UserManager<AppUser>>();
            var unconfirmedUser = await userManager.FindByIdAsync(user.Id);
            Assert.NotNull(unconfirmedUser);

            var confirmation = await userManager.ConfirmEmailAsync(
                unconfirmedUser!,
                token);
            Assert.True(confirmation.Succeeded);
        }

        using (var persistenceScope = CreateScope())
        {
            var userManager = persistenceScope.ServiceProvider
                .GetRequiredService<UserManager<AppUser>>();
            var confirmedUser = await userManager.FindByIdAsync(user.Id);
            Assert.NotNull(confirmedUser);
            Assert.True(confirmedUser!.EmailConfirmed);
        }

        var passwordResetResult = await ProcessAsync(new EmailJob
        {
            Id = Guid.NewGuid(),
            Type = EmailJobType.PasswordReset,
            RecipientEmail = user.Email
        });

        Assert.Equal(EmailJobResult.Sent, passwordResetResult);
        Assert.Equal(2, EmailService.Messages.Count);
        var expectedKeys = new[]
        {
            confirmationCooldownKey,
            $"smartclean:password-reset:{user.Id}"
        }.OrderBy(key => key, StringComparer.Ordinal);
        Assert.Equal(
            expectedKeys,
            Redis.Keys.OrderBy(key => key, StringComparer.Ordinal));
    }

    [Fact]
    public async Task EmailConfirmation_SkipsAlreadyConfirmedMissingAndPasswordlessUsers()
    {
        var confirmedUser = await CreateUserAsync(role: AppRoles.Customer);
        var passwordlessUser = await CreateUserAsync(
            role: AppRoles.Customer,
            emailConfirmed: false,
            withPassword: false);

        Assert.Equal(EmailJobResult.Skipped, await ProcessAsync(new EmailJob
        {
            Type = EmailJobType.EmailConfirmation,
            UserId = confirmedUser.Id
        }));
        Assert.Equal(EmailJobResult.Skipped, await ProcessAsync(new EmailJob
        {
            Type = EmailJobType.EmailConfirmation,
            UserId = passwordlessUser.Id
        }));
        Assert.Equal(EmailJobResult.Skipped, await ProcessAsync(new EmailJob
        {
            Type = EmailJobType.EmailConfirmation,
            UserId = Guid.NewGuid().ToString()
        }));
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task Invitation_ValidTokenActivatesAccountAndRejectsReplay()
    {
        var user = await CreateUserAsync(
            role: AppRoles.Employee,
            emailConfirmed: false,
            isApproved: true,
            withPassword: false);

        var result = await ProcessAsync(new EmailJob
        {
            Type = EmailJobType.Invitation,
            UserId = user.Id
        });

        Assert.Equal(EmailJobResult.Sent, result);
        Assert.Equal(
            $"smartclean:email-send:invitation:{user.Id}",
            Assert.Single(Redis.Keys));
        var email = Assert.Single(EmailService.Messages);
        var token = ExtractFragmentValue(email.Content, "token");
        var dto = new AcceptInvitationDTO
        {
            UserId = user.Id,
            Token = token,
            Password = "Invite!Password-123",
            ConfirmPassword = "Invite!Password-123"
        };

        using var scope = CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<UserManagementRepository>();
        var invalidToken = await repository.AcceptInvitationAsync(
            new AcceptInvitationDTO
            {
                UserId = dto.UserId,
                Token = "invalid-token",
                Password = dto.Password,
                ConfirmPassword = dto.ConfirmPassword
            });
        var accepted = await repository.AcceptInvitationAsync(dto);
        var replay = await repository.AcceptInvitationAsync(dto);

        Assert.Equal(InvitationStatus.InvalidInvitation, invalidToken);
        Assert.Equal(InvitationStatus.Accepted, accepted);
        Assert.Equal(InvitationStatus.InvalidInvitation, replay);
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<AppUser>>();
        var activated = await userManager.FindByIdAsync(user.Id);
        Assert.True(activated!.EmailConfirmed);
        Assert.True(await userManager.HasPasswordAsync(activated));
    }

    [Fact]
    public async Task Invitation_SkipsInvalidPendingStatesAndSuperAdmin()
    {
        var passwordlessUnapproved = await CreateUserAsync(
            role: AppRoles.Employee,
            emailConfirmed: false,
            isApproved: false,
            withPassword: false);
        var superAdmin = await CreateUserAsync(
            role: AppRoles.SuperAdmin,
            emailConfirmed: false,
            isApproved: true,
            withPassword: false);
        var activeUser = await CreateUserAsync(role: AppRoles.Customer);

        foreach (var userId in new[]
                 {
                     passwordlessUnapproved.Id,
                     superAdmin.Id,
                     activeUser.Id,
                     Guid.NewGuid().ToString()
                 })
        {
            Assert.Equal(EmailJobResult.Skipped, await ProcessAsync(new EmailJob
            {
                Type = EmailJobType.Invitation,
                UserId = userId
            }));
        }

        Assert.Empty(EmailService.Messages);
        Assert.Empty(Redis.Keys);
    }

    [Fact]
    public async Task Invitation_InvalidRoleDoesNotReserveCooldownAndValidRetryCanSend()
    {
        var user = await CreateUserAsync(
            role: null,
            emailConfirmed: false,
            isApproved: true,
            withPassword: false);

        var invalidResult = await ProcessAsync(new EmailJob
        {
            Id = Guid.NewGuid(),
            Type = EmailJobType.Invitation,
            UserId = user.Id
        });

        Assert.Equal(EmailJobResult.Skipped, invalidResult);
        Assert.Empty(Redis.Keys);

        using (var scope = CreateScope())
        {
            var userManager = scope.ServiceProvider
                .GetRequiredService<UserManager<AppUser>>();
            var trackedUser = await userManager.FindByIdAsync(user.Id);

            Assert.NotNull(trackedUser);

            var roleResult = await userManager.AddToRoleAsync(
                trackedUser,
                AppRoles.Employee);

            Assert.True(roleResult.Succeeded);
        }

        var validResult = await ProcessAsync(new EmailJob
        {
            Id = Guid.NewGuid(),
            Type = EmailJobType.Invitation,
            UserId = user.Id
        });

        Assert.Equal(EmailJobResult.Sent, validResult);
        Assert.Equal(
            $"smartclean:email-send:invitation:{user.Id}",
            Assert.Single(Redis.Keys));
        Assert.Single(EmailService.Messages);
    }

    [Theory]
    [InlineData(450, EmailJobResult.RetryableFailure)]
    [InlineData(550, EmailJobResult.PermanentFailure)]
    public async Task SmtpCommandFailureMapsToRetryOrPermanentResult(
        int statusCode,
        EmailJobResult expected)
    {
        var user = await CreateUserAsync(role: AppRoles.Customer);
        EmailService.OnSend = (_, _) => throw new SmtpCommandException(
            SmtpErrorCode.MessageNotAccepted,
            (SmtpStatusCode)statusCode,
            "simulated SMTP response");

        var result = await ProcessAsync(new EmailJob
        {
            Type = EmailJobType.PasswordReset,
            RecipientEmail = user.Email
        });

        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task NetworkFailurePropagatesForBackgroundServiceRetryHandling()
    {
        var user = await CreateUserAsync(role: AppRoles.Customer);
        EmailService.OnSend = (_, _) => throw new IOException("Simulated transport failure.");

        await Assert.ThrowsAsync<IOException>(() => ProcessAsync(new EmailJob
        {
            Type = EmailJobType.PasswordReset,
            RecipientEmail = user.Email
        }));
    }

    [Fact]
    public async Task TimeoutIsPropagatedForBackgroundServiceRetryHandling()
    {
        var user = await CreateUserAsync(role: AppRoles.Customer);
        EmailService.OnSend = (_, _) => throw new TimeoutException("Simulated SMTP timeout.");

        await Assert.ThrowsAsync<TimeoutException>(() => ProcessAsync(new EmailJob
        {
            Type = EmailJobType.PasswordReset,
            RecipientEmail = user.Email
        }));
    }

    [Fact]
    public async Task CancellationIsNotConvertedToAnEmailResult()
    {
        var user = await CreateUserAsync(role: AppRoles.Customer);
        EmailService.OnSend = (_, _) => throw new OperationCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ProcessAsync(new EmailJob
            {
                Type = EmailJobType.PasswordReset,
                RecipientEmail = user.Email
            }));
    }

    private async Task<EmailJobResult> ProcessAsync(EmailJob job)
    {
        using var scope = CreateScope();
        var processor = scope.ServiceProvider
            .GetRequiredService<EmailJobProcessor>();
        return await processor.ProcessAsync(job);
    }

    private static string ExtractFragmentValue(string content, string key)
    {
        var decoded = WebUtility.HtmlDecode(content);
        var start = decoded.IndexOf("href=\"", StringComparison.Ordinal);
        Assert.True(start >= 0, "Email body did not include a link.");
        start += "href=\"".Length;
        var end = decoded.IndexOf('"', start);
        var link = new Uri(decoded[start..end]);
        var fragment = Uri.UnescapeDataString(link.Fragment.TrimStart('#'));
        var pair = Assert.Single(
            fragment.Split('&'),
            item => item.StartsWith(key + "=", StringComparison.Ordinal));
        return Uri.UnescapeDataString(pair[(key.Length + 1)..]);
    }

    private static string ExtractQueryValue(string content, string key)
    {
        var decoded = WebUtility.HtmlDecode(content);
        var start = decoded.IndexOf("href=\"", StringComparison.Ordinal);
        Assert.True(start >= 0, "Email body did not include a link.");
        start += "href=\"".Length;
        var end = decoded.IndexOf('"', start);
        var link = new Uri(decoded[start..end]);
        var pair = Assert.Single(
            link.Query.TrimStart('?').Split('&'),
            item => item.StartsWith(key + "=", StringComparison.Ordinal));
        return Uri.UnescapeDataString(pair[(key.Length + 1)..]);
    }
}
