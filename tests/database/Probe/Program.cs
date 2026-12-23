using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Smartclean.Domain.Entities.Product;
using Smartclean.infrastructure.Data;

if (args.Length != 1 || args[0] is not ("restore" or "upgrade"))
    throw new InvalidOperationException("Specify restore or upgrade.");
var mode = args[0];
var connection = new NpgsqlConnectionStringBuilder(
    Environment.GetEnvironmentVariable("ConnectionStrings__Smartclean"));
var expectedDatabase = mode == "restore" ? "smartclean_restore_test" : "smartclean_migration_test";
if (connection.Host != "127.0.0.1" || connection.Port != 5432
    || connection.Username != "smartclean_perf_test" || connection.Database != expectedDatabase
    || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
    throw new InvalidOperationException("This probe is restricted to disposable CI test databases.");

await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
    .UseNpgsql(connection.ConnectionString).Options);
var migrations = db.Database.GetMigrations().ToArray();
if (migrations.Length < 2)
    throw new InvalidOperationException("Expected a migration history.");

if (mode == "upgrade")
{
    var migrator = db.GetService<IMigrator>();
    var previous = migrations[^2];
    await migrator.MigrateAsync(previous);
    if ((await db.Database.GetPendingMigrationsAsync()).Count() != 1)
        throw new InvalidOperationException("Expected one pending migration.");

    var marker = new Category { Name = "Migration probe", Description = "Synthetic upgrade data" };
    db.Categories.Add(marker);
    await db.SaveChangesAsync();
    var product = new Product
    {
        Name = "Migration probe product",
        Description = "Data must survive the upgrade",
        NewPrice = 42.37m,
        CategoryId = marker.Id
    };
    db.Products.Add(product);
    await db.SaveChangesAsync();
    await migrator.MigrateAsync(migrations[^1]);
    await db.Database.MigrateAsync(); // must be harmless on an already-current database
    db.ChangeTracker.Clear();
    var saved = await db.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id);
    if (saved.NewPrice != 42.37m || saved.CategoryId != marker.Id || saved.Name != "Migration probe product")
        throw new InvalidOperationException("Upgrade did not preserve existing data.");
    Console.WriteLine("PASS: penultimate-to-latest migration preserved synthetic product and category.");
}
else
{
    var before = await db.Products.CountAsync();
    if (before < 1000 || !await db.Users.AnyAsync())
        throw new InvalidOperationException("Restored synthetic data missing.");
    await db.Database.MigrateAsync();
    if (await db.Products.CountAsync() != before)
        throw new InvalidOperationException("Idempotent migration altered product count.");
    Console.WriteLine("PASS: restored database contains seeded catalog and users; idempotent migration preserved data.");
}

if ((await db.Database.GetPendingMigrationsAsync()).Any() ||
    !(await db.Database.GetAppliedMigrationsAsync()).SequenceEqual(migrations))
    throw new InvalidOperationException("Migration history does not match the model.");
Console.WriteLine($"PASS: all {migrations.Length} migrations applied; zero pending.");
