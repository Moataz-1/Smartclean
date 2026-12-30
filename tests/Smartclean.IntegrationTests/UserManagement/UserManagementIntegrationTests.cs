using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Smartclean.API.Controllers;
using Smartclean.Application.Interfaces;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Repositories;
using Smartclean.IntegrationTests.Fixtures;
using StackExchange.Redis;
using System.Security.Claims;
using System.Text.Json;

namespace Smartclean.IntegrationTests.UserManagement;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class UserManagementIntegrationTests
    : PostgreSqlIntegrationTestBase
{
    public UserManagementIntegrationTests(
        PostgreSqlDatabaseFixture database)
        : base(database)
    {
    }

    [Theory]
    [InlineData(AppRoles.Admin, AppRoles.Employee, UserCreationStatus.Success)]
    [InlineData(AppRoles.Admin, AppRoles.Customer, UserCreationStatus.Success)]
    [InlineData(AppRoles.Admin, AppRoles.Admin, UserCreationStatus.Forbidden)]
    [InlineData(AppRoles.SuperAdmin, AppRoles.Admin, UserCreationStatus.Success)]
    [InlineData(AppRoles.SuperAdmin, AppRoles.Employee, UserCreationStatus.Success)]
    [InlineData(AppRoles.SuperAdmin, AppRoles.Customer, UserCreationStatus.Success)]
    public async Task CreateUserAsync_EnforcesRolePolicyAndQueuesOnlyInitialInvitation(
        string actorRole,
        string targetRole,
        UserCreationStatus expectedStatus)
    {
        var actor = await CreateUserAsync(role: actorRole);
        using var scope = CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<UserManagementRepository>();
        var dto = NewUser(targetRole);

        var result = await repository.CreateUserAsync(dto, actor.Id);

        Assert.Equal(expectedStatus, result.Status);
        var userManager = scope.ServiceProvider
            .GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<AppUser>>();
        Assert.Equal(actorRole, (await userManager.GetRolesAsync(actor)).Single());
        await using var context = Database.CreateDbContext();
        if (expectedStatus != UserCreationStatus.Success)
        {
            Assert.Null(result.UserId);
            Assert.False(await context.Users.AnyAsync(user => user.Email == dto.Email, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Empty(await context.EmailJobs.AsNoTracking().ToListAsync(cancellationToken: TestContext.Current.CancellationToken));
            return;
        }

        Assert.NotNull(result.UserId);
        TrackUser(result.UserId!);
        var user = await context.Users.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == result.UserId, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(targetRole, (await scope.ServiceProvider
            .GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<AppUser>>()
            .GetRolesAsync(user)).Single());
        var invitationJobs = await context.EmailJobs.AsNoTracking()
            .Where(job => job.UserId == result.UserId)
            .ToListAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(invitationJobs);
        Assert.Equal(EmailJobType.Invitation, invitationJobs[0].Type);
        Assert.Equal(EmailJobStatus.Pending, invitationJobs[0].Status);
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task CreateUserAsync_UnauthorizedActorCannotCreateUserOrInvitation()
    {
        var actor = await CreateUserAsync(isApproved: true);
        var dto = NewUser(AppRoles.Customer);
        using var scope = CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<UserManagementRepository>();

        var result = await repository.CreateUserAsync(dto, actor.Id);

        Assert.Equal(UserCreationStatus.Forbidden, result.Status);
        Assert.Equal(
            InvitationStatus.Forbidden,
            await repository.SendInvitationAsync(Guid.NewGuid().ToString(), actor.Id));
        await using var context = Database.CreateDbContext();
        Assert.False(await context.Users.AnyAsync(user => user.Email == dto.Email, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Empty(await context.EmailJobs.AsNoTracking().ToListAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ResendInvitation_EnforcesCooldownAndPreservesQueuedState()
    {
        var actor = await CreateUserAsync(role: AppRoles.Admin);
        using var scope = CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<UserManagementRepository>();
        var created = await repository.CreateUserAsync(
            NewUser(AppRoles.Employee),
            actor.Id);
        Assert.Equal(UserCreationStatus.Success, created.Status);
        TrackUser(created.UserId!);

        var first = await repository.SendInvitationAsync(
            created.UserId!,
            actor.Id);
        var second = await repository.SendInvitationAsync(
            created.UserId!,
            actor.Id);

        Assert.Equal(InvitationStatus.Queued, first);
        Assert.Equal(InvitationStatus.TooManyRequests, second);
        Assert.NotNull(Redis.GetValue($"invitation:{created.UserId}"));
        Assert.Empty(EmailService.Messages);
        await using var context = Database.CreateDbContext();
        var jobs = await context.EmailJobs.AsNoTracking()
            .Where(job => job.UserId == created.UserId)
            .ToListAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, jobs.Count);
        Assert.All(jobs, job => Assert.Equal(EmailJobStatus.Pending, job.Status));
    }

    [Fact]
    public async Task SendInvitationAsync_ReleasesCooldownAfterDefiniteFailureAndAllowsRetry()
    {
        var actor = await CreateUserAsync(role: AppRoles.Admin);
        var target = await CreateUserAsync(
            role: AppRoles.Employee,
            emailConfirmed: false,
            isApproved: true,
            withPassword: false);
        var cooldownKey = $"invitation:{target.Id}";

        using (var failingScope = CreateScope())
        {
            var repository = CreateRepository(
                failingScope,
                new ConfigurableEmailQueueRepository
                {
                    InvitationHandler = (_, _) =>
                        Task.FromException<Guid>(
                            new InvalidOperationException("Injected enqueue failure."))
                });

            Assert.Equal(
                InvitationStatus.DeliveryFailed,
                await repository.SendInvitationAsync(target.Id, actor.Id));
        }

        Assert.Null(Redis.GetValue(cooldownKey));
        using (var retryScope = CreateScope())
        {
            var repository = CreateRepository(retryScope);
            Assert.Equal(
                InvitationStatus.Queued,
                await repository.SendInvitationAsync(target.Id, actor.Id));
        }

        Assert.NotNull(Redis.GetValue(cooldownKey));
        await using var verification = Database.CreateDbContext();
        var job = await verification.EmailJobs.AsNoTracking()
            .SingleAsync(candidate => candidate.UserId == target.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(EmailJobType.Invitation, job.Type);
        Assert.Equal(EmailJobStatus.Pending, job.Status);
    }

    [Fact]
    public async Task SendInvitationAsync_DoesNotDeleteCooldownOwnedByAnotherRequest()
    {
        var actor = await CreateUserAsync(role: AppRoles.Admin);
        var target = await CreateUserAsync(
            role: AppRoles.Employee,
            emailConfirmed: false,
            isApproved: true,
            withPassword: false);
        var cooldownKey = $"invitation:{target.Id}";
        const string otherOwnerToken = "another-request-owner";

        using var scope = CreateScope();
        var repository = CreateRepository(
            scope,
            new ConfigurableEmailQueueRepository
            {
                InvitationHandler = async (_, _) =>
                {
                    Redis.Expire(cooldownKey);
                    Assert.True(await Redis.Connection.GetDatabase().StringSetAsync(
                        cooldownKey,
                        otherOwnerToken,
                        TimeSpan.FromMinutes(5),
                        When.NotExists));
                    throw new InvalidOperationException("Injected enqueue failure.");
                }
            });

        Assert.Equal(
            InvitationStatus.DeliveryFailed,
            await repository.SendInvitationAsync(target.Id, actor.Id));
        Assert.Equal(otherOwnerToken, Redis.GetValue(cooldownKey));
    }

    [Fact]
    public async Task SendInvitationAsync_DoesNotDeleteExpiredCooldownAfterAnotherRequestReservesIt()
    {
        var actor = await CreateUserAsync(role: AppRoles.Admin);
        var target = await CreateUserAsync(
            role: AppRoles.Employee,
            emailConfirmed: false,
            isApproved: true,
            withPassword: false);
        var cooldownKey = $"invitation:{target.Id}";
        const string renewedOwnerToken = "renewed-request-owner";

        using var scope = CreateScope();
        var repository = CreateRepository(
            scope,
            new ConfigurableEmailQueueRepository
            {
                InvitationHandler = async (_, _) =>
                {
                    var originalOwnerToken = Redis.GetValue(cooldownKey);
                    Assert.NotNull(originalOwnerToken);
                    Redis.Expire(cooldownKey);
                    Assert.True(await Redis.Connection.GetDatabase().StringSetAsync(
                        cooldownKey,
                        renewedOwnerToken,
                        TimeSpan.FromMinutes(5),
                        When.NotExists));
                    Assert.NotEqual(renewedOwnerToken, originalOwnerToken);
                    throw new InvalidOperationException("Injected enqueue failure.");
                }
            });

        Assert.Equal(
            InvitationStatus.DeliveryFailed,
            await repository.SendInvitationAsync(target.Id, actor.Id));
        Assert.Equal(renewedOwnerToken, Redis.GetValue(cooldownKey));
    }

    [Fact]
    public async Task SendInvitationAsync_ParallelRequestsCannotReserveTheCooldownTogether()
    {
        var actor = await CreateUserAsync(role: AppRoles.Admin);
        var target = await CreateUserAsync(
            role: AppRoles.Employee,
            emailConfirmed: false,
            isApproved: true,
            withPassword: false);
        var enqueueStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var allowEnqueueToFinish = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var blockingQueue = new ConfigurableEmailQueueRepository
        {
            InvitationHandler = async (_, _) =>
            {
                enqueueStarted.TrySetResult(true);
                await allowEnqueueToFinish.Task;
                return Guid.NewGuid();
            }
        };

        using var firstScope = CreateScope();
        using var secondScope = CreateScope();
        var firstRepository = CreateRepository(firstScope, blockingQueue);
        var secondRepository = CreateRepository(secondScope);
        var firstRequest = firstRepository.SendInvitationAsync(
            target.Id,
            actor.Id);

        await enqueueStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var secondResult = await secondRepository.SendInvitationAsync(
            target.Id,
            actor.Id);
        allowEnqueueToFinish.SetResult(true);
        var firstResult = await firstRequest;

        Assert.Equal(InvitationStatus.Queued, firstResult);
        Assert.Equal(InvitationStatus.TooManyRequests, secondResult);
        Assert.NotNull(Redis.GetValue($"invitation:{target.Id}"));
    }

    [Fact]
    public async Task SendInvitationAsync_UncertainCommitKeepsCooldownAndPersistedJob()
    {
        var actor = await CreateUserAsync(role: AppRoles.Admin);
        var target = await CreateUserAsync(
            role: AppRoles.Employee,
            emailConfirmed: false,
            isApproved: true,
            withPassword: false);
        var cooldownKey = $"invitation:{target.Id}";

        using var scope = CreateScope();
        await using var context = Database.CreateDbContext(
            new CommitAcknowledgementFailureInterceptor());
        var repository = new UserManagementRepository(
            scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(),
            context,
            new EmailQueueRepository(context),
            Redis.Connection,
            scope.ServiceProvider
                .GetRequiredService<ILogger<UserManagementRepository>>());

        Assert.Equal(
            InvitationStatus.DeliveryFailed,
            await repository.SendInvitationAsync(target.Id, actor.Id));
        Assert.NotNull(Redis.GetValue(cooldownKey));

        await using var verification = Database.CreateDbContext();
        var job = await verification.EmailJobs.AsNoTracking()
            .SingleAsync(candidate => candidate.UserId == target.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(EmailJobType.Invitation, job.Type);
        Assert.Equal(
            InvitationStatus.TooManyRequests,
            await CreateRepository(scope).SendInvitationAsync(target.Id, actor.Id));
    }

    [Fact]
    public async Task UserManagementControllerReturns201And202ForQueuedInvitations()
    {
        var actor = await CreateUserAsync(role: AppRoles.Admin);
        using var scope = CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<UserManagementRepository>();
        var controller = new UserManagementController(
            new TestUnitOfWork(
                new EmptyAuthRepository(),
                repository),
            null!)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, actor.Id),
                        new Claim(ClaimTypes.Role, AppRoles.Admin)
                    ],
                    "integration"))
                }
            }
        };

        var createResponse = await controller.CreateUser(
            NewUser(AppRoles.Customer));
        var created = Assert.IsType<ObjectResult>(createResponse);
        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        var responseBody = JsonSerializer.Deserialize<CreateUserResponse>(
            JsonSerializer.Serialize(created.Value),
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        Assert.NotNull(responseBody);
        TrackUser(responseBody!.UserId);
        Assert.True(responseBody.InvitationQueued);
        Assert.False(responseBody.InvitationSent);
        Assert.Equal(nameof(InvitationStatus.Queued), responseBody.InvitationStatus);

        var resendResponse = await controller.ResendInvitation(responseBody.UserId);
        var resend = Assert.IsType<ObjectResult>(resendResponse);
        Assert.Equal(StatusCodes.Status202Accepted, resend.StatusCode);
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task CreateUserAsync_RollsBackUserAndRoleWhenInvitationEnqueueFails()
    {
        var actor = await CreateUserAsync(role: AppRoles.Admin);
        var dto = NewUser(AppRoles.Employee);
        using var scope = CreateScope();
        var repository = new UserManagementRepository(
            scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<AppUser>>(),
            scope.ServiceProvider.GetRequiredService<Smartclean.infrastructure.Data.AppDbContext>(),
            new FailingEmailQueueRepository(),
            Redis.Connection,
            scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<UserManagementRepository>>());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.CreateUserAsync(dto, actor.Id));

        await using var verification = Database.CreateDbContext();
        Assert.False(await verification.Users.AnyAsync(user => user.Email == dto.Email, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Empty(await verification.EmailJobs.AsNoTracking().ToListAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AdminCannotResendAdminInvitationButSuperAdminCan()
    {
        var admin = await CreateUserAsync(role: AppRoles.Admin);
        var superAdmin = await CreateUserAsync(role: AppRoles.SuperAdmin);
        using var scope = CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<UserManagementRepository>();
        var target = await CreateUserAsync(
            role: AppRoles.Admin,
            emailConfirmed: false,
            withPassword: false);

        Assert.Equal(
            InvitationStatus.Forbidden,
            await repository.SendInvitationAsync(target.Id, admin.Id));
        Assert.Equal(
            InvitationStatus.Queued,
            await repository.SendInvitationAsync(target.Id, superAdmin.Id));
    }

    [Theory]
    [InlineData(AppRoles.Customer, AppRoles.Customer)]
    [InlineData(AppRoles.Customer, AppRoles.Employee)]
    public async Task ApproveUser_ConcurrentRequests_AllowOnlyOneApproval(
    string firstRole,
    string secondRole)
    {
        var firstAdmin = await CreateUserAsync(
            role: AppRoles.Admin);

        var secondAdmin = await CreateUserAsync(
            role: AppRoles.Admin);

        var target = await CreateUserAsync(
            role: null,
            emailConfirmed: true,
            isApproved: false);

        var start = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<ObjectResult> ApproveAsync(
            string actorId,
            string role)
        {
            using var scope = CreateScope();

            var repository = scope.ServiceProvider
                .GetRequiredService<UserManagementRepository>();

            var controller = new UserManagementController(
                new TestUnitOfWork(
                    new EmptyAuthRepository(),
                    repository),
                null!)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(
                            new ClaimsIdentity(
                                new[]
                                {
                                new Claim(
                                    ClaimTypes.NameIdentifier,
                                    actorId),

                                new Claim(
                                    ClaimTypes.Role,
                                    AppRoles.Admin)
                                },
                                "TestAuthentication"))
                    }
                }
            };

            await start.Task;

            var response = await controller.ApproveUser(
                target.Id,
                new ApproveUserDTO
                {
                    Role = role
                });

            return Assert.IsAssignableFrom<ObjectResult>(
                response);
        }

        var firstRequest = ApproveAsync(
            firstAdmin.Id,
            firstRole);

        var secondRequest = ApproveAsync(
            secondAdmin.Id,
            secondRole);

        start.SetResult(true);

        var responses = await Task.WhenAll(
            firstRequest,
            secondRequest);

        var statusCodes = responses
            .Select(response => response.StatusCode ?? 0)
            .OrderBy(code => code)
            .ToArray();

        Assert.Equal(
            new[] { 200, 409 },
            statusCodes);

        var expectedRole = responses[0].StatusCode == 200
            ? firstRole
            : secondRole;

        using var verificationScope = CreateScope();

        var userManager = verificationScope.ServiceProvider
            .GetRequiredService<UserManager<AppUser>>();

        var storedUser = await userManager.FindByIdAsync(
            target.Id);

        Assert.NotNull(storedUser);

        Assert.True(storedUser!.IsApproved);

        var roles = await userManager.GetRolesAsync(storedUser);

        Assert.Equal(expectedRole, Assert.Single(roles));

        await using var context = Database.CreateDbContext();

        Assert.Equal(
            1,
            await context.UserRoles.CountAsync(role => role.UserId == target.Id, cancellationToken: TestContext.Current.CancellationToken));
    }

    private UserManagementRepository CreateRepository(
        IServiceScope scope,
        IEmailQueueRepository? emailQueue = null)
    {
        return new UserManagementRepository(
            scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(),
            scope.ServiceProvider
                .GetRequiredService<Smartclean.infrastructure.Data.AppDbContext>(),
            emailQueue ?? scope.ServiceProvider
                .GetRequiredService<IEmailQueueRepository>(),
            Redis.Connection,
            scope.ServiceProvider
                .GetRequiredService<ILogger<UserManagementRepository>>());
    }

    private static CreateUserDTO NewUser(string role)
    {
        var suffix = Guid.NewGuid().ToString("N");
        return new CreateUserDTO
        {
            Name = "Invited Integration User",
            UserName = $"invited-{suffix}",
            Email = $"invited-{suffix}@example.invalid",
            Role = role
        };
    }

    private sealed record CreateUserResponse(
        int StatusCode,
        string StatusMessage,
        string UserId,
        bool InvitationPending,
        bool InvitationSent,
        bool InvitationQueued,
        string InvitationStatus);

    private sealed class EmptyAuthRepository : IAuth
    {
        public Task<string> RegisterAsync(RegisterDTO registerDTO) =>
            throw new NotSupportedException();

        public Task<LoginResultDTO> LoginAsync(LoginDTO loginDTO) =>
            throw new NotSupportedException();

        public Task SendEmailForForgetPassword(string email) =>
            throw new NotSupportedException();

        public Task<bool> ResetPasswort(ResetPasswordDTO resetPasswordDTO) =>
            throw new NotSupportedException();

        public Task<bool> ActiveAccount(ActiveAcountDTO activeAcountDTO) =>
            throw new NotSupportedException();

        public Task<bool> LogoutAsync(string userId) =>
            throw new NotSupportedException();
    }

    private sealed class FailingEmailQueueRepository : IEmailQueueRepository
    {
        public Task<Guid> EnqueuePasswordResetAsync(
            string email,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Guid> EnqueueEmailConfirmationAsync(
            string userId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Guid> EnqueueInvitationAsync(
            string userId,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Injected queue failure.");

        public Task<Smartclean.Domain.Entities.EmailJob?> ClaimNextAsync(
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
}
