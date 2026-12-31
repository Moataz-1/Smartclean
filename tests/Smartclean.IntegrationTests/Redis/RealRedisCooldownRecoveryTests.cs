using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.infrastructure.Repositories;
using Smartclean.IntegrationTests.Fixtures;
using StackExchange.Redis;
using Xunit;

namespace Smartclean.IntegrationTests.Redis;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RealRedisPostgreSqlIntegrationCollection
    : ICollectionFixture<RealRedisFixture>, ICollectionFixture<PostgreSqlDatabaseFixture>
{
    public const string Name = "Real Redis and PostgreSQL cooldown integration tests";
}

[Collection(RealRedisPostgreSqlIntegrationCollection.Name)]
public sealed class RealRedisCooldownRecoveryTests : PostgreSqlIntegrationTestBase
{
    private readonly RealRedisFixture _realRedis;

    public RealRedisCooldownRecoveryTests(
        PostgreSqlDatabaseFixture database,
        RealRedisFixture realRedis)
        : base(database, realRedis.Connection)
    {
        _realRedis = realRedis;
    }

    [Fact]
    public async Task ProductionConfirmationEnqueueReleasesOwnCooldownAfterFailureAndAllowsRetry()
    {
        var user = await CreateUnconfirmedUserAsync();
        var key = $"email-confirmation:{user.Id}";
        using (var scope = CreateScope())
        {
            var repository = CreateAuthRepository(
                scope,
                new ConfigurableEmailQueueRepository
                {
                    ConfirmationHandler = (_, _) =>
                        Task.FromException<Guid>(
                            new InvalidOperationException("Injected enqueue failure."))
                });

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.LoginAsync(CreateLogin(user)));
        }

        var redis = _realRedis.Connection.GetDatabase();
        Assert.False(await redis.KeyExistsAsync(key));
        await using (var context = Database.CreateDbContext())
        {
            Assert.False(await context.EmailJobs.AsNoTracking()
                .AnyAsync(job => job.UserId == user.Id, cancellationToken: TestContext.Current.CancellationToken));
        }

        using (var scope = CreateScope())
        {
            var result = await scope.ServiceProvider
                .GetRequiredService<AuthRepository>()
                .LoginAsync(CreateLogin(user));

            Assert.False(result.Success);
        }

        Assert.True(await redis.KeyExistsAsync(key));
        await using var verification = Database.CreateDbContext();
        Assert.Single(await verification.EmailJobs.AsNoTracking()
            .Where(job => job.UserId == user.Id)
            .ToListAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ProductionCompareAndDeletePreservesReplacementCooldownOwner()
    {
        var user = await CreateUnconfirmedUserAsync();
        var key = $"email-confirmation:{user.Id}";
        const string replacementOwner = "replacement-owner";
        var redis = _realRedis.Connection.GetDatabase();

        using (var scope = CreateScope())
        {
            var repository = CreateAuthRepository(
                scope,
                new ConfigurableEmailQueueRepository
                {
                    ConfirmationHandler = async (userId, _) =>
                    {
                        Assert.Equal(user.Id, userId);
                        Assert.True(await redis.StringSetAsync(
                            key,
                            replacementOwner,
                            TimeSpan.FromMinutes(5),
                            When.Always));
                        throw new InvalidOperationException("Injected enqueue failure.");
                    }
                });

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.LoginAsync(CreateLogin(user)));
        }

        Assert.Equal(replacementOwner, (string?)await redis.StringGetAsync(key));
    }

    private async Task<AppUser> CreateUnconfirmedUserAsync() =>
        await CreateUserAsync(
            role: AppRoles.Customer,
            emailConfirmed: false,
            isApproved: true,
            userId: $"test-{_realRedis.RunId}-{Guid.NewGuid():N}");

    private static LoginDTO CreateLogin(AppUser user) => new()
    {
        Email = user.Email!,
        Password = "Test!Password-123"
    };

    private AuthRepository CreateAuthRepository(
        IServiceScope scope,
        IEmailQueueRepository queue) =>
        new(
            scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(),
            scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>(),
            scope.ServiceProvider.GetRequiredService<IGenerateToken>(),
            queue,
            scope.ServiceProvider.GetRequiredService<Smartclean.infrastructure.Data.AppDbContext>(),
            _realRedis.Connection,
            scope.ServiceProvider.GetRequiredService<ILogger<AuthRepository>>());
}
