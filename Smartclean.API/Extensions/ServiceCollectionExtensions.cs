using Microsoft.Extensions.FileProviders;

namespace Smartclean.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApiServices(
        this IServiceCollection services,
        IWebHostEnvironment environment)
    {
        services.AddCors(options =>
        {
            options.AddPolicy("CORSPolicy", policy =>
            {
                policy
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials()
                    .WithOrigins("https://localhost:4200");
            });
        });

        services.AddMemoryCache();
        services.AddControllers();
        services.AddSingleton<IFileProvider>(environment.WebRootFileProvider);
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen();
        services.AddAutoMapper(_ => { }, AppDomain.CurrentDomain.GetAssemblies());

        return services;
    }
}

