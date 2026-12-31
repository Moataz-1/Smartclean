using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.IntegrationTests.Fixtures;

namespace Smartclean.IntegrationTests.CleanCheck;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class CompanyCustomerConcurrencyTests
    : PostgreSqlIntegrationTestBase
{
    private readonly CustomerLinkGate _gate;

    public CompanyCustomerConcurrencyTests(
        PostgreSqlDatabaseFixture database)
        : this(database, new CustomerLinkGate())
    {
    }

    private CompanyCustomerConcurrencyTests(
        PostgreSqlDatabaseFixture database,
        CustomerLinkGate gate)
        : base(database, interceptors: new IInterceptor[] { gate })
    {
        _gate = gate;
    }

    [Fact]
    public async Task LinkCustomer_ConcurrentRequests_CreateOnlyOneLink()
    {
        var customer = await CreateUserAsync(
            role: AppRoles.Customer);

        using var setupScope = CreateScope();

        var repository = setupScope.ServiceProvider
            .GetRequiredService<ICompanyRepository>();

        var companyId = await repository.CreateAsync(new Company
            {
                Name = $"Concurrency-{Guid.NewGuid():N}",
                Street = "Teststraße",
                HouseNumber = "10",
                ZipCode = "38518",
                City = "Gifhorn",
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            }, TestContext.Current.CancellationToken);

        try
        {
            _gate.CompanyId = companyId;
            _gate.CustomerUserId = customer.Id;

            async Task<CompanyCustomerLinkResult> LinkAsync()
            {
                using var scope = CreateScope();

                var companyRepository = scope.ServiceProvider
                    .GetRequiredService<ICompanyRepository>();

                return await companyRepository.LinkCustomerAsync(
                    companyId,
                    customer.Id);
            }

            var results = await Task.WhenAll(
                LinkAsync(),
                LinkAsync());

            Assert.Equal(2, _gate.Arrivals);

            Assert.Single(results,
                result => result == CompanyCustomerLinkResult.Linked);

            var rejected = Assert.Single(
                results,
                result => result != CompanyCustomerLinkResult.Linked);

            Assert.Contains(
                rejected,
                new[]
                {
                    CompanyCustomerLinkResult.AlreadyLinked,
                    CompanyCustomerLinkResult.ConcurrencyConflict
                });

            await using var context = Database.CreateDbContext();

            var linkCount = await context.Set<CompanyCustomer>()
                .CountAsync(x =>
                    x.CompanyId == companyId &&
                    x.CustomerUserId == customer.Id, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(1, linkCount);
        }
        finally
        {
            // Cleanup must remain possible if the test itself was cancelled.
            using var cleanupTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            _gate.CompanyId = null;
            _gate.CustomerUserId = null;

            await using var context = Database.CreateDbContext();

            await context.Set<CompanyCustomer>()
                .Where(x => x.CompanyId == companyId)
                .ExecuteDeleteAsync(cancellationToken: cleanupTimeout.Token);

            await context.Set<Company>()
                .Where(x => x.Id == companyId)
                .ExecuteDeleteAsync(cancellationToken: cleanupTimeout.Token);
        }
    }

    private sealed class CustomerLinkGate
        : SaveChangesInterceptor
    {
        private int _arrivals;

        private readonly TaskCompletionSource<bool> _bothArrived =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int? CompanyId { get; set; }

        public string? CustomerUserId { get; set; }

        public int Arrivals => Volatile.Read(ref _arrivals);

        public override async ValueTask<InterceptionResult<int>>
            SavingChangesAsync(
                DbContextEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default)
        {
            if (CompanyId.HasValue &&
                CustomerUserId is not null &&
                eventData.Context?.ChangeTracker
                    .Entries<CompanyCustomer>()
                    .Any(entry =>
                        entry.State == EntityState.Added &&
                        entry.Entity.CompanyId == CompanyId.Value &&
                        entry.Entity.CustomerUserId == CustomerUserId) == true)
            {
                if (Interlocked.Increment(ref _arrivals) == 2)
                {
                    _bothArrived.TrySetResult(true);
                }

                await _bothArrived.Task.WaitAsync(
                    TimeSpan.FromSeconds(15),
                    cancellationToken);
            }

            return result;
        }
    }
}