using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Repositories;
using Smartclean.IntegrationTests.Fixtures;

namespace Smartclean.IntegrationTests.UserManagement;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class RoleAssignmentConcurrencyTests
    : PostgreSqlIntegrationTestBase
{
    private readonly RoleChangeGate _gate;

    public RoleAssignmentConcurrencyTests(
        PostgreSqlDatabaseFixture database)
        : this(database, new RoleChangeGate())
    {
    }

    private RoleAssignmentConcurrencyTests(
        PostgreSqlDatabaseFixture database,
        RoleChangeGate gate)
        : base(database, interceptors: new IInterceptor[] { gate })
    {
        _gate = gate;
    }

    [Fact]
    public async Task AssignRole_ConcurrentRequests_KeepSingleRole()
    {
        var superAdmin = await CreateUserAsync(
            role: AppRoles.SuperAdmin);

        var admin = await CreateUserAsync(
            role: AppRoles.Admin);

        var target = await CreateUserAsync(
            role: AppRoles.Employee);

        var oldSecurityStamp = target.SecurityStamp;

        _gate.TargetUserId = target.Id;

        async Task<RoleAssignmentResult> ChangeRoleAsync(
            string actorId,
            string role)
        {
            using var scope = CreateScope();

            var repository = scope.ServiceProvider
                .GetRequiredService<UserManagementRepository>();

            return await repository.AssignRoleAsync(
                target.Id,
                role,
                actorId);
        }

        RoleAssignmentResult[] results;

        try
        {
            results = await Task.WhenAll(
                ChangeRoleAsync(
                    superAdmin.Id,
                    AppRoles.Admin),

                ChangeRoleAsync(
                    admin.Id,
                    AppRoles.Customer));
        }
        finally
        {
            _gate.TargetUserId = null;
        }

        Assert.Equal(2, _gate.Arrivals);

        Assert.Single(results,
            result => result == RoleAssignmentResult.Success);

        Assert.Single(results,
            result => result ==
                RoleAssignmentResult.ConcurrencyConflict);

        var expectedRole =
            results[0] == RoleAssignmentResult.Success
                ? AppRoles.Admin
                : AppRoles.Customer;

        using var verificationScope = CreateScope();

        var userManager = verificationScope.ServiceProvider
            .GetRequiredService<UserManager<AppUser>>();

        var storedUser = await userManager.FindByIdAsync(
            target.Id);

        Assert.NotNull(storedUser);

        var roles = await userManager.GetRolesAsync(storedUser!);

        Assert.Equal(expectedRole, Assert.Single(roles));

        Assert.NotEqual(
            oldSecurityStamp,
            storedUser!.SecurityStamp);

        await using var context = Database.CreateDbContext();

        Assert.Equal(
            1,
            await context.UserRoles.CountAsync(role => role.UserId == target.Id, cancellationToken: TestContext.Current.CancellationToken));
    }

    private sealed class RoleChangeGate
        : SaveChangesInterceptor
    {
        private int _arrivals;

        private readonly TaskCompletionSource<bool> _bothArrived =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string? TargetUserId { get; set; }

        public int Arrivals => Volatile.Read(ref _arrivals);

        public override async ValueTask<InterceptionResult<int>>
            SavingChangesAsync(
                DbContextEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default)
        {
            if (TargetUserId != null &&
                eventData.Context?.ChangeTracker
                    .Entries<IdentityUserRole<string>>()
                    .Any(entry =>
                        entry.State == EntityState.Deleted &&
                        entry.Entity.UserId == TargetUserId) == true)
            {
                if (Interlocked.Increment(ref _arrivals) == 2)
                {
                    _bothArrived.TrySetResult(true);
                }

                await _bothArrived.Task.WaitAsync(
                    TimeSpan.FromSeconds(15),
                    cancellationToken);
            }

            return result;
        }
    }
}