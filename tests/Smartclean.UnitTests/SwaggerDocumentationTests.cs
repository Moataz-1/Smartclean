using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi.Models;
using Smartclean.API.Controllers.CleanCheck;
using Smartclean.API.Extensions;
using Swashbuckle.AspNetCore.Swagger;

namespace Smartclean.UnitTests;

public sealed class SwaggerDocumentationTests
{
    [Fact]
    public async Task Swagger_DescribesEveryOperationInEnglishAndGerman()
    {
        // Generate the real OpenAPI document from MVC metadata, without
        // starting a server or connecting to PostgreSQL, Redis or SMTP.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(CompaniesController).Assembly.GetName().Name!,
            EnvironmentName = "Development",
            ContentRootPath = AppContext.BaseDirectory
        });

        builder.Services.AddControllers()
            .AddApplicationPart(typeof(CompaniesController).Assembly);
        builder.Services.AddSmartcleanSwagger();

        await using var app = builder.Build();
        app.MapControllers();

        var document = app.Services.GetRequiredService<ISwaggerProvider>()
            .GetSwagger("v1");

        var operations = document.Paths
            .SelectMany(path => path.Value.Operations.Select(operation =>
                (Path: path.Key, Method: operation.Key, Operation: operation.Value)))
            .ToArray();

        Assert.True(operations.Length >= 45,
            $"Expected at least 45 existing API operations, found {operations.Length}.");

        foreach (var item in operations)
        {
            var name = $"{item.Method} {item.Path}";
            Assert.False(string.IsNullOrWhiteSpace(item.Operation.Summary),
                $"Missing summary: {name}");

            var description = item.Operation.Description ?? string.Empty;
            var english = description.IndexOf("**English**:", StringComparison.Ordinal);
            var german = description.IndexOf("**Deutsch**:", StringComparison.Ordinal);

            Assert.True(english >= 0 && german > english &&
                !string.IsNullOrWhiteSpace(description[(english + "**English**:".Length)..german]) &&
                !string.IsNullOrWhiteSpace(description[(german + "**Deutsch**:".Length)..]),
                $"Missing or empty bilingual description: {name}");

            if (item.Method is OperationType.Post or OperationType.Put or OperationType.Delete or OperationType.Patch)
            {
                Assert.Contains(item.Operation.Parameters, parameter =>
                    parameter.Name == "X-CSRF-TOKEN" &&
                    parameter.In == ParameterLocation.Header &&
                    parameter.Required);
            }
        }

        Assert.Contains("/health/live", document.Info.Description);
        Assert.Contains("/health/ready", document.Info.Description);

        var grantAccess = document.Paths["/api/companies/{companyId}/locations/{locationId}/customers"]
            .Operations[OperationType.Post];
        Assert.Contains("companyCustomerId", grantAccess.Description);
    }
}
