using Microsoft.AspNetCore.Identity;
using Smartclean.API.Extensions;
using Smartclean.infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApiServices(builder.Environment);
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

await app.SeedApplicationDataAsync();
app.UseApiPipeline();

app.Run();

