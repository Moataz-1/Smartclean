using Smartclean.Application.Interfaces.MarketIntelligence;

namespace Smartclean.API.Extensions;

// Registered only with an explicit Development-only flag. The database schedule defaults to off.
internal sealed class MarketWeeklyWorker(IServiceScopeFactory scopes,ILogger<MarketWeeklyWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope=scopes.CreateAsyncScope();
                    var market=scope.ServiceProvider.GetRequiredService<IMarketIntelligence>();
                    await market.RunWeeklyAsync(DateTime.UtcNow,stoppingToken);
                }
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
                catch(Exception)
                {
                    // No source data, traces containing input, or provider keys are logged.
                    logger.LogWarning("Local Market Intelligence weekly check did not complete; next tick may retry.");
                }
            }
        }
        catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { }
    }
}
