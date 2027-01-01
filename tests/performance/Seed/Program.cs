using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Entities.Product;
using Smartclean.infrastructure.Data;
using Smartclean.infrastructure.Data.Seed;
using Smartclean.infrastructure.Repositories;
using StackExchange.Redis;

static string Required(string key) =>
    Environment.GetEnvironmentVariable(key) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Missing {key}.");

var connection = new NpgsqlConnectionStringBuilder(Required("ConnectionStrings__Smartclean"));
if (connection.Host != "127.0.0.1" ||
    connection.Database != "smartclean_performance_test" ||
    connection.Username != "smartclean_perf_test" ||
    connection.Port != 5432 ||
    Required("ConnectionStrings__Redis") != "127.0.0.1:6379")
{
    throw new InvalidOperationException("Only dedicated loopback test services are permitted.");
}

var email = Required("SMARTCLEAN_PERF_EMAIL");
if (!email.EndsWith("@example.invalid", StringComparison.Ordinal))
    throw new InvalidOperationException("Use a synthetic email address.");

var services = new ServiceCollection();
services.AddLogging();
services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connection.ConnectionString));
services.AddIdentityCore<AppUser>(o => o.User.RequireUniqueEmail = true)
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>();

await using var provider = services.BuildServiceProvider(validateScopes: true);
await using var scope = provider.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

await db.Database.MigrateAsync();
await RoleSeeder.SeedRolesAsync(scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>());

if (await db.Users.AnyAsync() || await db.Products.CountAsync() != 1)
    throw new InvalidOperationException("Use a fresh disposable database.");

var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
var customer = new AppUser
{
    // Stable identifiers are only for disposable acceptance fixtures.
    Id = "07b856e5-5fcd-4deb-96a2-63e5d0d74310",
    UserName = "performance-customer",
    Email = email,
    Name = "Performance Customer",
    EmailConfirmed = true,
    IsApproved = true,
    LockoutEnabled = true
};
if (!(await users.CreateAsync(customer, Required("SMARTCLEAN_PERF_PASSWORD"))).Succeeded ||
    !(await users.AddToRoleAsync(customer, AppRoles.Customer)).Succeeded)
    throw new InvalidOperationException("Failed to provision synthetic customer.");

// Additional synthetic identities are opt-in for the HTTP regression suite only.
if (Environment.GetEnvironmentVariable("SMARTCLEAN_SEED_HTTP_CASES") == "true")
{
    foreach (var (testEmail, role) in new[]
    {
        ("http-second@example.invalid", AppRoles.Customer),
        ("http-admin@example.invalid", AppRoles.Admin),
        ("http-pending@example.invalid", AppRoles.Customer)
    })
    {
        var testUser = new AppUser
        {
            UserName = testEmail,
            Email = testEmail,
            Name = "HTTP regression fixture",
            EmailConfirmed = true,
            IsApproved = testEmail != "http-pending@example.invalid",
            LockoutEnabled = true
        };
        if (!(await users.CreateAsync(testUser, Required("SMARTCLEAN_PERF_PASSWORD"))).Succeeded ||
            !(await users.AddToRoleAsync(testUser, role)).Succeeded)
            throw new InvalidOperationException("Failed to provision synthetic HTTP test user.");
    }
}

// Restricted to the disposable Swagger CI fixture.
if (Environment.GetEnvironmentVariable("SMARTCLEAN_SEED_MARKET_CASES") == "true")
{
    const string marketEmail = "market-superadmin@example.invalid";
    var marketAdmin = new AppUser
    {
        UserName = marketEmail, Email = marketEmail, Name = "Synthetic Market SuperAdmin",
        EmailConfirmed = true, IsApproved = true, LockoutEnabled = true
    };
    if (!(await users.CreateAsync(marketAdmin, Required("SMARTCLEAN_PERF_PASSWORD"))).Succeeded ||
        !(await users.AddToRoleAsync(marketAdmin, AppRoles.SuperAdmin)).Succeeded)
        throw new InvalidOperationException("Failed to provision synthetic market administrator.");
}

// Employee identity used only in the isolated CC-05 Swagger and restore scenarios.
if (Environment.GetEnvironmentVariable("SMARTCLEAN_SEED_EMPLOYEE_CASES") == "true")
{
    foreach (var (employeeEmail, employeeName) in new[]
    {
        ("cc05-employee@example.invalid", "CC05 Test Employee"),
        ("cc05-second-employee@example.invalid", "CC05 Second Test Employee")
    })
    {
        var employee = new AppUser
        {
            UserName = employeeEmail,
            Email = employeeEmail,
            Name = employeeName,
            EmailConfirmed = true,
            IsApproved = true,
            LockoutEnabled = true
        };
        if (!(await users.CreateAsync(employee, Required("SMARTCLEAN_PERF_PASSWORD"))).Succeeded ||
            !(await users.AddToRoleAsync(employee, AppRoles.Employee)).Succeeded)
            throw new InvalidOperationException("Failed to provision synthetic employee.");
    }
}

var categories = Enumerable.Range(1, 20).Select(i => new Category
{
    Name = $"Performance Category {i:D2}",
    Description = "Synthetic data for performance tests"
}).ToList();
db.Categories.AddRange(categories);
await db.SaveChangesAsync();

var products = Enumerable.Range(1, 1000).Select(i => new Product
{
    Name = $"Performance Product {i:D4}",
    Description = "Synthetic cleaning product for performance tests",
    NewPrice = 10 + i % 100,
    CategoryId = categories[(i - 1) % categories.Count].Id,
    Photos = new List<Photo> { new() { ImageName = $"performance-{i:D4}.jpg" } }
}).ToList();
db.Products.AddRange(products);
await db.SaveChangesAsync();

using var redis = await ConnectionMultiplexer.ConnectAsync("127.0.0.1:6379");
var basketRepository = new CustomerBasketRepository(redis);
var basket = await basketRepository.UpdateBasketAsync(customer.Id, new List<BasketItem>
{
    new() { Id = products[0].Id, Quantity = 2, Name = products[0].Name,
        Price = products[0].NewPrice, Image = products[0].Photos[0].ImageName,
        Category = categories[0].Name }
});
if (basket is null) throw new InvalidOperationException("Could not seed Redis basket.");
Console.WriteLine("Seeded 1000 synthetic products, 20 categories and one customer basket (plus migration seed).");
