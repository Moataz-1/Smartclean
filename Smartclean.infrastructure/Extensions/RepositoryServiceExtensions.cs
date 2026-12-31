using Microsoft.Extensions.DependencyInjection;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Application.Services;
using Smartclean.Application.Services.CleanCheck;
using Smartclean.infrastructure.Repositories;
using Smartclean.infrastructure.Repositories.CleanCheck;
using Smartclean.infrastructure.Services;
using Smartclean.infrastructure.Services.EmailAgent;
using Smartclean.Application.Interfaces.EmailAgent;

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
        services.AddScoped<IEmailQueueRepository, EmailQueueRepository>();
        services.AddScoped<IEmailJobProcessor, EmailJobProcessor>();
        services.AddScoped<IEmailReceiverService, GmailReceiverService>();
        services.AddScoped<IGenerateToken, GenerateToken>();
        services.AddSingleton<IImageManagementService, ImageManagementService>();
        services.AddScoped<ICompanyRepository, CompanyRepository>();

        services.AddScoped<ICompanyService, CompanyService>();
        services.AddScoped<ICleaningLocationRepository, CleaningLocationRepository>();

        services.AddScoped<ICleaningLocationService, CleaningLocationService>();
        services.AddScoped<IContractRepository, ContractRepository>();

        services.AddScoped<IContractService, ContractService>();
        services.AddScoped<IEmployeeAssignmentRepository, EmployeeAssignmentRepository>();
        services.AddScoped<IEmployeeAssignmentService, EmployeeAssignmentService>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AgentProtection>();
        services.AddScoped<IInboxSource, GmailInboxSource>();
        services.AddScoped<InboxSynchronizer>();
        services.AddScoped<AgentWorkflow>();
        services.AddScoped<ILocalPdfExtractor, LocalPdfExtractor>();
        services.AddHttpClient<IEmailAnalysisProvider, CloudEmailAnalysisProvider>()
            .RedactLoggedHeaders(_ => true)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<IContractFinanceWorkflow, ContractFinanceRepository>();
        services.AddScoped<ICleaningWorkflow, CleaningWorkflowRepository>();
        services.AddScoped<IEvaluationWorkflow, EvaluationWorkflowRepository>();
        services.AddSingleton<ComplaintSla>();
        services.AddScoped<IQualityManagement, QualityManagementRepository>();
        services.AddScoped<ICleanCheckDashboard, CleanCheckDashboardRepository>();
        services.AddScoped<MonthlyOperationsRepository>();
        services.AddScoped<IMonthlyOperations>(sp => sp.GetRequiredService<MonthlyOperationsRepository>());
        services.AddScoped<IReportMailSource>(sp => sp.GetRequiredService<MonthlyOperationsRepository>());
        return services;
    }
}
