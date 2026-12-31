using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Smartclean.API.Controllers;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Repositories;
using Smartclean.IntegrationTests.Fixtures;
using StackExchange.Redis;
using System.Security.Claims;

namespace Smartclean.IntegrationTests.Authentication;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class AuthenticationIntegrationTests
    : PostgreSqlIntegrationTestBase
{
    public AuthenticationIntegrationTests(
        PostgreSqlDatabaseFixture database)
        : base(database)
    {
    }

    [Fact]
    public async Task RegisterAsync_CommitsUserAndPendingConfirmationJobTogether()
    {
        using var scope = CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<AuthRepository>();
        var email = $"register-{Guid.NewGuid():N}@example.invalid";

        var result = await repository.RegisterAsync(new RegisterDTO
        {
            Email = email,
            UserName = $"register-{Guid.NewGuid():N}",
            Name = "Integration Registration",
            Password = "Register!Password-123"
        });

        Assert.Equal("Registration successful", result);
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<AppUser>>();
        var user = await userManager.FindByEmailAsync(email);
        Assert.NotNull(user);
        TrackUser(user!.Id);

        await using var context = Database.CreateDbContext();
        var job = await context.EmailJobs.AsNoTracking()
            .SingleAsync(candidate => candidate.UserId == user.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(EmailJobType.EmailConfirmation, job.Type);
        Assert.Equal(EmailJobStatus.Pending, job.Status);
        Assert.Null(job.RecipientEmail);
        Assert.False(user.EmailConfirmed);
        Assert.False(user.IsApproved);
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task RegisterAsync_RollsBackUserWhenQueueEnqueueThrows()
    {
        using var scope = CreateScope();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<AppUser>>();
        var signInManager = scope.ServiceProvider
            .GetRequiredService<SignInManager<AppUser>>();
        var tokenGenerator = scope.ServiceProvider
            .GetRequiredService<IGenerateToken>();
        var context = scope.ServiceProvider
            .GetRequiredService<Smartclean.infrastructure.Data.AppDbContext>();
        var email = $"rollback-{Guid.NewGuid():N}@example.invalid";
        var repository = new AuthRepository(
            userManager,
            signInManager,
            tokenGenerator,
            new ThrowingEmailQueueRepository(),
            context,
            Redis.Connection);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.RegisterAsync(new RegisterDTO
            {
                Email = email,
                UserName = $"rollback-{Guid.NewGuid():N}",
                Name = "Rollback User",
                Password = "Register!Password-123"
            }));

        await using var verification = Database.CreateDbContext();
        Assert.False(await verification.Users
            .AnyAsync(user => user.Email == email, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task LoginAsync_ReleasesConfirmationCooldownAfterDefiniteEnqueueFailureAndAllowsRetry()
    {
        var user = await CreateUserAsync(
            role: AppRoles.Customer,
            emailConfirmed: false,
            isApproved: true);
        var cooldownKey = $"email-confirmation:{user.Id}";

        using (var failingScope = CreateScope())
        {
            var repository = new AuthRepository(
                failingScope.ServiceProvider
                    .GetRequiredService<UserManager<AppUser>>(),
                failingScope.ServiceProvider
                    .GetRequiredService<SignInManager<AppUser>>(),
                failingScope.ServiceProvider
                    .GetRequiredService<IGenerateToken>(),
                new ConfigurableEmailQueueRepository
                {
                    ConfirmationHandler = (_, _) =>
                        Task.FromException<Guid>(
                            new InvalidOperationException("Injected enqueue failure."))
                },
                failingScope.ServiceProvider
                    .GetRequiredService<Smartclean.infrastructure.Data.AppDbContext>(),
                Redis.Connection,
                failingScope.ServiceProvider
                    .GetRequiredService<ILogger<AuthRepository>>());

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.LoginAsync(new LoginDTO
                {
                    Email = user.Email!,
                    Password = "Test!Password-123"
                }));
            Assert.Equal("Injected enqueue failure.", exception.Message);
        }

        Assert.Null(Redis.GetValue(cooldownKey));
        await using (var context = Database.CreateDbContext())
        {
            Assert.Empty(await context.EmailJobs.AsNoTracking()
                .Where(job => job.UserId == user.Id)
                .ToListAsync(cancellationToken: TestContext.Current.CancellationToken));
        }

        using (var retryScope = CreateScope())
        {
            var repository = retryScope.ServiceProvider
                .GetRequiredService<AuthRepository>();
            var retryResult = await repository.LoginAsync(new LoginDTO
            {
                Email = user.Email!,
                Password = "Test!Password-123"
            });

            Assert.False(retryResult.Success);
            Assert.Null(retryResult.Token);
        }

        Assert.NotNull(Redis.GetValue(cooldownKey));
        await using var verification = Database.CreateDbContext();
        var confirmationJob = await verification.EmailJobs.AsNoTracking()
            .SingleAsync(job => job.UserId == user.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(EmailJobType.EmailConfirmation, confirmationJob.Type);
        Assert.Equal(EmailJobStatus.Pending, confirmationJob.Status);
    }

    [Fact]
    public async Task LoginAsync_RedisReleaseFailureDoesNotMaskEnqueueFailure()
    {
        var user = await CreateUserAsync(
            role: AppRoles.Customer,
            emailConfirmed: false,
            isApproved: true);
        var cooldownKey = $"email-confirmation:{user.Id}";
        Redis.FailNextCompareAndDelete = true;

        using var scope = CreateScope();
        var repository = new AuthRepository(
            scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(),
            scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>(),
            scope.ServiceProvider.GetRequiredService<IGenerateToken>(),
            new ConfigurableEmailQueueRepository
            {
                ConfirmationHandler = (_, _) =>
                    Task.FromException<Guid>(
                        new InvalidOperationException("Original enqueue failure."))
            },
            scope.ServiceProvider
                .GetRequiredService<Smartclean.infrastructure.Data.AppDbContext>(),
            Redis.Connection,
            scope.ServiceProvider.GetRequiredService<ILogger<AuthRepository>>());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.LoginAsync(new LoginDTO
            {
                Email = user.Email!,
                Password = "Test!Password-123"
            }));

        Assert.Equal("Original enqueue failure.", exception.Message);
        Assert.NotNull(Redis.GetValue(cooldownKey));
    }

    [Fact]
    public async Task LoginAsync_RedisCleanupCancellationDoesNotMaskEnqueueFailure()
    {
        var user = await CreateUserAsync(
            role: AppRoles.Customer,
            emailConfirmed: false,
            isApproved: true);
        var cooldownKey = $"email-confirmation:{user.Id}";
        Redis.CancelNextCompareAndDelete = true;

        using var scope = CreateScope();
        var repository = new AuthRepository(
            scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(),
            scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>(),
            scope.ServiceProvider.GetRequiredService<IGenerateToken>(),
            new ConfigurableEmailQueueRepository
            {
                ConfirmationHandler = (_, _) =>
                    Task.FromException<Guid>(
                        new InvalidOperationException("Original enqueue failure."))
            },
            scope.ServiceProvider.GetRequiredService<Smartclean.infrastructure.Data.AppDbContext>(),
            Redis.Connection,
            scope.ServiceProvider.GetRequiredService<ILogger<AuthRepository>>());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.LoginAsync(new LoginDTO
            {
                Email = user.Email!,
                Password = "Test!Password-123"
            }));

        Assert.Equal("Original enqueue failure.", exception.Message);
        Assert.NotNull(Redis.GetValue(cooldownKey));
    }

    [Fact]
    public async Task LoginAsync_PropagatesEnqueueCancellationAfterBestEffortCleanup()
    {
        var user = await CreateUserAsync(
            role: AppRoles.Customer,
            emailConfirmed: false,
            isApproved: true);
        var cooldownKey = $"email-confirmation:{user.Id}";

        using var scope = CreateScope();
        var repository = new AuthRepository(
            scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(),
            scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>(),
            scope.ServiceProvider.GetRequiredService<IGenerateToken>(),
            new ConfigurableEmailQueueRepository
            {
                ConfirmationHandler = (_, _) =>
                    Task.FromException<Guid>(
                        new OperationCanceledException("Injected enqueue cancellation."))
            },
            scope.ServiceProvider.GetRequiredService<Smartclean.infrastructure.Data.AppDbContext>(),
            Redis.Connection,
            scope.ServiceProvider.GetRequiredService<ILogger<AuthRepository>>());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.LoginAsync(new LoginDTO
            {
                Email = user.Email!,
                Password = "Test!Password-123"
            }));

        Assert.Null(Redis.GetValue(cooldownKey));
    }

    [Fact]
    public async Task LoginAsync_UnconfirmedUserRemainsBlockedAndQueuesConfirmation()
    {
        var user = await CreateUserAsync(
            role: AppRoles.Customer,
            emailConfirmed: false,
            isApproved: true);

        using var scope = CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<AuthRepository>();
        var result = await repository.LoginAsync(new LoginDTO
        {
            Email = user.Email!,
            Password = "Test!Password-123"
        });

        Assert.False(result.Success);
        Assert.Null(result.Token);
        Assert.Contains("confirm", result.ErrorMessage!, StringComparison.OrdinalIgnoreCase);

        var repeated = await repository.LoginAsync(new LoginDTO
        {
            Email = user.Email!,
            Password = "Test!Password-123"
        });
        Assert.False(repeated.Success);
        Assert.Null(repeated.Token);
        Assert.NotNull(Redis.GetValue($"email-confirmation:{user.Id}"));

        await using var context = Database.CreateDbContext();
        var jobs = await context.EmailJobs.AsNoTracking()
            .Where(job => job.UserId == user.Id)
            .ToListAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(jobs);
        Assert.Equal(EmailJobType.EmailConfirmation, jobs[0].Type);
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task LoginAsync_UnapprovedUserRemainsBlocked()
    {
        var user = await CreateUserAsync(
            role: AppRoles.Employee,
            emailConfirmed: true,
            isApproved: false);

        using var scope = CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<AuthRepository>();
        var result = await repository.LoginAsync(new LoginDTO
        {
            Email = user.Email!,
            Password = "Test!Password-123"
        });

        Assert.False(result.Success);
        Assert.Null(result.Token);
        Assert.Equal(
            "Your account is awaiting approval.",
            result.ErrorMessage);
    }

    [Fact]
    public async Task ForgotPasswordResponseIsIdenticalAndDoesNotWaitForSmtp()
    {
        var user = await CreateUserAsync(role: AppRoles.Customer);
        using var scope = CreateScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthRepository>();
        var unitOfWork = new TestUnitOfWork(
            auth,
            new EmptyUserManagementRepository());
        var controller = new AccountController(unitOfWork, null!)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

        var existing = await controller.forget(new ForgotPasswordDTO
        {
            Email = user.Email!
        });
        var missing = await controller.forget(new ForgotPasswordDTO
        {
            Email = $"missing-{Guid.NewGuid():N}@example.invalid"
        });

        var existingResponse = Assert.IsType<OkObjectResult>(existing);
        var missingResponse = Assert.IsType<OkObjectResult>(missing);
        var existingBody = Assert.IsType<ResponseAPI>(existingResponse.Value);
        var missingBody = Assert.IsType<ResponseAPI>(missingResponse.Value);
        Assert.Equal(existingBody.StatusCode, missingBody.StatusCode);
        Assert.Equal(existingBody.StatusMessage, missingBody.StatusMessage);
        Assert.Empty(EmailService.Messages);

        await using var context = Database.CreateDbContext();
        Assert.Equal(2, await context.EmailJobs.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    private sealed class ThrowingEmailQueueRepository
        : IEmailQueueRepository
    {
        public Task<Guid> EnqueuePasswordResetAsync(
            string email,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Injected queue failure.");

        public Task<Guid> EnqueueEmailConfirmationAsync(
            string userId,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Injected queue failure.");

        public Task<Guid> EnqueueInvitationAsync(
            string userId,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Injected queue failure.");

        public Task<EmailJob?> ClaimNextAsync(
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> CompleteAsync(
            Guid jobId,
            Guid lockId,
            EmailJobStatus status,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> FailAsync(
            Guid jobId,
            Guid lockId,
            bool retryable,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class EmptyUserManagementRepository
        : IUserManagementRepository
    {
        public Task<List<UserManagementDTO>?> GetPendingUsersAsync(string actorId) =>
            throw new NotSupportedException();

        public Task<UserApprovalResult> ApproveUserAsync(
            string userId,
            string role,
            string actorId) => throw new NotSupportedException();

        public Task<CreateUserResult> CreateUserAsync(
            CreateUserDTO dto,
            string actorId) => throw new NotSupportedException();

        public Task<InvitationStatus> SendInvitationAsync(
            string userId,
            string actorId) => throw new NotSupportedException();

        public Task<InvitationStatus> AcceptInvitationAsync(
            AcceptInvitationDTO dto) => throw new NotSupportedException();

        public Task<UserDeletionResult> DeleteUserAsync(
            string userId,
            string actorId) => throw new NotSupportedException();

        public Task<RoleAssignmentResult> AssignRoleAsync(
            string userId,
            string role,
            string actorId) => throw new NotSupportedException();
    }
}
