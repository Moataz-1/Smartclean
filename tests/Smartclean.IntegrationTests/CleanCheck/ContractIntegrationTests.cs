using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.Domain.Enums;
using Smartclean.IntegrationTests.Fixtures;
using Smartclean.infrastructure.Repositories.CleanCheck;
using System.Data.Common;

namespace Smartclean.IntegrationTests.CleanCheck;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class ContractIntegrationTests(PostgreSqlDatabaseFixture database)
    : PostgreSqlIntegrationTestBase(database)
{
    private static readonly DateOnly Start = new(2027, 1, 1);
    private static readonly DateOnly End = new(2027, 12, 31);

    private static ContractWriteDTO Write(string number, DateOnly? start = null,
        DateOnly? end = null) => new()
    {
        ContractNumber = number, StartDate = start ?? Start, EndDate = end ?? End
    };

    private static ContractLocationCreateDTO Link(int location, decimal price = 500m,
        DateOnly? start = null, DateOnly? end = null) => new()
    {
        LocationId = location, AgreedMonthlyRevenue = price,
        StartDate = start ?? Start, EndDate = end ?? End
    };

    private static string Number() => $"CC-{Guid.NewGuid():N}";

    private static int Created(ContractOperationResult result)
    {
        Assert.Equal(ContractOperationStatus.Success, result.Status);
        return result.Id ?? throw new InvalidOperationException("Missing created ID");
    }

    private async Task WithCompanies(Func<int, int, int, int, Task> test)
    {
        await using var db = Database.CreateDbContext();
        Company Company() => new()
        {
            Name = Number(), Street = "Test Street", HouseNumber = "1",
            ZipCode = "38518", City = "Gifhorn", IsActive = true
        };
        var a = Company();
        var b = Company();
        db.Companies.AddRange(a, b);
        await db.SaveChangesAsync();

        CleaningLocation Location(int companyId) => new()
        {
            CompanyId = companyId, Name = Number(), Street = "Test Street",
            HouseNumber = "1", ZipCode = "38518", City = "Gifhorn", IsActive = true
        };
        var la = Location(a.Id);
        var lb = Location(b.Id);
        db.CleaningLocations.AddRange(la, lb);
        await db.SaveChangesAsync();
        try
        {
            await test(a.Id, b.Id, la.Id, lb.Id);
        }
        finally
        {
            await using var cleanup = Database.CreateDbContext();
            var ids = new[] { a.Id, b.Id };
            var contractIds = cleanup.Contracts.Where(x => ids.Contains(x.CompanyId)).Select(x => x.Id);
            await cleanup.ContractLocationMonths.Where(x => contractIds.Contains(x.ContractId)).ExecuteDeleteAsync();
            await cleanup.ContractMonths.Where(x => contractIds.Contains(x.ContractId)).ExecuteDeleteAsync();
            await cleanup.ContractLocations.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.Contracts.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.CleaningLocations.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.Companies.Where(x => ids.Contains(x.Id)).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public Task ContractCrud_ValidationUniquenessAndCompanyIsolation() =>
        WithCompanies(async (a, b, _, _) =>
        {
            await using var db = Database.CreateDbContext();
            var repo = new ContractRepository(db);
            var number = Number();
            var id = Created(await repo.CreateAsync(a, Write(" " + number.ToLowerInvariant() + " ")));
            var contract = await repo.GetByIdAsync(a, id);
            Assert.NotNull(contract);
            Assert.Equal(number.ToUpperInvariant(), contract.ContractNumber);
            Assert.Equal("EUR", contract.Currency);
            Assert.Equal(ContractStatus.Draft, contract.Status);
            Assert.Equal(Start, contract.StartDate);
            Assert.Null(await repo.GetByIdAsync(b, id));
            Assert.Equal(ContractOperationStatus.ContractNumberAlreadyExists,
                (await repo.CreateAsync(b, Write(number))).Status);
            Assert.Equal(ContractOperationStatus.InvalidData,
                (await repo.CreateAsync(a, Write(Number(), Start, Start.AddDays(-1)))).Status);
            Assert.Equal(ContractOperationStatus.ContractNotFound,
                (await repo.UpdateAsync(b, id, Write(Number()))).Status);
            var changed = Number().ToUpperInvariant();
            Assert.Equal(ContractOperationStatus.Success,
                (await repo.UpdateAsync(a, id, Write(changed))).Status);
            var page = await repo.GetAllAsync(a, new ContractParams { Search = changed, Status = ContractStatus.Draft });
            Assert.NotNull(page);
            Assert.Equal(1, page.TotalCount);
            Assert.Equal(id, Assert.Single(page.Items).Id);
            Assert.Null(await repo.GetAllAsync(int.MaxValue, new ContractParams()));
            await db.Companies.Where(x => x.Id == b).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
            Assert.Equal(ContractOperationStatus.CompanyInactive,
                (await repo.CreateAsync(b, Write(Number()))).Status);
        });

    [Fact]
    public Task LocationCrud_DatesRevenueAndCrossCompanyIsolation() =>
        WithCompanies(async (a, b, la, lb) =>
        {
            await using var db = Database.CreateDbContext();
            var repo = new ContractRepository(db);
            var id = Created(await repo.CreateAsync(a, Write(Number())));
            var other = Created(await repo.CreateAsync(b, Write(Number())));
            Assert.Equal(ContractOperationStatus.LocationNotFound,
                (await repo.AddLocationAsync(a, id, Link(lb))).Status);
            Assert.Equal(ContractOperationStatus.DatesOutsideContract,
                (await repo.AddLocationAsync(a, id, Link(la, start: Start.AddDays(-1)))).Status);
            Assert.Equal(ContractOperationStatus.InvalidData,
                (await repo.AddLocationAsync(a, id, Link(la, -1m))).Status);
            Assert.Equal(ContractOperationStatus.InvalidData,
                (await repo.AddLocationAsync(a, id, Link(la, 1.001m))).Status);
            var link = Created(await repo.AddLocationAsync(a, id, Link(la)));
            Assert.Equal(ContractOperationStatus.LocationAlreadyLinked,
                (await repo.AddLocationAsync(a, id, Link(la))).Status);
            Assert.Equal(ContractOperationStatus.ContractLocationNotFound,
                (await repo.UpdateLocationAsync(b, other, link, Link(lb))).Status);
            Assert.Equal(ContractOperationStatus.ContractNotFound,
                (await repo.RemoveLocationAsync(b, id, link)).Status);
            Assert.Equal(ContractOperationStatus.DatesOutsideContract,
                (await repo.UpdateAsync(a, id, Write(Number(), Start.AddDays(1)))).Status);
            Assert.Equal(ContractOperationStatus.Success,
                (await repo.UpdateLocationAsync(a, id, link, Link(la, 650m))).Status);
            var page = await repo.GetLocationsAsync(a, id, 1, 20);
            Assert.NotNull(page);
            Assert.Equal(650m, Assert.Single(page.Items).AgreedMonthlyRevenue);
            Assert.Null(await repo.GetLocationsAsync(b, id, 1, 20));
            Assert.Equal(ContractOperationStatus.Success,
                (await repo.RemoveLocationAsync(a, id, link)).Status);
            Assert.True(await db.CleaningLocations.AnyAsync(x => x.Id == la));
            Assert.Equal(ContractOperationStatus.ContractLocationNotFound,
                (await repo.RemoveLocationAsync(a, id, link)).Status);
        });

    [Fact]
    public Task EffectiveContracts_OverlapRejectedAndAdjacentAllowed() => WithCompanies(async (a, _, la, _) =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new ContractRepository(db);
        var first = Created(await repo.CreateAsync(a, Write(Number())));
        var second = Created(await repo.CreateAsync(a, Write(Number())));
        Created(await repo.AddLocationAsync(a, first, Link(la)));
        Created(await repo.AddLocationAsync(a, second, Link(la)));
        Assert.Equal(ContractOperationStatus.Success, (await repo.SetStatusAsync(a, first, ContractStatus.Active)).Status);
        Assert.Equal(ContractOperationStatus.LocationContractOverlap, (await repo.SetStatusAsync(a, second, ContractStatus.Active)).Status);
        var next = Created(await repo.CreateAsync(a, Write(Number(), End.AddDays(1), End.AddYears(1))));
        Created(await repo.AddLocationAsync(a, next, Link(la, start: End.AddDays(1), end: End.AddYears(1))));
        Assert.Equal(ContractOperationStatus.Success, (await repo.SetStatusAsync(a, next, ContractStatus.Active)).Status);
        Assert.Equal(ContractOperationStatus.Success, (await repo.UpdateAsync(a, first, Write((await repo.GetByIdAsync(a, first))!.ContractNumber, end: End.AddYears(1)))).Status);
        var firstLink = Assert.Single((await repo.GetLocationsAsync(a, first, 1, 20))!.Items);
        Assert.Equal(ContractOperationStatus.LocationContractOverlap, (await repo.UpdateLocationAsync(a, first, firstLink.Id, Link(la, end: End.AddYears(1)))).Status);
    });

    [Fact]
    public Task ConcurrentActivation_OnlyOneOverlappingContractCanBecomeEffective() => WithCompanies(async (a, _, la, _) =>
    {
        await using var db = Database.CreateDbContext();
        var setup = new ContractRepository(db);
        var first = Created(await setup.CreateAsync(a, Write(Number())));
        var second = Created(await setup.CreateAsync(a, Write(Number())));
        Created(await setup.AddLocationAsync(a, first, Link(la)));
        Created(await setup.AddLocationAsync(a, second, Link(la)));
        async Task<ContractOperationStatus> Activate(int id)
        {
            await using var connection = Database.CreateDbContext();
            return (await new ContractRepository(connection).SetStatusAsync(a, id, ContractStatus.Active)).Status;
        }
        var results = await Task.WhenAll(Activate(first), Activate(second));
        Assert.Single(results, x => x == ContractOperationStatus.Success);
        Assert.Single(results, x => x is ContractOperationStatus.ConcurrencyConflict or ContractOperationStatus.LocationContractOverlap);
        Assert.Equal(1, await db.Contracts.CountAsync(x => x.CompanyId == a && x.Status == ContractStatus.Active));
    });

    [Fact]
    public Task Termination_ActualDateAndNeverActivatedCancellation() => WithCompanies(async (a, _, la, _) =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new ContractRepository(db);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")));
        var start = today.AddDays(-20);
        var last = today.AddDays(-2);
        var id = Created(await repo.CreateAsync(a, Write(Number(), start, today.AddDays(20))));
        Created(await repo.AddLocationAsync(a, id, Link(la, start: start, end: today.AddDays(20))));
        Assert.Equal(ContractOperationStatus.Success, (await repo.SetStatusAsync(a, id, ContractStatus.Active)).Status);
        Assert.Equal(ContractOperationStatus.InvalidData, (await repo.SetStatusAsync(a, id, ContractStatus.Terminated, actualEndDate: today.AddDays(1))).Status);
        Assert.Equal(ContractOperationStatus.Success, (await repo.SetStatusAsync(a, id, ContractStatus.Terminated, actualEndDate: last)).Status);
        Assert.Equal(last, (await repo.GetByIdAsync(a, id))!.ActualEndDate);
        var cancelled = Created(await repo.CreateAsync(a, Write(Number(), start, today.AddDays(20))));
        Created(await repo.AddLocationAsync(a, cancelled, Link(la, start: start, end: today.AddDays(20))));
        Assert.Equal(ContractOperationStatus.Success, (await repo.SetStatusAsync(a, cancelled, ContractStatus.Terminated)).Status);
        Assert.Null((await repo.GetByIdAsync(a, cancelled))!.ActualEndDate);
        var successor = Created(await repo.CreateAsync(a, Write(Number(), last.AddDays(1), today.AddDays(20))));
        Created(await repo.AddLocationAsync(a, successor, Link(la, start: last.AddDays(1), end: today.AddDays(20))));
        Assert.Equal(ContractOperationStatus.Success, (await repo.SetStatusAsync(a, successor, ContractStatus.Active)).Status);
    });

    [Fact]
    public Task Lifecycle_OnlyAllowedTransitionsAndActiveLocations() =>
        WithCompanies(async (a, _, la, _) =>
        {
            await using var db = Database.CreateDbContext();
            var repo = new ContractRepository(db);
            var id = Created(await repo.CreateAsync(a, Write(Number())));
            Assert.Equal(ContractOperationStatus.ContractHasNoLocations,
                (await repo.SetStatusAsync(a, id, ContractStatus.Active)).Status);
            Assert.Equal(ContractOperationStatus.InvalidStatusTransition,
                (await repo.SetStatusAsync(a, id, ContractStatus.Expired)).Status);
            Assert.Equal(ContractOperationStatus.InvalidData,
                (await repo.SetStatusAsync(a, id, (ContractStatus)99)).Status);
            var link = Created(await repo.AddLocationAsync(a, id, Link(la)));
            await db.CleaningLocations.Where(x => x.Id == la).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
            Assert.Equal(ContractOperationStatus.LocationInactive,
                (await repo.SetStatusAsync(a, id, ContractStatus.Active)).Status);
            await db.CleaningLocations.Where(x => x.Id == la).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, true));
            await db.Companies.Where(x => x.Id == a).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
            Assert.Equal(ContractOperationStatus.CompanyInactive,
                (await repo.SetStatusAsync(a, id, ContractStatus.Active)).Status);
            await db.Companies.Where(x => x.Id == a).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, true));
            Assert.Equal(ContractOperationStatus.Success,
                (await repo.SetStatusAsync(a, id, ContractStatus.Active)).Status);
            Assert.Equal(ContractOperationStatus.Success,
                (await repo.SetStatusAsync(a, id, ContractStatus.Active)).Status);
            Assert.Equal(ContractOperationStatus.ContractNotEditable,
                (await repo.RemoveLocationAsync(a, id, link)).Status);
            Assert.Equal(ContractOperationStatus.Success,
                (await repo.SetStatusAsync(a, id, ContractStatus.Terminated)).Status);
            Assert.Equal(ContractOperationStatus.ContractNotEditable,
                (await repo.UpdateAsync(a, id, Write(Number()))).Status);
            Assert.Equal(ContractOperationStatus.InvalidStatusTransition,
                (await repo.SetStatusAsync(a, id, ContractStatus.Active)).Status);
        });

    [Fact]
    public Task ExistingFinancialSnapshot_IsPreservedAndBlocksStructuralChanges() =>
        WithCompanies(async (a, _, la, _) =>
        {
            await using var db = Database.CreateDbContext();
            var repo = new ContractRepository(db);
            var number = Number();
            var id = Created(await repo.CreateAsync(a, Write(number)));
            var link = Created(await repo.AddLocationAsync(a, id, Link(la)));
            var month = new ContractMonth
            {
                ContractId = id, Month = Start, Status = ContractMonthStatus.Closed,
                ClosedAtUtc = DateTime.UtcNow
            };
            db.ContractMonths.Add(month);
            await db.SaveChangesAsync();
            db.ContractLocationMonths.Add(new ContractLocationMonth
            {
                ContractId = id, ContractMonthId = month.Id, ContractLocationId = link,
                RevenueNet = 500m, EmployeeCosts = 300m
            });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            Assert.Equal(ContractOperationStatus.ContractHasFinancialHistory,
                (await repo.UpdateAsync(a, id, Write(Number()))).Status);
            Assert.Equal(ContractOperationStatus.ContractLocationHasFinancialHistory,
                (await repo.RemoveLocationAsync(a, id, link)).Status);
            Assert.Equal(ContractOperationStatus.ContractLocationHasFinancialHistory,
                (await repo.UpdateLocationAsync(a, id, link, Link(la, start: Start.AddDays(1)))).Status);
            Assert.Equal(ContractOperationStatus.Success,
                (await repo.UpdateLocationAsync(a, id, link, Link(la, 600m))).Status);
            var snapshot = await db.ContractLocationMonths.AsNoTracking().SingleAsync(x => x.ContractLocationId == link);
            Assert.Equal(500m, snapshot.RevenueNet);
            Assert.Equal(300m, snapshot.EmployeeCosts);
        });

    [Fact]
    public Task ConcurrentCreationAndLocationAssignment_AllowExactlyOneWinner() =>
        WithCompanies(async (a, _, la, _) =>
        {
            await using var db1 = Database.CreateDbContext();
            await using var db2 = Database.CreateDbContext();
            var first = new ContractRepository(db1);
            var second = new ContractRepository(db2);
            var number = Number();
            var results = await Task.WhenAll(first.CreateAsync(a, Write(number)), second.CreateAsync(a, Write(number)));
            var winner = Assert.Single(results, x => x.Status == ContractOperationStatus.Success);
            var loser = Assert.Single(results, x => x.Status != ContractOperationStatus.Success);
            Assert.Contains(loser.Status, new[] { ContractOperationStatus.ContractNumberAlreadyExists, ContractOperationStatus.ConcurrencyConflict });
            var id = Created(winner);
            var links = await Task.WhenAll(first.AddLocationAsync(a, id, Link(la)), second.AddLocationAsync(a, id, Link(la)));
            Assert.Single(links, x => x.Status == ContractOperationStatus.Success);
            var rejected = Assert.Single(links, x => x.Status != ContractOperationStatus.Success);
            Assert.Contains(rejected.Status, new[] { ContractOperationStatus.LocationAlreadyLinked, ContractOperationStatus.ConcurrencyConflict });
            Assert.Single(await db1.Contracts.AsNoTracking().Where(x => x.CompanyId == a).ToListAsync());
            Assert.Single(await db1.ContractLocations.AsNoTracking().Where(x => x.ContractId == id).ToListAsync());
        });

    [Fact]
    public Task DatabaseRejectsCrossCompanyLocationEvenWithoutRepository() =>
        WithCompanies(async (a, _, _, lb) =>
        {
            await using var db = Database.CreateDbContext();
            var repo = new ContractRepository(db);
            var id = Created(await repo.CreateAsync(a, Write(Number())));
            db.ContractLocations.Add(new ContractLocation
            {
                CompanyId = a, ContractId = id, LocationId = lb,
                StartDate = Start, AgreedMonthlyRevenue = 500m
            });
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
            var pg = Assert.IsType<Npgsql.PostgresException>(error.InnerException);
            Assert.Equal(Npgsql.PostgresErrorCodes.ForeignKeyViolation, pg.SqlState);
        });

    [Fact]
    public Task ContractAndLocationQueries_StayConstantAsPageSizeGrows() =>
        WithCompanies(async (a, _, la, _) =>
        {
            const int count = 12;
            await using var setup = Database.CreateDbContext();
            var repo = new ContractRepository(setup);
            var ids = new List<int>();
            for (var i = 0; i < count; i++)
            {
                var id = Created(await repo.CreateAsync(a, Write(Number())));
                ids.Add(id);
                Created(await repo.AddLocationAsync(a, id, Link(la)));
            }
            for (var i = 1; i < count; i++)
            {
                var loc = new CleaningLocation
                {
                    CompanyId = a, Name = Number(), Street = "Test Street",
                    HouseNumber = "1", ZipCode = "38518", City = "Gifhorn", IsActive = true
                };
                setup.CleaningLocations.Add(loc);
                await setup.SaveChangesAsync();
                Created(await repo.AddLocationAsync(a, ids[0], Link(loc.Id)));
            }

            var counter = new QueryCounter();
            await using var read = Database.CreateDbContext(counter);
            var queries = new ContractRepository(read);
            foreach (var size in new[] { 1, count })
            {
                counter.Count = 0;
                var contracts = await queries.GetAllAsync(a, new ContractParams { PageSize = size });
                Assert.NotNull(contracts);
                Assert.Equal(count, contracts.TotalCount);
                Assert.Equal(size, contracts.Items.Count);
                Assert.Equal(3, counter.Count);

                counter.Count = 0;
                var locations = await queries.GetLocationsAsync(a, ids[0], 1, size);
                Assert.NotNull(locations);
                Assert.Equal(count, locations.TotalCount);
                Assert.Equal(size, locations.Items.Count);
                Assert.Equal(3, counter.Count);
            }
            counter.Count = 0;
            Assert.NotNull(await queries.GetByIdAsync(a, ids[0]));
            Assert.Equal(1, counter.Count);
            Assert.Empty(read.ChangeTracker.Entries());
        });

    private sealed class QueryCounter : DbCommandInterceptor
    {
        public int Count { get; set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            return ValueTask.FromResult(result);
        }
    }
}
