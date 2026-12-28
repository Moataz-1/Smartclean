using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.Domain.Enums;
using Smartclean.IntegrationTests.Fixtures;
using Smartclean.infrastructure.Repositories.CleanCheck;
using System.Data.Common;
using System.Text.Json;

namespace Smartclean.IntegrationTests.CleanCheck;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class CleaningWorkflowIntegrationTests(PostgreSqlDatabaseFixture database)
    : PostgreSqlIntegrationTestBase(database)
{
    private static readonly DateOnly Day = new(2027, 1, 4);
    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2027, 1, 4, 17, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed record Scenario(CleanCheckActor Admin, CleanCheckActor Customer, CleanCheckActor Other,
        CleanCheckActor Employee, CleanCheckActor Second, int Company, int OtherCompany, int Location,
        int SecondLocation, int ForeignLocation, TestClock Clock);

    private async Task WithScenario(Func<Scenario, Task> action)
    {
        async Task<CleanCheckActor> User(string role) => new((await CreateUserAsync(role: role)).Id, role);
        var admin = await User(AppRoles.Admin);
        var customer = await User(AppRoles.Customer);
        var other = await User(AppRoles.Customer);
        var employee = await User(AppRoles.Employee);
        var second = await User(AppRoles.Employee);
        await using var db = Database.CreateDbContext();
        Company MakeCompany() => new() { Name = Guid.NewGuid().ToString("N"), Street = "Test Straße",
            HouseNumber = "1", ZipCode = "38518", City = "Gifhorn" };
        var a = MakeCompany();
        var b = MakeCompany();
        db.Companies.AddRange(a, b);
        await db.SaveChangesAsync();
        CleaningLocation Loc(int company) => new() { CompanyId = company, Name = Guid.NewGuid().ToString("N"),
            Street = "Test Straße", HouseNumber = "1", ZipCode = "38518", City = "Gifhorn" };
        var la = Loc(a.Id);
        var la2 = Loc(a.Id);
        var lb = Loc(b.Id);
        db.CleaningLocations.AddRange(la, la2, lb);
        var member = new CompanyCustomer { CompanyId = a.Id, CustomerUserId = customer.UserId };
        var otherMember = new CompanyCustomer { CompanyId = b.Id, CustomerUserId = other.UserId };
        db.CompanyCustomers.AddRange(member, otherMember);
        await db.SaveChangesAsync();
        db.CustomerLocationAccesses.AddRange(
            new CustomerLocationAccess { CompanyId = a.Id, CompanyCustomerId = member.Id, LocationId = la.Id, GrantedAtUtc = DateTime.UtcNow },
            new CustomerLocationAccess { CompanyId = a.Id, CompanyCustomerId = member.Id, LocationId = la2.Id, GrantedAtUtc = DateTime.UtcNow },
            new CustomerLocationAccess { CompanyId = b.Id, CompanyCustomerId = otherMember.Id, LocationId = lb.Id, GrantedAtUtc = DateTime.UtcNow });
        db.EmployeeLocationAssignments.AddRange(
            new EmployeeLocationAssignment { CompanyId = a.Id, LocationId = la.Id, EmployeeUserId = employee.UserId, StartDate = Day },
            new EmployeeLocationAssignment { CompanyId = a.Id, LocationId = la.Id, EmployeeUserId = second.UserId, StartDate = Day },
            new EmployeeLocationAssignment { CompanyId = a.Id, LocationId = la2.Id, EmployeeUserId = employee.UserId, StartDate = Day.AddDays(1) });
        var contract = new Contract { CompanyId = a.Id, ContractNumber = Guid.NewGuid().ToString("N"),
            StartDate = Day.AddDays(-1), Status = ContractStatus.Active };
        db.Contracts.Add(contract);
        await db.SaveChangesAsync();
        db.ContractLocations.Add(new ContractLocation { CompanyId = a.Id, ContractId = contract.Id, LocationId = la.Id,
            StartDate = Day.AddDays(-1), AgreedMonthlyRevenue = 500 });
        await db.SaveChangesAsync();
        try { await action(new(admin, customer, other, employee, second, a.Id, b.Id, la.Id, la2.Id, lb.Id, new())); }
        finally
        {
            await using var cleanup = Database.CreateDbContext();
            var ids = new[] { a.Id, b.Id };
            var runs = cleanup.CleaningExecutions.Where(x => ids.Contains(x.CompanyId)).Select(x => x.Id);
            var plans = cleanup.CleaningPlans.Where(x => ids.Contains(x.CompanyId)).Select(x => x.Id);
            await cleanup.CleaningExecutionChecks.Where(x => runs.Contains(x.ExecutionId)).ExecuteDeleteAsync();
            await cleanup.CleaningExecutionParticipants.Where(x => runs.Contains(x.ExecutionId)).ExecuteDeleteAsync();
            await cleanup.CleaningExecutions.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.CleaningPlanItems.Where(x => plans.Contains(x.PlanId)).ExecuteDeleteAsync();
            await cleanup.CleaningPlans.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.ContractLocations.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.Contracts.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.EmployeeLocationAssignments.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.CustomerLocationAccesses.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.CompanyCustomers.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.CleaningLocations.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.Companies.Where(x => ids.Contains(x.Id)).ExecuteDeleteAsync();
        }
    }

    private static CleaningPlanWriteDTO Plan(int? basedOn = null, int? revision = null, TimeOnly? deadline = null) =>
        new() { Workdays = [1, 2, 3, 4, 5, 6, 7], BasedOnPlanId = basedOn, Revision = revision, Deadline = deadline,
            Items = [new() { Area = "Büro", Description = "Boden wischen", Frequency = CleaningFrequency.Daily },
                new() { Area = "Küche", Description = "Fläche reinigen", Frequency = CleaningFrequency.Daily }] };

    private static T Payload<T>(WorkflowResult r, int expected = 200)
    {
        Assert.Equal(expected, r.StatusCode);
        return Assert.IsType<T>(r.Data);
    }

    private static JsonElement Json(WorkflowResult r) =>
        JsonSerializer.SerializeToElement(r.Data, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private static async Task<CleaningPlanDTO> Approved(ICleaningWorkflow repo, Scenario s, TimeOnly? deadline = null)
    {
        var p = Payload<CleaningPlanDTO>(await repo.CreatePlanAsync(s.Customer, s.Company, s.Location, Plan(deadline: deadline), default), 201);
        return Payload<CleaningPlanDTO>(await repo.ApprovePlanAsync(s.Admin, s.Company, s.Location, p.Id,
            new() { Revision = p.Revision, EffectiveFrom = Day }, default));
    }

    [Fact]
    public Task ResourceScope_CustomerTwoLocations_RevocationAndRoleChangesImmediate() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new CleaningWorkflowRepository(db, s.Clock);
        var list = await repo.GetLocationsAsync(s.Customer, new(), default);
        Assert.Equal(200, list.StatusCode);
        Assert.Equal(2, Json(list).GetProperty("totalCount").GetInt32());
        Assert.Equal(404, (await repo.GetLocationAsync(s.Customer, s.OtherCompany, s.ForeignLocation, null, default)).StatusCode);
        Assert.Equal(404, (await repo.GetLocationAsync(s.Other, s.Company, s.Location, null, default)).StatusCode);
        var workers = Json(await repo.GetWorkersAsync(s.Customer, s.Company, s.Location, new(), default));
        Assert.Equal(2, workers.GetProperty("totalCount").GetInt32());
        Assert.All(workers.GetProperty("data").EnumerateArray(), x =>
        {
            Assert.True(x.TryGetProperty("employeeName", out _));
            Assert.False(x.TryGetProperty("email", out _));
            Assert.False(x.TryGetProperty("employeeUserId", out _));
        });
        await db.CustomerLocationAccesses.Where(x => x.LocationId == s.Location).ExecuteDeleteAsync();
        Assert.Equal(404, (await repo.GetLocationAsync(s.Customer, s.Company, s.Location, null, default)).StatusCode);
        Assert.Equal(1, Json(await repo.GetLocationsAsync(s.Customer, new(), default)).GetProperty("totalCount").GetInt32());
        await db.Users.Where(x => x.Id == s.Customer.UserId).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsApproved, false));
        Assert.Equal(403, (await repo.GetLocationsAsync(s.Customer, new(), default)).StatusCode);
    });

    [Fact]
    public Task FutureAssignment_PreviewOnly_AndInactiveLocationBlocked() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new CleaningWorkflowRepository(db, s.Clock);
        Assert.Equal(1, Json(await repo.GetLocationsAsync(s.Employee, new(), default)).GetProperty("totalCount").GetInt32());
        Assert.Equal(2, Json(await repo.GetLocationsAsync(s.Employee, new() { OnDate = Day.AddDays(1) }, default)).GetProperty("totalCount").GetInt32());
        Assert.Equal(404, (await repo.StartAsync(s.Employee, s.Company, s.SecondLocation, default)).StatusCode);
        Assert.Equal(400, (await repo.GetDailyAsync(s.Employee, s.Company, s.Location, Day.AddDays(-1), default)).StatusCode);
        Assert.Equal(403, (await repo.GetWorkersAsync(s.Employee, s.Company, s.Location, new(), default)).StatusCode);
        await db.CleaningLocations.Where(x => x.Id == s.Location).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsActive, false));
        Assert.Equal(404, (await repo.GetDailyAsync(s.Employee, s.Company, s.Location, Day, default)).StatusCode);
    });

    [Fact]
    public Task Draft_Validation_Revision_ApprovalAndImmutableHistory() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new CleaningWorkflowRepository(db, s.Clock);
        Assert.Equal(404, (await repo.CreatePlanAsync(s.Other, s.Company, s.Location, Plan(), default)).StatusCode);
        Assert.Equal(403, (await repo.CreatePlanAsync(s.Employee, s.Company, s.Location, Plan(), default)).StatusCode);
        var invalid = Plan();
        invalid.Workdays = [1, 1];
        Assert.Equal(400, (await repo.CreatePlanAsync(s.Customer, s.Company, s.Location, invalid, default)).StatusCode);
        var draft = Payload<CleaningPlanDTO>(await repo.CreatePlanAsync(s.Customer, s.Company, s.Location, Plan(), default), 201);
        Assert.Equal(409, (await repo.CreatePlanAsync(s.Admin, s.Company, s.Location, Plan(), default)).StatusCode);
        Assert.Equal(403, (await repo.ApprovePlanAsync(s.Customer, s.Company, s.Location, draft.Id,
            new() { Revision = draft.Revision, EffectiveFrom = Day }, default)).StatusCode);
        Assert.Equal(404, (await repo.GetPlanAsync(s.Customer, s.Company, s.SecondLocation, draft.Id, default)).StatusCode);
        var updated = Payload<CleaningPlanDTO>(await repo.UpdatePlanAsync(s.Admin, s.Company, s.Location, draft.Id, Plan(revision: draft.Revision), default));
        Assert.Equal(2, updated.Revision);
        Assert.Equal(409, (await repo.UpdatePlanAsync(s.Customer, s.Company, s.Location, draft.Id, Plan(revision: 1), default)).StatusCode);
        var approved = Payload<CleaningPlanDTO>(await repo.ApprovePlanAsync(s.Admin, s.Company, s.Location, draft.Id,
            new() { Revision = updated.Revision, EffectiveFrom = Day }, default));
        Assert.Equal(Day, approved.EffectiveFrom);
        Assert.Equal(409, (await repo.UpdatePlanAsync(s.Admin, s.Company, s.Location, draft.Id, Plan(revision: approved.Revision), default)).StatusCode);
        Assert.Equal(409, (await repo.CreatePlanAsync(s.Customer, s.Company, s.Location, Plan(), default)).StatusCode);
        var next = Payload<CleaningPlanDTO>(await repo.CreatePlanAsync(s.Customer, s.Company, s.Location, Plan(basedOn: draft.Id), default), 201);
        Assert.Equal(2, next.Version);
        Assert.Equal(409, (await repo.ApprovePlanAsync(s.Admin, s.Company, s.Location, next.Id,
            new() { Revision = next.Revision, EffectiveFrom = Day }, default)).StatusCode);
        Payload<CleaningPlanDTO>(await repo.ApprovePlanAsync(s.Admin, s.Company, s.Location, next.Id,
            new() { Revision = next.Revision, EffectiveFrom = Day.AddDays(1) }, default));
        Assert.Equal(draft.Id, Payload<DailyCleaningDTO>(await repo.GetDailyAsync(s.Employee, s.Company, s.Location, Day, default)).PlanId);
        Assert.Equal(next.Id, Payload<DailyCleaningDTO>(await repo.GetDailyAsync(s.Employee, s.Company, s.Location, Day.AddDays(1), default)).PlanId);
    });

    [Fact]
    public Task SharedExecution_Idempotency_Attribution_SignaturesAndPunctuality() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new CleaningWorkflowRepository(db, s.Clock);
        Assert.Equal(409, (await repo.StartAsync(s.Employee, s.Company, s.Location, default)).StatusCode);
        var plan = await Approved(repo, s, new TimeOnly(19, 0));
        Assert.Equal(403, (await repo.StartAsync(s.Customer, s.Company, s.Location, default)).StatusCode);
        var day = Payload<DailyCleaningDTO>(await repo.StartAsync(s.Employee, s.Company, s.Location, default), 201);
        var id = day.ExecutionId!.Value;
        Assert.Equal(plan.Id, day.PlanId);
        Assert.Collection(day.Items, _ => { }, _ => { });
        Assert.Equal(id, Payload<DailyCleaningDTO>(await repo.StartAsync(s.Employee, s.Company, s.Location, default)).ExecutionId);
        var joined = Payload<DailyCleaningDTO>(await repo.StartAsync(s.Second, s.Company, s.Location, default));
        Assert.Collection(joined.Participants, _ => { }, _ => { });
        Assert.Equal(409, (await repo.SignAsync(s.Employee, s.Company, s.Location, id, new() { Confirmed = true }, default)).StatusCode);
        var check1 = day.Items[0].CheckId!.Value;
        var check2 = day.Items[1].CheckId!.Value;
        Assert.Equal(404, (await repo.CheckAsync(s.Employee, s.Company, s.Location, id, int.MaxValue, new() { IsDone = true }, default)).StatusCode);
        var firstCheck = Payload<DailyCleaningDTO>(await repo.CheckAsync(s.Employee, s.Company, s.Location, id, check1, new() { IsDone = true }, default));
        var again = Payload<DailyCleaningDTO>(await repo.CheckAsync(s.Employee, s.Company, s.Location, id, check1, new() { IsDone = true }, default));
        Assert.Equal(firstCheck.Items[0].CheckedAtUtc, again.Items[0].CheckedAtUtc);
        Assert.Equal(409, (await repo.CheckAsync(s.Second, s.Company, s.Location, id, check1, new() { IsDone = false }, default)).StatusCode);
        Payload<DailyCleaningDTO>(await repo.CheckAsync(s.Second, s.Company, s.Location, id, check2, new() { IsDone = true }, default));
        Assert.Null(Payload<DailyCleaningDTO>(await repo.SignAsync(s.Employee, s.Company, s.Location, id, new() { Confirmed = true }, default)).CompletedAtUtc);
        Assert.Equal(409, (await repo.CheckAsync(s.Second, s.Company, s.Location, id, check2, new() { IsDone = false }, default)).StatusCode);
        s.Clock.Now = s.Clock.Now.AddHours(2).AddTicks(7);
        var complete = Payload<DailyCleaningDTO>(await repo.SignAsync(s.Second, s.Company, s.Location, id, new() { Confirmed = true }, default));
        Assert.NotNull(complete.CompletedAtUtc);
        Assert.False(complete.CompletedOnTime);
        Assert.All(complete.Participants, p => Assert.NotNull(p.SignedAtUtc));
        Assert.Collection(complete.Items.Select(x => x.CheckedByParticipantId).Distinct(), _ => { }, _ => { });
        Assert.Equal(complete.CompletedAtUtc, Payload<DailyCleaningDTO>(await repo.SignAsync(s.Second, s.Company, s.Location, id, new() { Confirmed = true }, default)).CompletedAtUtc);
        await using var reloaded = Database.CreateDbContext();
        var persisted = Payload<DailyCleaningDTO>(await new CleaningWorkflowRepository(reloaded, s.Clock)
            .GetDailyAsync(s.Customer, s.Company, s.Location, Day, default));
        Assert.Equal(id, persisted.ExecutionId);
        Assert.Equal(complete.CompletedAtUtc, persisted.CompletedAtUtc);
        Assert.Equal(complete.Participants[1].SignedAtUtc, persisted.Participants[1].SignedAtUtc);
        Assert.Equal(404, (await repo.GetDailyAsync(s.Other, s.Company, s.Location, Day, default)).StatusCode);
        Assert.Equal(1, await db.CleaningExecutions.CountAsync(x => x.CompanyId == s.Company));
    });

    [Fact]
    public Task MissingContract_AndUnassignedWorker_CannotExecute() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new CleaningWorkflowRepository(db, s.Clock);
        await Approved(repo, s);
        await db.Contracts.Where(x => x.CompanyId == s.Company).ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, ContractStatus.Terminated));
        Assert.Equal(409, (await repo.StartAsync(s.Employee, s.Company, s.Location, default)).StatusCode);
        Assert.Equal(404, (await repo.StartAsync(s.Employee, s.OtherCompany, s.ForeignLocation, default)).StatusCode);
        Assert.Empty(await db.CleaningExecutions.Where(x => x.CompanyId == s.Company).ToListAsync());
    });

    [Fact]
    public Task DeletedWorker_PreservesConfirmationWithoutPersonalReference_AndNoDeadlineNoPenalty() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new CleaningWorkflowRepository(db, s.Clock);
        await Approved(repo, s);
        var day = Payload<DailyCleaningDTO>(await repo.StartAsync(s.Employee, s.Company, s.Location, default), 201);
        var id = day.ExecutionId!.Value;
        foreach (var task in day.Items)
            Payload<DailyCleaningDTO>(await repo.CheckAsync(s.Employee, s.Company, s.Location, id, task.CheckId!.Value, new() { IsDone = true }, default));
        var complete = Payload<DailyCleaningDTO>(await repo.SignAsync(s.Employee, s.Company, s.Location, id, new() { Confirmed = true }, default));
        Assert.Null(complete.CompletedOnTime);
        db.ChangeTracker.Clear();
        await db.Users.Where(u => u.Id == s.Employee.UserId).ExecuteDeleteAsync();
        var preserved = await db.CleaningExecutionParticipants.AsNoTracking().SingleAsync(p => p.ExecutionId == id);
        Assert.Null(preserved.EmployeeUserId);
        Assert.NotNull(preserved.SignedAtUtc);
        Assert.Equal(2, await db.CleaningExecutionChecks.CountAsync(x => x.ExecutionId == id));
        Assert.Equal(403, (await repo.GetLocationsAsync(s.Employee, new(), default)).StatusCode);
    });

    [Fact]
    public Task ConcurrentStartsAndDrafts_NeverDuplicateBusinessRows() => WithScenario(async s =>
    {
        async Task<WorkflowResult> Draft()
        {
            await using var ctx = Database.CreateDbContext();
            return await new CleaningWorkflowRepository(ctx, s.Clock).CreatePlanAsync(s.Customer, s.Company, s.Location, Plan(), default);
        }
        var drafts = await Task.WhenAll(Draft(), Draft());
        var created = Assert.Single(drafts, x => x.StatusCode == 201);
        Assert.Single(drafts, x => x.StatusCode == 409);
        var draft = Payload<CleaningPlanDTO>(created, 201);
        await using var db = Database.CreateDbContext();
        var repo = new CleaningWorkflowRepository(db, s.Clock);
        Payload<CleaningPlanDTO>(await repo.ApprovePlanAsync(s.Admin, s.Company, s.Location, draft.Id,
            new() { Revision = draft.Revision, EffectiveFrom = Day }, default));
        async Task<WorkflowResult> Start()
        {
            await using var ctx = Database.CreateDbContext();
            return await new CleaningWorkflowRepository(ctx, s.Clock).StartAsync(s.Employee, s.Company, s.Location, default);
        }
        var runs = await Task.WhenAll(Start(), Start());
        Assert.Single(runs, x => x.StatusCode == 201);
        Assert.Single(runs, x => x.StatusCode is 200 or 409);
        Assert.Equal(1, await db.CleaningExecutions.CountAsync(x => x.CompanyId == s.Company));
        Assert.Equal(1, await db.CleaningExecutionParticipants.CountAsync(x => x.Execution.CompanyId == s.Company));
    });

    [Fact]
    public Task LocationList_SqlQueryCountDoesNotGrowWithPageSize() => WithScenario(async s =>
    {
        var counter = new QueryCounter();
        await using var db = Database.CreateDbContext(counter);
        var repo = new CleaningWorkflowRepository(db, s.Clock);
        Assert.Equal(200, (await repo.GetLocationsAsync(s.Customer, new() { PageSize = 1 }, default)).StatusCode);
        var small = counter.Count;
        counter.Count = 0;
        Assert.Equal(200, (await repo.GetLocationsAsync(s.Customer, new() { PageSize = 50 }, default)).StatusCode);
        Assert.Equal(small, counter.Count);
        Assert.InRange(small, 1, 3);
    });

    private sealed class QueryCounter : DbCommandInterceptor
    {
        public int Count { get; set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Count++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
