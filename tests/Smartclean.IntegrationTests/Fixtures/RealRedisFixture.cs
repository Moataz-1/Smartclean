using StackExchange.Redis;
using Xunit;

namespace Smartclean.IntegrationTests.Fixtures;

public sealed class RealRedisFixture : IAsyncLifetime
{
    public const string ConnectionStringEnvironmentVariable =
        "SMARTCLEAN_TEST_REDIS_CONNECTION_STRING";

    private const string CompareAndDeleteScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
            return redis.call('DEL', KEYS[1])
        end
        return 0
        """;

    private ConnectionMultiplexer? _connection;

    public string RunId { get; } = Guid.NewGuid().ToString("N");
    public string RunPrefix => $"smartclean:integration-test:{RunId}";

    public IConnectionMultiplexer Connection => _connection
        ?? throw new InvalidOperationException(
            "The real Redis test fixture has not been initialized.");

    public async ValueTask InitializeAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(
            ConnectionStringEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Set {ConnectionStringEnvironmentVariable} to a dedicated test Redis connection or isolated Redis instance.");
        }

        try
        {
            var options = ConfigurationOptions.Parse(connectionString);
            options.AbortOnConnectFail = true;
            options.AllowAdmin = false;
            options.ConnectTimeout = 5000;
            options.SyncTimeout = 5000;
            _connection = await ConnectionMultiplexer.ConnectAsync(options);
            await _connection.GetDatabase().PingAsync();
        }
        catch (Exception exception)
        {
            _connection?.Dispose();
            _connection = null;
            throw new InvalidOperationException(
                $"Could not connect to the configured test Redis. ErrorType: {exception.GetType().Name}; connection details omitted.");
        }
    }

    public string NewKey(string scenario) =>
        $"{RunPrefix}:{scenario}:{Guid.NewGuid():N}";

    public async Task<bool> CompareAndDeleteAsync(
        string key,
        string ownerToken)
    {
        var result = await Connection.GetDatabase().ScriptEvaluateAsync(
            CompareAndDeleteScript,
            new RedisKey[] { key },
            new RedisValue[] { ownerToken });
        return (int)result == 1;
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RealRedisIntegrationCollection
    : ICollectionFixture<RealRedisFixture>
{
    public const string Name = "Real Redis integration tests";
}
