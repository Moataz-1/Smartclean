using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.Domain.Enums;
using Smartclean.IntegrationTests.Fixtures;
using Smartclean.infrastructure.Repositories.CleanCheck;
using System.Data.Common;

namespace Smartclean.IntegrationTests.CleanCheck;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class EmployeeAssignmentIntegrationTests(PostgreSqlDatabaseFixture database)
    : PostgreSqlIntegrationTestBase(database)
{
    private static readonly DateOnly Start = new(2027, 1, 1);
    private static readonly DateOnly End = new(2027, 1, 31);

    private static EmployeeAssignmentCreateDTO Write(string employee, DateOnly? start = null,
        DateOnly? end = null, EmployeeAssignmentType type = EmployeeAssignmentType.Primary) =>
        new() { EmployeeUserId = employee, StartDate = start ?? Start, EndDate = end, AssignmentType = type };

    private static int Created(EmployeeAssignmentResult result)
    {
        Assert.Equal(EmployeeAssignmentStatus.Success, result.Status);
        return result.Id ?? throw new InvalidOperationException("Missing assignment ID");
    }

    private async Task WithLocations(Func<int, int, int, int, Task> test)
    {
        await using var db = Database.CreateDbContext();
        Company Company() => new()
        {
            Name = Guid.NewGuid().ToString("N"), Street = "Test Street", HouseNumber = "1",
            ZipCode = "38518", City = "Gifhorn", IsActive = true
        };
        var a = Company();
        var b = Company();
        db.Companies.AddRange(a, b);
        await db.SaveChangesAsync();

        CleaningLocation Location(int companyId) => new()
        {
            CompanyId = companyId, Name = Guid.NewGuid().ToString("N"), Street = "Test Street",
            HouseNumber = "1", ZipCode = "38518", City = "Gifhorn", IsActive = true
        };
        var la = Location(a.Id);
        var lb = Location(b.Id);
        db.CleaningLocations.AddRange(la, lb);
        await db.SaveChangesAsync();
        try { await test(a.Id, b.Id, la.Id, lb.Id); }
        finally
        {
            await using var cleanup = Database.CreateDbContext();
            var ids = new[] { a.Id, b.Id };
            await cleanup.EmployeeLocationAssignments.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.CleaningLocations.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.Companies.Where(x => ids.Contains(x.Id)).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public Task MultipleEmployeesAndLocations_Allowed_AndCompanyScopeEnforced() =>
        WithLocations(async (a, b, la, lb) =>
        {
            var first = await CreateUserAsync(role: AppRoles.Employee);
            var second = await CreateUserAsync(role: AppRoles.Employee);
            await using var db = Database.CreateDbContext();
            var repo = new EmployeeAssignmentRepository(db);
            var id = Created(await repo.CreateAsync(a, la, Write(first.Id)));
            Created(await repo.CreateAsync(a, la, Write(second.Id)));
            Created(await repo.CreateAsync(b, lb, Write(first.Id, type: EmployeeAssignmentType.Substitute)));
            Assert.Equal(EmployeeAssignmentStatus.LocationNotFound, (await repo.CreateAsync(a, lb, Write(first.Id))).Status);
            Assert.Null(await repo.GetByIdAsync(b, la, id));
            Assert.Null(await repo.GetForLocationAsync(b, la, new()));
            Assert.Equal(EmployeeAssignmentStatus.AssignmentNotFound,
                (await repo.EndAsync(b, lb, id, End)).Status);
            var employees = await repo.GetForLocationAsync(a, la, new());
            Assert.NotNull(employees);
            Assert.Equal(2, employees.TotalCount);
            var sites = await repo.GetForEmployeeAsync(first.Id, new());
            Assert.NotNull(sites);
            Assert.Equal(2, sites.TotalCount);
            var backup = await repo.GetForEmployeeAsync(first.Id, new() { AssignmentType = EmployeeAssignmentType.Substitute });
            Assert.NotNull(backup);
            Assert.Equal(lb, Assert.Single(backup.Items).LocationId);
        });

    [Fact]
    public Task InclusiveDates_OverlapRejected_AndEndPreservesHistory() =>
        WithLocations(async (a, _, la, _) =>
        {
            var employee = await CreateUserAsync(role: AppRoles.Employee);
            await using var db = Database.CreateDbContext();
            var repo = new EmployeeAssignmentRepository(db);
            var id = Created(await repo.CreateAsync(a, la, Write(employee.Id)));
            Assert.Equal(EmployeeAssignmentStatus.Overlap,
                (await repo.CreateAsync(a, la, Write(employee.Id, Start.AddDays(1), type: EmployeeAssignmentType.Substitute))).Status);
            Assert.Equal(EmployeeAssignmentStatus.InvalidData, (await repo.EndAsync(a, la, id, Start.AddDays(-1))).Status);
            Assert.Equal(EmployeeAssignmentStatus.Success, (await repo.EndAsync(a, la, id, End)).Status);
            Assert.Equal(EmployeeAssignmentStatus.Success, (await repo.EndAsync(a, la, id, End)).Status);
            Assert.Equal(EmployeeAssignmentStatus.AlreadyEnded, (await repo.EndAsync(a, la, id, End.AddDays(1))).Status);
            Assert.Equal(EmployeeAssignmentStatus.Overlap, (await repo.CreateAsync(a, la, Write(employee.Id, End))).Status);
            var newId = Created(await repo.CreateAsync(a, la, Write(employee.Id, End.AddDays(1))));
            var past = await repo.GetForLocationAsync(a, la, new() { OnDate = End });
            Assert.NotNull(past);
            Assert.Equal(id, Assert.Single(past.Items).Id);
            var next = await repo.GetForLocationAsync(a, la, new() { OnDate = End.AddDays(1) });
            Assert.NotNull(next);
            Assert.Equal(newId, Assert.Single(next.Items).Id);
            var history = await repo.GetForLocationAsync(a, la, new());
            Assert.NotNull(history);
            Assert.Equal(2, history.TotalCount);
        });

    [Fact]
    public Task InvalidEmployeesInactiveLocationsAndInvalidDates_AreRejected() =>
        WithLocations(async (a, b, la, lb) =>
        {
            var employee = await CreateUserAsync(role: AppRoles.Employee);
            var customer = await CreateUserAsync(role: AppRoles.Customer);
            var pending = await CreateUserAsync(role: AppRoles.Employee, isApproved: false);
            var invited = await CreateUserAsync(role: AppRoles.Employee, withPassword: false);
            await using var db = Database.CreateDbContext();
            var repo = new EmployeeAssignmentRepository(db);
            foreach (var user in new[] { customer, pending, invited })
                Assert.Equal(EmployeeAssignmentStatus.EmployeeNotEligible,
                    (await repo.CreateAsync(a, la, Write(user.Id))).Status);
            Assert.Equal(EmployeeAssignmentStatus.EmployeeNotFound,
                (await repo.CreateAsync(a, la, Write(Guid.NewGuid().ToString()))).Status);
            var eligible = await repo.GetEligibleEmployeesAsync(new() { Search = employee.Email });
            Assert.Equal(employee.Id, Assert.Single(eligible.Items).EmployeeUserId);
            foreach (var user in new[] { customer, pending, invited })
            {
                var ineligible = await repo.GetEligibleEmployeesAsync(new() { Search = user.Email });
                Assert.Empty(ineligible.Items);
            }
            Assert.Equal(EmployeeAssignmentStatus.InvalidData,
                (await repo.CreateAsync(a, la, Write(employee.Id, Start, Start.AddDays(-1)))).Status);
            Assert.Equal(EmployeeAssignmentStatus.InvalidData,
                (await repo.CreateAsync(a, la, Write(employee.Id, type: (EmployeeAssignmentType)99))).Status);
            await db.CleaningLocations.Where(x => x.Id == la).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
            Assert.Equal(EmployeeAssignmentStatus.LocationInactive, (await repo.CreateAsync(a, la, Write(employee.Id))).Status);
            await db.Companies.Where(x => x.Id == b).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
            Assert.Equal(EmployeeAssignmentStatus.CompanyInactive, (await repo.CreateAsync(b, lb, Write(employee.Id))).Status);
        });

    [Fact]
    public Task DeletingAccount_RemovesOnlyItsAssignmentLinks() =>
        WithLocations(async (a, _, la, _) =>
        {
            var first = await CreateUserAsync(role: AppRoles.Employee);
            var second = await CreateUserAsync(role: AppRoles.Employee);
            await using var db = Database.CreateDbContext();
            var repo = new EmployeeAssignmentRepository(db);
            Created(await repo.CreateAsync(a, la, Write(first.Id)));
            var remaining = Created(await repo.CreateAsync(a, la, Write(second.Id)));
            // Synthetic user; verifies the FK's deletion behavior.
            await db.Users.Where(x => x.Id == first.Id).ExecuteDeleteAsync();
            var page = await repo.GetForLocationAsync(a, la, new());
            Assert.NotNull(page);
            Assert.Equal(remaining, Assert.Single(page.Items).Id);
            Assert.True(await db.CleaningLocations.AnyAsync(x => x.Id == la));
        });

    [Fact]
    public Task ConcurrentDifferentStarts_RejectOverlappingRange() =>
        WithLocations(async (a, _, la, _) =>
        {
            var employee = await CreateUserAsync(role: AppRoles.Employee);
            var gate = new AssignmentGate();
            async Task<EmployeeAssignmentResult> Create(DateOnly start)
            {
                await using var db = Database.CreateDbContext(gate);
                return await new EmployeeAssignmentRepository(db).CreateAsync(a, la, Write(employee.Id, start, End));
            }
            var results = await Task.WhenAll(Create(Start), Create(Start.AddDays(1)));
            Assert.Equal(2, gate.Arrivals);
            Assert.Single(results, x => x.Status == EmployeeAssignmentStatus.Success);
            var rejected = Assert.Single(results, x => x.Status != EmployeeAssignmentStatus.Success);
            Assert.Contains(rejected.Status, new[] { EmployeeAssignmentStatus.Overlap, EmployeeAssignmentStatus.ConcurrencyConflict });
            await using var verify = Database.CreateDbContext();
            Assert.Equal(1, await verify.EmployeeLocationAssignments.CountAsync(x => x.LocationId == la));
        });

    [Fact]
    public Task ListQueries_RemainConstantAsPageSizeGrows() =>
        WithLocations(async (a, _, la, _) =>
        {
            var employee = await CreateUserAsync(role: AppRoles.Employee);
            const int count = 12;
            await using (var setup = Database.CreateDbContext())
            {
                var repo = new EmployeeAssignmentRepository(setup);
                for (var i = 0; i < count; i++)
                    Created(await repo.CreateAsync(a, la, Write(employee.Id, Start.AddDays(i), Start.AddDays(i))));
            }
            var counter = new QueryCounter();
            await using var db = Database.CreateDbContext(counter);
            var read = new EmployeeAssignmentRepository(db);
            foreach (var size in new[] { 1, count })
            {
                counter.Count = 0;
                var page = await read.GetForLocationAsync(a, la, new() { PageSize = size });
                Assert.NotNull(page);
                Assert.Equal(count, page.TotalCount);
                Assert.Equal(size, page.Items.Count);
                Assert.Equal(3, counter.Count);
                counter.Count = 0;
                var sites = await read.GetForEmployeeAsync(employee.Id, new() { PageSize = size });
                Assert.NotNull(sites);
                Assert.Equal(size, sites.Items.Count);
                Assert.Equal(3, counter.Count);
            }
            Assert.Empty(db.ChangeTracker.Entries());
        });

    private sealed class AssignmentGate : SaveChangesInterceptor
    {
        private int _arrivals;
        private readonly TaskCompletionSource<bool> _both = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Arrivals => Volatile.Read(ref _arrivals);
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<EmployeeLocationAssignment>()
                .Any(x => x.State == EntityState.Added) == true)
            {
                if (Interlocked.Increment(ref _arrivals) == 2) _both.TrySetResult(true);
                await _both.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }
            return result;
        }
    }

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
