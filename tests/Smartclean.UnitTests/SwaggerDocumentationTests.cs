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
    public async Task Swagger_DescribesEveryOperationInGermanWithoutRenamingTheApi()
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

        Assert.True(operations.Length >= 54,
            $"Expected at least 54 existing API operations, found {operations.Length}.");

        foreach (var item in operations)
        {
            var name = $"{item.Method} {item.Path}";
            Assert.False(string.IsNullOrWhiteSpace(item.Operation.Summary),
                $"Missing summary: {name}");

            var description = item.Operation.Description ?? string.Empty;
            const string germanMarker = "**Deutsch**:";
            Assert.StartsWith(germanMarker, description);
            Assert.False(string.IsNullOrWhiteSpace(description[germanMarker.Length..]),
                $"Missing German description: {name}");
            Assert.DoesNotContain("**English**:", description);
            var allowedTags = new[]
            {
                "KI-Marktanalyse",
                "Benutzerkonto", "Warenkorb", "Produktkategorien",
                "Reinigungsstandorte", "Unternehmen", "Verträge", "Vertragsfinanzen",
                "E-Mails", "Fehlermeldungen", "Produkte", "Benutzerverwaltung", "Mitarbeiterzuordnungen", "Standortzugriff", "Reinigungspläne", "Reinigungsdurchführung", "Standortbewertungen", "Öffentliche Bewertungen", "Reklamationen", "Büro-Zustandsprüfung", "Monatsberichte", "Mitarbeiterprämien", "Benachrichtigungen", "CleanCheck-Übersicht", "Unternehmensverlauf"
            };
            var tag = Assert.Single(item.Operation.Tags);
            Assert.Contains(tag.Name, allowedTags);

            if (item.Method is OperationType.Post or OperationType.Put or OperationType.Delete or OperationType.Patch)
            {
                Assert.Contains(item.Operation.Parameters, parameter =>
                    parameter.Name == "X-CSRF-TOKEN" &&
                    parameter.In == ParameterLocation.Header &&
                    parameter.Required &&
                    parameter.Description == "Anfragetoken von /api/Account/csrf-token.");
            }
        }

        Assert.DoesNotContain("**English**:", document.Info.Description);
        Assert.Contains("/health/live", document.Info.Description);
        Assert.Contains("/health/ready", document.Info.Description);

        var grantAccess = document.Paths["/api/companies/{companyId}/locations/{locationId}/customers"]
            .Operations[OperationType.Post];
        Assert.Contains("companyCustomerId", grantAccess.Description);
        Assert.Equal("Reinigungsstandorte", Assert.Single(grantAccess.Tags).Name);

        var contractsPath = document.Paths["/api/companies/{companyId}/contracts"];
        Assert.Equal("Verträge", Assert.Single(contractsPath.Operations[OperationType.Get].Tags).Name);
        Assert.Equal("Verträge eines Unternehmens auflisten",
            contractsPath.Operations[OperationType.Get].Summary);
        Assert.Contains(contractsPath.Operations[OperationType.Get].Parameters,
            parameter => parameter.Name == "companyId" &&
                parameter.Description == "Numerische Kennung des Unternehmens.");
        Assert.Equal("Erfolgreich verarbeitet",
            contractsPath.Operations[OperationType.Get].Responses["200"].Description);

        var finances = document.Paths["/api/companies/{companyId}/contracts/{contractId}/months"];
        Assert.Equal("Vertragsfinanzen", Assert.Single(finances.Operations[OperationType.Get].Tags).Name);
        Assert.Contains("Prämienobergrenzen", finances.Operations[OperationType.Get].Description);

        var assignments = document.Paths["/api/companies/{companyId}/locations/{locationId}/employee-assignments"];
        Assert.Equal("Mitarbeiterzuordnungen", Assert.Single(assignments.Operations[OperationType.Post].Tags).Name);
        Assert.Contains("Stammkraft", assignments.Operations[OperationType.Post].Description);
        Assert.Contains("Vertretung", document.Components.Schemas["EmployeeAssignmentType"].Description);

        var writeSchema = document.Components.Schemas["ContractWriteDTO"];
        Assert.Equal("Vertragsdaten", writeSchema.Title);
        Assert.Equal("Eindeutige Vertragsnummer.",
            writeSchema.Properties["contractNumber"].Description);
        Assert.Equal("Beginn der vereinbarten Laufzeit.",
            writeSchema.Properties["startDate"].Description);
        Assert.Contains("0 = Entwurf", document.Components.Schemas["ContractStatus"].Description);
        Assert.Contains("Employee = Mitarbeiter",
            document.Components.Schemas["CreateUserDTO"].Properties["role"].Description);
    }
}
