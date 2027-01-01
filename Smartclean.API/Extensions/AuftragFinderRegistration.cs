using Smartclean.Application.Interfaces.AuftragFinder;
using Smartclean.Application.Services.AuftragFinder;
using Smartclean.infrastructure.Repositories.AuftragFinder;

namespace Smartclean.API.Extensions;

public static class AuftragFinderRegistration
{
    public static IServiceCollection AddAuftragFinder(this IServiceCollection services,IWebHostEnvironment environment,IConfiguration configuration)
    {
        var enabled=environment.IsDevelopment()&&configuration.GetValue<bool>("AuftragFinder:AllowSynthetic");
        var limit=configuration.GetValue<int?>("AuftragFinder:SyntheticDailyAiLimit")??0;
        services.AddSingleton(new OpportunitySettings(enabled,limit is >=0 and <=1000?limit:0));
        services.AddSingleton<IOpportunityDataSource,SyntheticOpportunitySource>();
        services.AddSingleton<IOpportunityAnalysisProvider,SyntheticOpportunityAnalysisProvider>();
        services.AddScoped<IOpportunityFinder,OpportunityRepository>();
        if(enabled)services.AddHostedService<AuftragFinderWorker>();
        return services;
    }
}

public sealed class AuftragFinderWorker(IServiceScopeFactory scopes,ILogger<AuftragFinderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while(await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope=scopes.CreateAsyncScope();
                    var finder=scope.ServiceProvider.GetRequiredService<IOpportunityFinder>();
                    await finder.RunDailyAsync(DateTime.UtcNow,stoppingToken);
                }
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
                catch(Exception ex){logger.LogWarning("Synthetic AuftragFinder run failed ({FailureType}); retry on next tick.",ex.GetType().Name);}
            }
        }
        catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){}
    }
}
