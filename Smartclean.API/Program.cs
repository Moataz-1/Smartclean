using Microsoft.Extensions.FileProviders;
using Smartclean.API.Middleware;
using Smartclean.infrastructure;
using Microsoft.AspNetCore.Identity;
using Smartclean.infrastructure.Data.Seed;
using Smartclean.core.Entities;
using Smartclean.infrastructure.Data;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddCors(op =>
{
    op.AddPolicy("CORSPolicy", builder =>
    {
        builder.AllowAnyHeader().AllowAnyMethod().AllowCredentials().WithOrigins("https://localhost:4200");
    });
});

builder.Services.AddMemoryCache();
builder.Services.AddControllers();
builder.Services.AddSingleton<IFileProvider>(builder.Environment.WebRootFileProvider);
builder.Services.AddInfrastructure(builder.Configuration);
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddAutoMapper(_ => { }, AppDomain.CurrentDomain.GetAssemblies());
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var roleManager = scope.ServiceProvider
        .GetRequiredService<RoleManager<IdentityRole>>();

    var userManager = scope.ServiceProvider
        .GetRequiredService<UserManager<AppUser>>();

    var context = scope.ServiceProvider
        .GetRequiredService<AppDbContext>();

    await RoleSeeder.SeedRolesAsync(roleManager);

    await SuperAdminSeeder.SeedSuperAdminAsync(
        userManager,
        app.Configuration,
        context
    );
}
// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseCors("CORSPolicy");

app.UseMiddleware<ExceptionsMiddleware>();
app.UseAuthentication();
app.UseAuthorization();


app.UseStaticFiles();
app.UseStatusCodePagesWithReExecute("/errors/{0}");

app.UseHttpsRedirection();
app.MapControllers();

app.Run();
