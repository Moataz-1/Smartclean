using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.infrastructure.Extensions;

namespace Smartclean.infrastructure
{
    public static class InfrastructureRegistration
    {
        public static IServiceCollection AddInfrastructure(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddRepositoryServices();
            services.AddDataServices(configuration);
            services.AddAuthenticationServices(configuration);

            return services;
        }
    }
}

