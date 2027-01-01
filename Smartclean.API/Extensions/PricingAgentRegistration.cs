using Smartclean.Application.Interfaces.PricingAgent;
using Smartclean.infrastructure.Repositories.PricingAgent;

namespace Smartclean.API.Extensions;

public static class PricingAgentRegistration
{
    public static IServiceCollection AddPricingAgent(this IServiceCollection services,IWebHostEnvironment environment,IConfiguration configuration)
    {
        // Only a deliberately enabled development test module. Real quote-data activation is a separate release decision.
        var enabled=environment.IsDevelopment()&&configuration.GetValue<bool>("PricingAgent:AllowSynthetic");
        services.AddSingleton(new PricingAgentSettings(enabled,true));
        services.AddScoped<IPricingAgent,PricingRepository>();
        return services;
    }
}
