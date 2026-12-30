using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.IntegrationTests.Fixtures;

namespace Smartclean.IntegrationTests.CleanCheck;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class LocationAccessConcurrencyTests
    : PostgreSqlIntegrationTestBase
{
    private readonly LocationAccessGate _gate;

    public LocationAccessConcurrencyTests(
        PostgreSqlDatabaseFixture database)
        : this(database, new LocationAccessGate())
    {
    }

    private LocationAccessConcurrencyTests(
        PostgreSqlDatabaseFixture database,
        LocationAccessGate gate)
        : base(database, interceptors: new IInterceptor[] { gate })
    {
        _gate = gate;
    }

    [Fact]
    public async Task GrantAccess_ConcurrentRequests_CreateOnlyOneAccess()
    {
        var customer = await CreateUserAsync(
            role: AppRoles.Customer);

        using var setupScope = CreateScope();

        var companies = setupScope.ServiceProvider
            .GetRequiredService<ICompanyRepository>();

        var locations = setupScope.ServiceProvider
            .GetRequiredService<ICleaningLocationRepository>();

        var companyId = await companies.CreateAsync(new Company
            {
                Name = $"CC03-Concurrency-{Guid.NewGuid():N}",
                Street = "Teststraße",
                HouseNumber = "10",
                ZipCode = "38518",
                City = "Gifhorn",
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            }, TestContext.Current.CancellationToken);

        try
        {
            var createResult = await locations.CreateAsync(new CleaningLocation
                {
                    CompanyId = companyId,
                    Name = $"Location-{Guid.NewGuid():N}",
                    Street = "Teststraße",
                    HouseNumber = "20",
                    ZipCode = "38518",
                    City = "Gifhorn",
                    AreaInSquareMeters = 150,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                }, TestContext.Current.CancellationToken);

            Assert.Equal(
                CleaningLocationWriteResult.Success,
                createResult.Status);

            var locationId = createResult.LocationId
                ?? throw new InvalidOperationException(
                    "Location ID is missing.");

            Assert.Equal(
                CompanyCustomerLinkResult.Linked,
                await companies.LinkCustomerAsync(companyId, customer.Id, TestContext.Current.CancellationToken));

            var customers = await companies.GetCustomersAsync(companyId, new CompanyCustomerParams(), TestContext.Current.CancellationToken);

            Assert.NotNull(customers);

            var membership = Assert.Single(customers.Items);

            Assert.Equal(
                customer.Id, membership.CustomerUserId);

            var membershipId = membership.Id;

            _gate.CompanyId = companyId;
            _gate.LocationId = locationId;
            _gate.CompanyCustomerId = membershipId;

            async Task<LocationAccessGrantResult> GrantAsync()
            {
                using var scope = CreateScope();

                var repository = scope.ServiceProvider
                    .GetRequiredService<ICleaningLocationRepository>();

                return await repository.GrantAccessAsync(
                    companyId,
                    locationId,
                    membershipId);
            }

            // Execute both operations concurrently
            var results = await Task.WhenAll(
                GrantAsync(),
                GrantAsync());

            // Both operations must reach the save point
            Assert.Equal(2, _gate.Arrivals);

            // Exactly one operation must succeed
            Assert.Single(
                results,
                result => result == LocationAccessGrantResult.Granted);

            var rejected = Assert.Single(
                results,
                result => result != LocationAccessGrantResult.Granted);

            Assert.Contains(
                rejected,
                new[]
                {
                    LocationAccessGrantResult.AlreadyGranted,
                    LocationAccessGrantResult.ConcurrencyConflict
                });

            // Verify database integrity
            await using var context = Database.CreateDbContext();

            var accessCount =
                await context.Set<CustomerLocationAccess>()
                    .CountAsync(x =>
                        x.CompanyId == companyId &&
                        x.LocationId == locationId &&
                        x.CompanyCustomerId == membershipId, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(1, accessCount);
        }
        finally
        {
            // Cleanup must remain possible if the test itself was cancelled.
            using var cleanupTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            _gate.CompanyId = null;
            _gate.LocationId = null;
            _gate.CompanyCustomerId = null;

            await using var context = Database.CreateDbContext();

            await context.Set<CustomerLocationAccess>()
                .Where(x => x.CompanyId == companyId)
                .ExecuteDeleteAsync(cancellationToken: cleanupTimeout.Token);

            await context.Set<CleaningLocation>()
                .Where(x => x.CompanyId == companyId)
                .ExecuteDeleteAsync(cancellationToken: cleanupTimeout.Token);

            await context.Set<CompanyCustomer>()
                .Where(x => x.CompanyId == companyId)
                .ExecuteDeleteAsync(cancellationToken: cleanupTimeout.Token);

            await context.Set<Company>()
                .Where(x => x.Id == companyId)
                .ExecuteDeleteAsync(cancellationToken: cleanupTimeout.Token);
        }
    }

    private sealed class LocationAccessGate
        : SaveChangesInterceptor
    {
        private int _arrivals;

        private readonly TaskCompletionSource<bool> _bothArrived =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int? CompanyId { get; set; }

        public int? LocationId { get; set; }

        public int? CompanyCustomerId { get; set; }

        public int Arrivals => Volatile.Read(ref _arrivals);

        public override async ValueTask<InterceptionResult<int>>
            SavingChangesAsync(
                DbContextEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default)
        {
            if (CompanyId.HasValue &&
                LocationId.HasValue &&
                CompanyCustomerId.HasValue &&
                eventData.Context?.ChangeTracker
                    .Entries<CustomerLocationAccess>()
                    .Any(entry =>
                        entry.State == EntityState.Added &&
                        entry.Entity.CompanyId == CompanyId.Value &&
                        entry.Entity.LocationId == LocationId.Value &&
                        entry.Entity.CompanyCustomerId ==
                            CompanyCustomerId.Value) == true)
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