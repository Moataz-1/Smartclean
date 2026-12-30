using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.IntegrationTests.Fixtures;
using System.Data.Common;

namespace Smartclean.IntegrationTests.CleanCheck;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class CompanyQueryPerformanceTests
    : PostgreSqlIntegrationTestBase
{
    private readonly QueryCounter _counter;

    public CompanyQueryPerformanceTests(
        PostgreSqlDatabaseFixture database)
        : this(database, new QueryCounter())
    {
    }

    private CompanyQueryPerformanceTests(
        PostgreSqlDatabaseFixture database,
        QueryCounter counter)
        : base(database, interceptors: new IInterceptor[] { counter })
    {
        _counter = counter;
    }

    [Fact]
    public async Task CompanyQueries_DoNotCauseNPlusOne()
    {
        const int recordCount = 12;

        var prefix = $"Performance-{Guid.NewGuid():N}";

        var customerIds = new List<string>();
        var companyIds = new List<int>();

        try
        {
            for (var i = 0; i < recordCount; i++)
            {
                var customer = await CreateUserAsync(
                    role: AppRoles.Customer);

                customerIds.Add(customer.Id);
            }

            await using (var context = Database.CreateDbContext())
            {
                var companies = Enumerable.Range(0, recordCount)
                    .Select(i => new Company
                    {
                        Name = $"{prefix}-{i:D2}",
                        Street = "Teststraße",
                        HouseNumber = "10",
                        ZipCode = "38518",
                        City = "Gifhorn",
                        IsActive = true,
                        CreatedAtUtc = DateTime.UtcNow
                    })
                    .ToList();

                context.Set<Company>().AddRange(companies);

                await context.SaveChangesAsync(TestContext.Current.CancellationToken);

                companyIds.AddRange(companies.Select(x => x.Id));

                foreach (var customerId in customerIds)
                {
                    context.Set<CompanyCustomer>().Add(
                        new CompanyCustomer
                        {
                            CompanyId = companyIds[0],
                            CustomerUserId = customerId,
                            CreatedAtUtc = DateTime.UtcNow
                        });
                }

                foreach (var companyId in companyIds.Skip(1))
                {
                    context.Set<CompanyCustomer>().Add(
                        new CompanyCustomer
                        {
                            CompanyId = companyId,
                            CustomerUserId = customerIds[0],
                            CreatedAtUtc = DateTime.UtcNow
                        });
                }

                await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            using var scope = CreateScope();

            var repository = scope.ServiceProvider
                .GetRequiredService<ICompanyRepository>();

            // Test 1: One company
            _counter.Reset();

            var smallPage = await repository.GetAllAsync(new CompanyParams
                {
                    Search = prefix,
                    PageNumber = 1,
                    PageSize = 1
                }, TestContext.Current.CancellationToken);

            Assert.Equal(2, _counter.Count);
            Assert.Equal(recordCount, smallPage.TotalCount);
            Assert.Single(smallPage.Items);

            // Test 2: Twelve companies
            _counter.Reset();

            var largePage = await repository.GetAllAsync(new CompanyParams
                {
                    Search = prefix,
                    PageNumber = 1,
                    PageSize = recordCount
                }, TestContext.Current.CancellationToken);

            Assert.Equal(2, _counter.Count);
            Assert.Equal(recordCount, largePage.TotalCount);

            Assert.Equal(
                companyIds.OrderBy(x => x).ToArray(),
                largePage.Items.Select(x => x.Id)
                    .OrderBy(x => x).ToArray());

            Assert.All(largePage.Items, company =>
            {
                var expectedCount = company.Id == companyIds[0]
                    ? recordCount
                    : 1;

                Assert.Equal(expectedCount, company.CustomerCount);
            });

            // Test 3: One customer
            _counter.Reset();

            var smallCustomerPage =
                await repository.GetCustomersAsync(companyIds[0], new CompanyCustomerParams
                    {
                        PageNumber = 1,
                        PageSize = 1
                    }, TestContext.Current.CancellationToken);

            Assert.Equal(3, _counter.Count);
            Assert.NotNull(smallCustomerPage);
            Assert.Equal(recordCount, smallCustomerPage.TotalCount);
            Assert.Single(smallCustomerPage.Items);

            // Test 4: Twelve customers
            _counter.Reset();

            var largeCustomerPage =
                await repository.GetCustomersAsync(companyIds[0], new CompanyCustomerParams
                    {
                        PageNumber = 1,
                        PageSize = recordCount
                    }, TestContext.Current.CancellationToken);

            Assert.Equal(3, _counter.Count);
            Assert.NotNull(largeCustomerPage);
            Assert.Equal(recordCount, largeCustomerPage.TotalCount);

            Assert.Equal(
                customerIds.OrderBy(x => x).ToArray(),
                largeCustomerPage.Items
                    .Select(x => x.CustomerUserId)
                    .OrderBy(x => x)
                    .ToArray());

            // Read operations should not track entities.
            var readContext = scope.ServiceProvider
                .GetRequiredService<Smartclean.infrastructure.Data.AppDbContext>();

            Assert.Empty(readContext.ChangeTracker.Entries());
        }
        finally
        {
            // Cleanup must remain possible if the test itself was cancelled.
            using var cleanupTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await using var context = Database.CreateDbContext();

            await context.Set<CompanyCustomer>()
                .Where(x => companyIds.Contains(x.CompanyId))
                .ExecuteDeleteAsync(cancellationToken: cleanupTimeout.Token);

            await context.Set<Company>()
                .Where(x => companyIds.Contains(x.Id))
                .ExecuteDeleteAsync(cancellationToken: cleanupTimeout.Token);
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

        public override InterceptionResult<DbDataReader> ReaderExecuting(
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