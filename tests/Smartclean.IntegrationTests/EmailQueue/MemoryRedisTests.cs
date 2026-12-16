using StackExchange.Redis;
using Smartclean.IntegrationTests.Fixtures;

namespace Smartclean.IntegrationTests.EmailQueue;

public sealed class MemoryRedisTests
{
    [Fact]
    public async Task StringSetAsyncHonorsNotExistsAndTestKeyExpiration()
    {
        var redis = new MemoryRedis();
        var database = redis.Connection.GetDatabase();

        Assert.True(await database.StringSetAsync(
            "integration:key",
            "value",
            TimeSpan.FromMinutes(1),
            When.NotExists));
        Assert.False(await database.StringSetAsync(
            "integration:key",
            "another",
            TimeSpan.FromMinutes(1),
            When.NotExists));

        redis.Expire("integration:key");

        Assert.True(await database.StringSetAsync(
            "integration:key",
            "another",
            TimeSpan.FromMinutes(1),
            When.NotExists));
    }

    [Fact]
    public async Task ScriptEvaluateAsyncAllowsTheSameJobAndRejectsAnotherJob()
    {
        var redis = new MemoryRedis();
        var database = redis.Connection.GetDatabase();
        var key = new RedisKey[] { "integration:cooldown" };

        var first = await database.ScriptEvaluateAsync(
            "test",
            key,
            new RedisValue[] { "job-one", 300 });
        var sameJob = await database.ScriptEvaluateAsync(
            "test",
            key,
            new RedisValue[] { "job-one", 300 });
        var secondJob = await database.ScriptEvaluateAsync(
            "test",
            key,
            new RedisValue[] { "job-two", 300 });

        Assert.Equal(1, (int)first);
        Assert.Equal(1, (int)sameJob);
        Assert.Equal(0, (int)secondJob);
    }
}
