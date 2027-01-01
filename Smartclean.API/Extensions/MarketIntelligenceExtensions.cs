using Smartclean.Application.Interfaces.MarketIntelligence;
using Smartclean.Application.Services.MarketIntelligence;
using Smartclean.infrastructure.Repositories.MarketIntelligence;

namespace Smartclean.API.Extensions;

public static class MarketIntelligenceExtensions
{
    public static IServiceCollection AddMarketIntelligence(this IServiceCollection services,
        IWebHostEnvironment environment, IConfiguration configuration)
    {
        // Market workflows deliberately cannot activate external data access or billable AI.
        var development = environment.IsDevelopment();
        services.AddSingleton(new MarketSettings(
            development && configuration.GetValue<bool>("MarketIntelligence:AllowSyntheticImport"),
            development && configuration.GetValue<bool>("MarketIntelligence:AllowManualImport"),
            development ? Math.Clamp(configuration.GetValue<int>("MarketIntelligence:SyntheticDailyLimit"), 0, 1000) : 0));
        services.AddSingleton<IMarketAnalysisProvider, SyntheticMarketAnalysisProvider>();
        services.AddSingleton<IMarketDataSource, SyntheticMarketDataSource>();
        services.AddScoped<IMarketIntelligence, MarketIntelligenceRepository>();
        if (development && configuration.GetValue<bool>("MarketIntelligence:AllowSyntheticImport") &&
            configuration.GetValue<bool>("MarketIntelligence:EnableWeeklyWorker"))
            services.AddHostedService<MarketWeeklyWorker>();
        return services;
    }
}
