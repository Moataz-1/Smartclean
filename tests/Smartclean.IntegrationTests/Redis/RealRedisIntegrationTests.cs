using System.Net;
using System.Net.Sockets;
using StackExchange.Redis;
using Smartclean.IntegrationTests.Fixtures;
using Xunit;

namespace Smartclean.IntegrationTests.Redis;

[Collection(RealRedisIntegrationCollection.Name)]
public sealed class RealRedisIntegrationTests(RealRedisFixture redis)
{
    [Fact]
    public async Task ConfiguredRedisConnectionRespondsToPing()
    {
        Assert.True(await redis.Connection.GetDatabase().PingAsync() <
                    TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task SetNxEnforcesOwnershipAndTtl()
    {
        var database = redis.Connection.GetDatabase();
        var key = redis.NewKey("set-nx");
        const string owner = "first-owner";

        Assert.True(await database.StringSetAsync(
            key,
            owner,
            TimeSpan.FromSeconds(30),
            When.NotExists));
        Assert.False(await database.StringSetAsync(
            key,
            "second-owner",
            TimeSpan.FromSeconds(30),
            When.NotExists));
        Assert.Equal(owner, (string?)await database.StringGetAsync(key));

        var ttl = await database.KeyTimeToLiveAsync(key);
        Assert.NotNull(ttl);
        Assert.InRange(ttl!.Value.TotalSeconds, 0, 30);
        Assert.True(await redis.CompareAndDeleteAsync(key, owner));
    }

    [Fact]
    public async Task ConcurrentSetNxAttemptsAllowExactlyOneOwner()
    {
        var database = redis.Connection.GetDatabase();
        var key = redis.NewKey("concurrent-reservation");
        var attempts = Enumerable.Range(0, 32)
            .Select(index => database.StringSetAsync(
                key,
                $"owner-{index}",
                TimeSpan.FromSeconds(30),
                When.NotExists));

        var results = await Task.WhenAll(attempts);

        Assert.Single(results, reserved => reserved);
        Assert.False((await database.StringGetAsync(key)).IsNullOrEmpty);
    }

    [Fact]
    public async Task CooldownKeysForEmailOperationsRemainIndependent()
    {
        var database = redis.Connection.GetDatabase();
        var keys = new[]
        {
            redis.NewKey("password-reset"),
            redis.NewKey("email-confirmation"),
            redis.NewKey("invitation")
        };

        foreach (var key in keys)
        {
            Assert.True(await database.StringSetAsync(
                key,
                Guid.NewGuid().ToString("N"),
                TimeSpan.FromSeconds(30),
                When.NotExists));
        }

        Assert.Equal(3, (await Task.WhenAll(
            keys.Select(key => database.KeyExistsAsync(key)))).Count(exists => exists));
        Assert.Equal(3, keys.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task CooldownExpiresWithoutManualDeletion()
    {
        var database = redis.Connection.GetDatabase();
        var key = redis.NewKey("automatic-expiry");

        Assert.True(await database.StringSetAsync(
            key,
            "expiring-owner",
            TimeSpan.FromSeconds(1),
            When.NotExists));

        var expiry = DateTime.UtcNow.AddSeconds(5);
        while (await database.KeyExistsAsync(key) && DateTime.UtcNow < expiry)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        }

        Assert.False(await database.KeyExistsAsync(key));
    }

    [Fact]
    public async Task CompareAndDeleteRejectsForeignAndExpiredThenReReservedOwners()
    {
        var database = redis.Connection.GetDatabase();
        var foreignKey = redis.NewKey("foreign-owner");
        const string originalOwner = "original-owner";
        const string foreignOwner = "foreign-owner";

        Assert.True(await database.StringSetAsync(
            foreignKey,
            originalOwner,
            TimeSpan.FromSeconds(30),
            When.NotExists));
        Assert.False(await redis.CompareAndDeleteAsync(foreignKey, foreignOwner));
        Assert.Equal(originalOwner, (string?)await database.StringGetAsync(foreignKey));
        Assert.True(await redis.CompareAndDeleteAsync(foreignKey, originalOwner));

        var replacedKey = redis.NewKey("expired-re-reserved");
        const string expiredOwner = "expired-owner";
        const string renewedOwner = "renewed-owner";
        Assert.True(await database.StringSetAsync(
            replacedKey,
            expiredOwner,
            TimeSpan.FromSeconds(1),
            When.NotExists));

        var expiry = DateTime.UtcNow.AddSeconds(5);
        while (await database.KeyExistsAsync(replacedKey) && DateTime.UtcNow < expiry)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        }

        Assert.False(await database.KeyExistsAsync(replacedKey));
        Assert.True(await database.StringSetAsync(
            replacedKey,
            renewedOwner,
            TimeSpan.FromSeconds(30),
            When.NotExists));
        Assert.False(await redis.CompareAndDeleteAsync(replacedKey, expiredOwner));
        Assert.Equal(renewedOwner, (string?)await database.StringGetAsync(replacedKey));
        Assert.True(await redis.CompareAndDeleteAsync(replacedKey, renewedOwner));
    }
}

public sealed class RedisUnavailableIntegrationTests
{
    [Fact]
    public async Task ConnectionToUnreachableRedisFailsExplicitly()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var options = new ConfigurationOptions
        {
            AbortOnConnectFail = true,
            ConnectRetry = 0,
            ConnectTimeout = 500,
            SyncTimeout = 500
        };
        options.EndPoints.Add(IPAddress.Loopback, port);

        await Assert.ThrowsAnyAsync<RedisConnectionException>(async () =>
        {
            using var connection = await ConnectionMultiplexer.ConnectAsync(options);
            await connection.GetDatabase().PingAsync();
        });
    }
}
