using Smartclean.Application.Interfaces;
using Smartclean.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.infrastructure.Repositories;
using Smartclean.infrastructure.Services;

namespace Smartclean.infrastructure.Extensions;

public static class RepositoryServiceExtensions
{
    public static IServiceCollection AddRepositoryServices(
        this IServiceCollection services)
    {
        services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IPhotoRepository, PhotoRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IAuth, AuthRepository>();
        services.AddScoped<IUserManagementRepository, UserManagementRepository>();
        services.AddScoped<ICustomerBasketRepository, CustomerBasketRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<IEmailReceiverService, GmailReceiverService>();
        services.AddScoped<IGenerateToken, GenerateToken>();
        services.AddSingleton<IImageManagementService, ImageManagementService>();

        return services;
    }
}

