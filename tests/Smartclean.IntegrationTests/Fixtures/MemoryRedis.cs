using System.Collections.Concurrent;
using System.Reflection;
using StackExchange.Redis;

namespace Smartclean.IntegrationTests.Fixtures;

public sealed class MemoryRedis
{
    private readonly ConcurrentDictionary<string, (string Value, DateTimeOffset? ExpiresAt)> _values = new();

    public IConnectionMultiplexer Connection { get; }
    public IReadOnlyCollection<string> Keys => _values.Keys.ToArray();
    public bool FailNextCompareAndDelete { get; set; }
    public bool CancelNextCompareAndDelete { get; set; }

    public string? GetValue(string key)
    {
        lock (_values)
        {
            if (!_values.TryGetValue(key, out var current))
            {
                return null;
            }

            if (current.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                _values.TryRemove(key, out _);
                return null;
            }

            return current.Value;
        }
    }

    public MemoryRedis()
    {
        var connection = DispatchProxy.Create<
            IConnectionMultiplexer,
            MemoryRedisConnectionProxy>();
        ((MemoryRedisConnectionProxy)(object)connection).Owner = this;
        Connection = connection;
    }

    public void Expire(string key) => _values.TryRemove(key, out _);

    private IDatabase CreateDatabase()
    {
        var database = DispatchProxy.Create<IDatabase, MemoryRedisDatabaseProxy>();
        ((MemoryRedisDatabaseProxy)(object)database).Owner = this;
        return database;
    }

    private bool SetIfAbsent(string key, string value, TimeSpan? expiry)
    {
        lock (_values)
        {
            if (_values.TryGetValue(key, out var current))
            {
                if (current.ExpiresAt is null ||
                    current.ExpiresAt > DateTimeOffset.UtcNow)
                {
                    return false;
                }

                _values.TryRemove(key, out _);
            }

            _values[key] = (
                value,
                expiry is null ? null : DateTimeOffset.UtcNow.Add(expiry.Value));
            return true;
        }
    }

    private bool CompareAndDelete(string key, string expectedValue)
    {
        lock (_values)
        {
            if (!_values.TryGetValue(key, out var current) ||
                !string.Equals(current.Value, expectedValue, StringComparison.Ordinal))
            {
                return false;
            }

            return _values.TryRemove(key, out _);
        }
    }

    private bool SetUnlessDifferent(string key, string value, TimeSpan? expiry)
    {
        lock (_values)
        {
            if (_values.TryGetValue(key, out var current) &&
                current.ExpiresAt > DateTimeOffset.UtcNow &&
                !string.Equals(current.Value, value, StringComparison.Ordinal))
            {
                return false;
            }

            _values[key] = (
                value,
                expiry is null ? null : DateTimeOffset.UtcNow.Add(expiry.Value));
            return true;
        }
    }

    public class MemoryRedisConnectionProxy : DispatchProxy
    {
        public MemoryRedis? Owner { get; set; }

        protected override object? Invoke(
            MethodInfo? targetMethod,
            object?[]? args)
        {
            if (targetMethod?.Name == nameof(IConnectionMultiplexer.GetDatabase))
            {
                return Owner!.CreateDatabase();
            }

            throw new NotSupportedException(
                $"Redis test double does not support {targetMethod?.Name}.");
        }
    }

    public class MemoryRedisDatabaseProxy : DispatchProxy
    {
        public MemoryRedis? Owner { get; set; }

        protected override object? Invoke(
            MethodInfo? targetMethod,
            object?[]? args)
        {
            if (targetMethod?.Name == nameof(IDatabase.StringSetAsync))
            {
                var key = ((RedisKey)args![0]!).ToString();
                var value = ((RedisValue)args[1]!).ToString();
                var expiry = args[2] as TimeSpan?;
                var when = (When)args[3]!;
                var added = when == When.NotExists
                    ? Owner!.SetIfAbsent(key, value, expiry)
                    : Owner!.SetUnlessDifferent(key, value, expiry);

                return Task.FromResult(added);
            }

            if (targetMethod?.Name == nameof(IDatabase.ScriptEvaluateAsync))
            {
                var script = args![0]?.ToString() ?? string.Empty;
                var keys = (RedisKey[])args[1]!;
                var values = (RedisValue[])args[2]!;
                var key = keys[0].ToString();

                if (script.Contains(
                    "redis.call('DEL'",
                    StringComparison.OrdinalIgnoreCase))
                {
                    if (Owner!.CancelNextCompareAndDelete)
                    {
                        Owner.CancelNextCompareAndDelete = false;
                        throw new OperationCanceledException(
                            "Injected Redis compare-and-delete cancellation.");
                    }

                    if (Owner.FailNextCompareAndDelete)
                    {
                        Owner.FailNextCompareAndDelete = false;
                        throw new IOException(
                            "Injected Redis compare-and-delete failure.");
                    }

                    var deleted = Owner.CompareAndDelete(
                        key,
                        values[0].ToString());
                    return Task.FromResult(RedisResult.Create(
                        (RedisValue)(deleted ? 1 : 0)));
                }

                var value = values[0].ToString();
                var expirySeconds = (int)values[1];
                var allowed = Owner!.SetUnlessDifferent(
                    key,
                    value,
                    TimeSpan.FromSeconds(expirySeconds));
                var result = RedisResult.Create((RedisValue)(allowed ? 1 : 0));
                return Task.FromResult(result);
            }

            throw new NotSupportedException(
                $"Redis test double does not support {targetMethod?.Name}.");
        }
    }
}
