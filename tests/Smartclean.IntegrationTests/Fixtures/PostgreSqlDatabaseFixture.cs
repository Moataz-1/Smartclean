using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Smartclean.IntegrationTests.Configuration;
using Smartclean.infrastructure.Data;
using Xunit;

namespace Smartclean.IntegrationTests.Fixtures;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PostgreSqlIntegrationCollection
    : ICollectionFixture<PostgreSqlDatabaseFixture>
{
    public const string Name = "PostgreSQL integration tests";
}

public sealed class PostgreSqlDatabaseFixture : IAsyncLifetime
{
    private DbContextOptions<AppDbContext>? _options;

    public async ValueTask InitializeAsync()
    {
        var connectionString =
            IntegrationTestConfiguration.GetPostgreSqlTestConnectionString();

        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        await using var context = CreateDbContext();
        await context.Database.MigrateAsync();
        await context.Database.ExecuteSqlRawAsync(
            "DELETE FROM \"EmailJobs\"");
    }

    public AppDbContext CreateDbContext(params IInterceptor[] interceptors)
    {
        if (_options is null)
        {
            throw new InvalidOperationException(
                "The PostgreSQL integration-test fixture is not initialized.");
        }

        var options = interceptors.Length == 0
            ? _options
            : new DbContextOptionsBuilder<AppDbContext>(_options)
                .AddInterceptors(interceptors)
                .Options;

        return new AppDbContext(options);
    }

    public async Task ResetEmailJobsAsync()
    {
        await using var context = CreateDbContext();
        await context.EmailJobs.ExecuteDeleteAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_options is null)
        {
            return;
        }

        await using var context = CreateDbContext();
        await context.EmailJobs.ExecuteDeleteAsync();
    }
}
