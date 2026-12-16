using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Smartclean.infrastructure.Data;
using StackExchange.Redis;
using RedisDatabase = StackExchange.Redis.IDatabase;

namespace Smartclean.infrastructure.Repositories;

internal static class RedisCooldownEnqueue
{
    private const string CompareAndDeleteScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
            return redis.call('DEL', KEYS[1])
        end
        return 0
        """;

    public static async Task<(bool Reserved, Guid JobId)> TryEnqueueAsync(
        AppDbContext context,
        RedisDatabase redis,
        string key,
        TimeSpan cooldown,
        Func<Task<Guid>> enqueue,
        ILogger? logger)
    {
        var ownerToken = Guid.NewGuid().ToString("N");
        bool reserved;

        try
        {
            reserved = await redis.StringSetAsync(
                key,
                ownerToken,
                expiry: cooldown,
                when: When.NotExists);
        }
        catch
        {
            await TryReleaseAsync(redis, key, ownerToken, logger);
            throw;
        }

        if (!reserved)
        {
            return (false, Guid.Empty);
        }

        IDbContextTransaction transaction;
        try
        {
            transaction = await context.Database.BeginTransactionAsync();
        }
        catch
        {
            await TryReleaseAsync(redis, key, ownerToken, logger);
            throw;
        }

        try
        {
            Guid jobId;
            try
            {
                jobId = await enqueue();
            }
            catch
            {
                if (await TryRollbackAsync(transaction, logger))
                {
                    await TryReleaseAsync(redis, key, ownerToken, logger);
                }

                throw;
            }

            try
            {
                await transaction.CommitAsync();
                return (true, jobId);
            }
            catch (Exception exception)
            {
                logger?.LogWarning(
                    "Email job commit outcome is uncertain. ErrorType: {ErrorType}",
                    exception.GetType().Name);
                throw;
            }
        }
        finally
        {
            await TryDisposeAsync(transaction, logger);
        }
    }

    private static async Task<bool> TryRollbackAsync(
        IDbContextTransaction transaction,
        ILogger? logger)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return true;
        }
        catch (OperationCanceledException exception)
        {
            logger?.LogWarning(
                "Email job rollback was canceled; Redis cooldown was retained. ErrorType: {ErrorType}",
                exception.GetType().Name);
            return false;
        }
        catch (Exception exception)
        {
            logger?.LogWarning(
                "Email job rollback failed; Redis cooldown was retained. ErrorType: {ErrorType}",
                exception.GetType().Name);
            return false;
        }
    }

    private static async Task TryReleaseAsync(
        RedisDatabase redis,
        string key,
        string ownerToken,
        ILogger? logger)
    {
        try
        {
            await redis.ScriptEvaluateAsync(
                CompareAndDeleteScript,
                new RedisKey[] { key },
                new RedisValue[] { ownerToken });
        }
        catch (OperationCanceledException exception)
        {
            logger?.LogWarning(
                "Redis cooldown release was canceled; the original operation error is preserved. ErrorType: {ErrorType}",
                exception.GetType().Name);
        }
        catch (Exception exception)
        {
            logger?.LogWarning(
                "Redis cooldown release failed; the original operation error is preserved. ErrorType: {ErrorType}",
                exception.GetType().Name);
        }
    }

    private static async Task TryDisposeAsync(
        IDbContextTransaction transaction,
        ILogger? logger)
    {
        try
        {
            await transaction.DisposeAsync();
        }
        catch (OperationCanceledException exception)
        {
            logger?.LogWarning(
                "Email job transaction disposal was canceled; the primary operation result is preserved. ErrorType: {ErrorType}",
                exception.GetType().Name);
        }
        catch (Exception exception)
        {
            logger?.LogWarning(
                "Email job transaction disposal failed; the primary operation result is preserved. ErrorType: {ErrorType}",
                exception.GetType().Name);
        }
    }
}
