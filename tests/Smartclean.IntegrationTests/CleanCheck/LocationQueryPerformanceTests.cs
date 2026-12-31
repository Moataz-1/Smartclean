using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.infrastructure.Data;
using Smartclean.IntegrationTests.Fixtures;
using System.Data.Common;

namespace Smartclean.IntegrationTests.CleanCheck;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class LocationQueryPerformanceTests
    : PostgreSqlIntegrationTestBase
{
    private readonly QueryCounter _counter;

    public LocationQueryPerformanceTests(
        PostgreSqlDatabaseFixture database)
        : this(database, new QueryCounter())
    {
    }

    private LocationQueryPerformanceTests(
        PostgreSqlDatabaseFixture database,
        QueryCounter counter)
        : base(database, interceptors: new IInterceptor[] { counter })
    {
        _counter = counter;
    }

    [Fact]
    public async Task LocationQueries_DoNotCauseNPlusOne()
    {
        const int recordCount = 12;

        var customerIds = new List<string>();
        var locationIds = new List<int>();

        var companyId = 0;

        try
        {
            // Create test customers
            for (var i = 0; i < recordCount; i++)
            {
                var customer = await CreateUserAsync(
                    role: AppRoles.Customer);

                customerIds.Add(customer.Id);
            }

            // Prepare test data
            await using (var context = Database.CreateDbContext())
            {
                var company = new Company
                {
                    Name = $"CC03-Performance-{Guid.NewGuid():N}",
                    Street = "Teststraße",
                    HouseNumber = "10",
                    ZipCode = "38518",
                    City = "Gifhorn",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                };

                context.Set<Company>().Add(company);

                await context.SaveChangesAsync(TestContext.Current.CancellationToken);

                companyId = company.Id;

                var locations = Enumerable.Range(0, recordCount)
                    .Select(i => new CleaningLocation
                    {
                        CompanyId = companyId,
                        Name = $"Location-{i:D2}",
                        Street = "Teststraße",
                        HouseNumber = "20",
                        ZipCode = "38518",
                        City = "Gifhorn",
                        AreaInSquareMeters = 150.50m,
                        IsActive = true,
                        CreatedAtUtc = DateTime.UtcNow
                    })
                    .ToList();

                var memberships = customerIds
                    .Select(customerId => new CompanyCustomer
                    {
                        CompanyId = companyId,
                        CustomerUserId = customerId,
                        CreatedAtUtc = DateTime.UtcNow
                    })
                    .ToList();

                context.Set<CleaningLocation>()
                    .AddRange(locations);

                context.Set<CompanyCustomer>()
                    .AddRange(memberships);

                await context.SaveChangesAsync(TestContext.Current.CancellationToken);

                locationIds.AddRange(
                    locations.Select(x => x.Id));

                // First location: 12 customers
                foreach (var membership in memberships)
                {
                    context.Set<CustomerLocationAccess>().Add(
                        new CustomerLocationAccess
                        {
                            CompanyId = companyId,
                            LocationId = locationIds[0],
                            CompanyCustomerId = membership.Id,
                            GrantedAtUtc = DateTime.UtcNow
                        });
                }

                // Remaining locations: one customer each
                foreach (var locationId in locationIds.Skip(1))
                {
                    context.Set<CustomerLocationAccess>().Add(
                        new CustomerLocationAccess
                        {
                            CompanyId = companyId,
                            LocationId = locationId,
                            CompanyCustomerId = memberships[0].Id,
                            GrantedAtUtc = DateTime.UtcNow
                        });
                }

                await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            using var scope = CreateScope();

            var repository = scope.ServiceProvider
                .GetRequiredService<ICleaningLocationRepository>();

            // Test 1: One location
            _counter.Reset();

            var smallPage = await repository.GetAllAsync(companyId, new CleaningLocationParams
                {
                    PageNumber = 1,
                    PageSize = 1
                }, TestContext.Current.CancellationToken);

            Assert.Equal(3, _counter.Count);

            Assert.NotNull(smallPage);
            Assert.Equal(recordCount, smallPage.TotalCount);
            Assert.Single(smallPage.Items);

            // Test 2: Twelve locations
            _counter.Reset();

            var largePage = await repository.GetAllAsync(companyId, new CleaningLocationParams
                {
                    PageNumber = 1,
                    PageSize = recordCount
                }, TestContext.Current.CancellationToken);

            Assert.Equal(3, _counter.Count);

            Assert.NotNull(largePage);
            Assert.Equal(recordCount, largePage.TotalCount);

            Assert.Equal(
                locationIds.OrderBy(x => x).ToArray(),
                largePage.Items
                    .Select(x => x.Id)
                    .OrderBy(x => x)
                    .ToArray());

            Assert.All(largePage.Items, location =>
            {
                var expectedCount = location.Id == locationIds[0]
                    ? recordCount
                    : 1;

                Assert.Equal(
                    expectedCount, location.CustomerCount);

                Assert.Equal(
                    companyId, location.CompanyId);
            });

            // Test 3: One customer
            _counter.Reset();

            var smallCustomerPage =
                await repository.GetCustomersAsync(companyId, locationIds[0], new LocationCustomerParams
                    {
                        PageNumber = 1,
                        PageSize = 1
                    }, TestContext.Current.CancellationToken);

            Assert.Equal(3, _counter.Count);

            Assert.NotNull(smallCustomerPage);
            Assert.Equal(
                recordCount, smallCustomerPage.TotalCount);

            Assert.Single(smallCustomerPage.Items);

            // Test 4: Twelve customers
            _counter.Reset();

            var largeCustomerPage =
                await repository.GetCustomersAsync(companyId, locationIds[0], new LocationCustomerParams
                    {
                        PageNumber = 1,
                        PageSize = recordCount
                    }, TestContext.Current.CancellationToken);

            Assert.Equal(3, _counter.Count);

            Assert.NotNull(largeCustomerPage);
            Assert.Equal(
                recordCount, largeCustomerPage.TotalCount);

            Assert.Equal(
                customerIds.OrderBy(x => x).ToArray(),
                largeCustomerPage.Items
                    .Select(x => x.CustomerUserId)
                    .OrderBy(x => x)
                    .ToArray());

            // Read operations must not track entities
            var readContext = scope.ServiceProvider
                .GetRequiredService<AppDbContext>();

            Assert.Empty(
                readContext.ChangeTracker.Entries());
        }
        finally
        {
            // Cleanup must remain possible if the test itself was cancelled.
            using var cleanupTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            if (companyId > 0)
            {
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
    }

    private sealed class QueryCounter : DbCommandInterceptor
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public void Reset()
        {
            Interlocked.Exchange(ref _count, 0);
        }

        public override InterceptionResult<DbDataReader>
            ReaderExecuting(
                DbCommand command,
                CommandEventData eventData,
                InterceptionResult<DbDataReader> result)
        {
            Interlocked.Increment(ref _count);

            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>>
            ReaderExecutingAsync(
                DbCommand command,
                CommandEventData eventData,
                InterceptionResult<DbDataReader> result,
                CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _count);

            return ValueTask.FromResult(result);
        }
    }
}