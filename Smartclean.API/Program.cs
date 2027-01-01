using Smartclean.API.Extensions;
using Smartclean.infrastructure;

var builder = WebApplication.CreateBuilder(args);
var allowedHosts = builder.Configuration["AllowedHosts"]?
    .Split(';', StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries);

if (allowedHosts is null ||
    allowedHosts.Length == 0 ||
    allowedHosts.Any(host =>
        host.Contains('*') ||
        host == "0.0.0.0" ||
        host == "[::]" ||
        host == "::"))
{
    throw new InvalidOperationException(
        "Explicit AllowedHosts must be configured.");
}
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
});

builder.Services.AddApiServices(builder.Environment, builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddMarketIntelligence(builder.Environment, builder.Configuration);

var app = builder.Build();

await app.SeedApplicationDataAsync();
app.UseApiPipeline();

app.Run();

