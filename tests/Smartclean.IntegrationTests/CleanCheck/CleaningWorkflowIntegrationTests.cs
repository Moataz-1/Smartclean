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
            var reports = cleanup.SiteMonthlyReports.Where(x => ids.Contains(x.CompanyId)).Select(x => x.Id);
            var mailJobs = await cleanup.ReportEmailDeliveries.Where(x => reports.Contains(x.ReportId)).Select(x => x.JobId).ToListAsync();
            await cleanup.MonthlyBonuses.Where(x => reports.Contains(x.ReportId)).ExecuteDeleteAsync();
            await cleanup.SiteMonthlyReports.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.EmailJobs.Where(x => mailJobs.Contains(x.Id)).ExecuteDeleteAsync();
            await cleanup.ReportEmailPreferences.Where(x => ids.Contains(x.CompanyCustomer.CompanyId)).ExecuteDeleteAsync();
            await cleanup.CleanCheckNotifications.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.ContractLocationMonths.Where(x => ids.Contains(x.ContractLocation.CompanyId)).ExecuteDeleteAsync();
            await cleanup.ContractMonths.Where(x => ids.Contains(x.Contract.CompanyId)).ExecuteDeleteAsync();
            await cleanup.OfficeInspections.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.CleaningComplaints.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
            await cleanup.SiteEvaluations.Where(x => ids.Contains(x.CompanyId)).ExecuteDeleteAsync();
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
    public Task MissingSignature_AdminExcusePreservesActualSignerAndPrivateReason() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new CleaningWorkflowRepository(db, s.Clock);
        await Approved(repo, s, new TimeOnly(19, 0));
        var run = Payload<DailyCleaningDTO>(await repo.StartAsync(s.Employee, s.Company, s.Location, default), 201);
        var id = run.ExecutionId!.Value;
        var joined = Payload<DailyCleaningDTO>(await repo.StartAsync(s.Second, s.Company, s.Location, default));
        var second = joined.Participants.Single(p => p.IsOwnParticipation).Id;
        foreach (var check in run.Items)
            Payload<DailyCleaningDTO>(await repo.CheckAsync(s.Employee, s.Company, s.Location, id, check.CheckId!.Value, new() { IsDone = true }, default));
        var signed = Payload<DailyCleaningDTO>(await repo.SignAsync(s.Employee, s.Company, s.Location, id, new() { Confirmed = true }, default));
        Assert.Null(signed.CompletedAtUtc);
        s.Clock.Now = new(2027,2,1,12,0,0,TimeSpan.Zero);
        var evaluations = new EvaluationWorkflowRepository(db, s.Clock);
        var reports = new MonthlyOperationsRepository(db, s.Clock, evaluations);
        Assert.Equal(201, (await evaluations.SubmitAsync(s.Customer, s.Company, s.Location, Monthly(false), default)).StatusCode);
        var month = new ReportMonthDTO { Month = new(2027,1,1) };
        var blocked = await reports.CreateReportAsync(s.Admin, s.Company, s.Location, month, default);
        Assert.Equal(409, blocked.StatusCode);
        Assert.Contains("Mitarbeiterbestätigungen", blocked.Message);
        Assert.Equal(403, (await repo.ExcuseAsync(s.Customer, s.Company, s.Location, id, second, new() { Reason = "Fehlt" }, default)).StatusCode);
        Assert.Equal(400, (await repo.ExcuseAsync(s.Admin, s.Company, s.Location, id, second, new() { Reason = "  " }, default)).StatusCode);
        var complete = Payload<DailyCleaningDTO>(await repo.ExcuseAsync(s.Admin, s.Company, s.Location, id, second, new() { Reason = "Ausgeschieden" }, default));
        Assert.Equal(signed.Participants.Single(p => p.IsOwnParticipation).SignedAtUtc, complete.CompletedAtUtc);
        Assert.True(complete.CompletedOnTime);
        var excused = complete.Participants.Single(p => p.Id == second);
        Assert.Null(excused.SignedAtUtc);
        Assert.NotNull(excused.ExcusedAtUtc);
        Assert.Equal("Ausgeschieden", excused.ExcuseReason);
        Assert.Equal(409, (await repo.SignAsync(s.Second, s.Company, s.Location, id, new() { Confirmed = true }, default)).StatusCode);
        var customer = Payload<DailyCleaningDTO>(await repo.GetDailyAsync(s.Customer, s.Company, s.Location, Day, default));
        Assert.Null(customer.Participants.Single(p => p.Id == second).ExcuseReason);
        Assert.Equal(201, (await reports.CreateReportAsync(s.Admin, s.Company, s.Location, month, default)).StatusCode);
    });

    [Fact]
    public Task LatePersonalSignature_UsesActualTimeAndNoFabricatedSignature() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new CleaningWorkflowRepository(db, s.Clock);
        await Approved(repo, s, new TimeOnly(19, 0));
        var run = Payload<DailyCleaningDTO>(await repo.StartAsync(s.Employee, s.Company, s.Location, default), 201);
        var id = run.ExecutionId!.Value;
        foreach (var check in run.Items)
            Payload<DailyCleaningDTO>(await repo.CheckAsync(s.Employee, s.Company, s.Location, id, check.CheckId!.Value, new() { IsDone = true }, default));
        Assert.Equal(409, (await repo.ExcuseAsync(s.Admin, s.Company, s.Location, id, run.Participants[0].Id, new() { Reason = "Fehlt" }, default)).StatusCode);
        s.Clock.Now = s.Clock.Now.AddDays(1);
        var done = Payload<DailyCleaningDTO>(await repo.SignAsync(s.Employee, s.Company, s.Location, id, new() { Confirmed = true }, default));
        Assert.Equal(s.Clock.Now.UtcDateTime, done.CompletedAtUtc);
        Assert.False(done.CompletedOnTime);
    });

    [Fact]
    public Task EndedContract_CoverageStopsAfterActualDateAndDraftCancellationNeverCounts() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        await db.Contracts.Where(x => x.CompanyId == s.Company).ExecuteUpdateAsync(set => set
            .SetProperty(x => x.Status, ContractStatus.Terminated).SetProperty(x => x.ActualEndDate, Day.AddDays(5)));
        s.Clock.Now = new(2027,3,1,12,0,0,TimeSpan.Zero);
        var repo = new EvaluationWorkflowRepository(db, s.Clock);
        var january = Json(await repo.ScheduleAsync(s.Customer, new() { Kind = EvaluationKind.Monthly, PeriodStart = new(2027,1,1) }, default));
        Assert.Equal(1, january.GetProperty("totalCount").GetInt32());
        var february = Json(await repo.ScheduleAsync(s.Customer, new() { Kind = EvaluationKind.Monthly, PeriodStart = new(2027,2,1) }, default));
        Assert.Equal(0, february.GetProperty("totalCount").GetInt32());
        var monthly = new MonthlyOperationsRepository(db, s.Clock, repo);
        Assert.Equal(409, (await monthly.CreateReportAsync(s.Admin, s.Company, s.Location, new() { Month = new(2027,2,1) }, default)).StatusCode);
        await db.Contracts.Where(x => x.CompanyId == s.Company).ExecuteUpdateAsync(set => set.SetProperty(x => x.ActualEndDate, (DateOnly?)null));
        january = Json(await repo.ScheduleAsync(s.Customer, new() { Kind = EvaluationKind.Monthly, PeriodStart = new(2027,1,1) }, default));
        Assert.Equal(0, january.GetProperty("totalCount").GetInt32());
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

    private static EvaluationWriteDTO Weekly() => new()
    {
        Kind = EvaluationKind.Weekly, PeriodStart = new(2026, 12, 28), Stars = 3, Comment = "Intern: Küche"
    };

    private static EvaluationWriteDTO Monthly(bool consent = true) => new()
    {
        Kind = EvaluationKind.Monthly, PeriodStart = new(2027, 1, 1), Stars = 2,
        CleanlinessStars = 2, ThoroughnessStars = 3, ChecklistStars = 2, Comment = "Privater Hinweis",
        ConsentToPublish = consent, PublicComment = consent ? "Öffentlicher Hinweis" : null
    };

    [Fact]
    public Task EvaluationSchedule_OptionalWeek_ContractScope_AlreadySubmitted_NoNPlusOne() => WithScenario(async s =>
    {
        var counter = new QueryCounter();
        await using var db = Database.CreateDbContext(counter);
        var repo = new EvaluationWorkflowRepository(db, s.Clock);
        var q = new EvaluationScheduleParams { Kind = EvaluationKind.Weekly, PageSize = 1 };
        var first = Json(await repo.ScheduleAsync(s.Customer, q, default));
        Assert.Equal(1, first.GetProperty("totalCount").GetInt32());
        var row = first.GetProperty("data")[0];
        Assert.False(row.GetProperty("required").GetBoolean());
        Assert.True(row.GetProperty("canSubmit").GetBoolean());
        var count = counter.Count;
        counter.Count = 0;
        q.PageSize = 50;
        Assert.Equal(200, (await repo.ScheduleAsync(s.Customer, q, default)).StatusCode);
        Assert.Equal(count, counter.Count);
        Assert.InRange(count, 1, 3);
        Assert.Equal(201, (await repo.SubmitAsync(s.Customer, s.Company, s.Location, Weekly(), default)).StatusCode);
        var submitted = Json(await repo.ScheduleAsync(s.Customer, q, default)).GetProperty("data")[0];
        Assert.True(submitted.GetProperty("hasEvaluation").GetBoolean());
        Assert.False(submitted.GetProperty("canSubmit").GetBoolean());
        Assert.Equal(409, (await repo.SubmitAsync(s.Customer, s.Company, s.SecondLocation, Weekly(), default)).StatusCode);
        Assert.Equal(0, Json(await repo.ScheduleAsync(s.Other, q, default)).GetProperty("totalCount").GetInt32());
        Assert.Equal(403, (await repo.ScheduleAsync(s.Employee, q, default)).StatusCode);
        s.Clock.Now = s.Clock.Now.AddDays(7);
        Assert.Equal(409, (await repo.SubmitAsync(s.Customer, s.Company, s.Location, Weekly(), default)).StatusCode);
    });

    [Fact]
    public Task Evaluation_OnlyApprovedCustomer_ValidPeriodAndStars_RevocationImmediate() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new EvaluationWorkflowRepository(db, s.Clock);
        Assert.Equal(403, (await repo.SubmitAsync(s.Admin, s.Company, s.Location, Weekly(), default)).StatusCode);
        Assert.Equal(403, (await repo.SubmitAsync(s.Employee, s.Company, s.Location, Weekly(), default)).StatusCode);
        Assert.Equal(404, (await repo.SubmitAsync(s.Other, s.Company, s.Location, Weekly(), default)).StatusCode);
        var invalid = Weekly(); invalid.Stars = 6;
        Assert.Equal(400, (await repo.SubmitAsync(s.Customer, s.Company, s.Location, invalid, default)).StatusCode);
        invalid = Weekly(); invalid.ConsentToPublish = true;
        Assert.Equal(400, (await repo.SubmitAsync(s.Customer, s.Company, s.Location, invalid, default)).StatusCode);
        invalid = Weekly(); invalid.PeriodStart = Day;
        Assert.Equal(400, (await repo.SubmitAsync(s.Customer, s.Company, s.Location, invalid, default)).StatusCode);
        await db.CustomerLocationAccesses.Where(x => x.LocationId == s.Location).ExecuteDeleteAsync();
        Assert.Equal(404, (await repo.SubmitAsync(s.Customer, s.Company, s.Location, Weekly(), default)).StatusCode);
        await db.Users.Where(x => x.Id == s.Customer.UserId).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsApproved, false));
        Assert.Equal(403, (await repo.ListAsync(s.Customer, s.Company, s.SecondLocation, new(), default)).StatusCode);
    });

    [Fact]
    public Task MonthlyEvaluation_RequiredDetailed_ConsentPending_PublicProjection_Withdrawal() => WithScenario(async s =>
    {
        s.Clock.Now = new(2027, 3, 1, 12, 0, 0, TimeSpan.Zero);
        await using var db = Database.CreateDbContext();
        var repo = new EvaluationWorkflowRepository(db, s.Clock);
        var schedule = Json(await repo.ScheduleAsync(s.Customer, new() { Kind = EvaluationKind.Monthly, PeriodStart = new(2027, 1, 1) }, default));
        var row = schedule.GetProperty("data")[0];
        Assert.True(row.GetProperty("required").GetBoolean());
        Assert.True(row.GetProperty("overdue").GetBoolean());
        Assert.True(row.GetProperty("canSubmit").GetBoolean());
        var invalid = Monthly(); invalid.ChecklistStars = null;
        Assert.Equal(400, (await repo.SubmitAsync(s.Customer, s.Company, s.Location, invalid, default)).StatusCode);
        var review = Payload<EvaluationDTO>(await repo.SubmitAsync(s.Customer, s.Company, s.Location, Monthly(), default), 201);
        Assert.Equal(ReviewPublication.Pending, review.Publication);
        Assert.Equal(new DateOnly(2027, 1, 31), review.PeriodEnd);
        Assert.Equal(409, (await repo.SubmitAsync(s.Customer, s.Company, s.Location, Monthly(), default)).StatusCode);
        Assert.Equal(0, Json(await repo.PublicAsync(new(), default)).GetProperty("totalCount").GetInt32());
        var publish = new EvaluationPublicationDTO { Publish = true, Revision = review.Revision };
        Assert.Equal(403, (await repo.PublicationAsync(s.Customer, s.Company, s.Location, review.Id, publish, default)).StatusCode);
        Assert.Equal(404, (await repo.PublicationAsync(s.Admin, s.Company, s.SecondLocation, review.Id, publish, default)).StatusCode);
        var published = Payload<EvaluationDTO>(await repo.PublicationAsync(s.Admin, s.Company, s.Location, review.Id, publish, default));
        Assert.Equal(ReviewPublication.Published, published.Publication);
        var publicPage = Json(await repo.PublicAsync(new(), default));
        Assert.Equal(1, publicPage.GetProperty("totalCount").GetInt32());
        Assert.Equal(2m, publicPage.GetProperty("averageStars").GetDecimal());
        var publicRow = publicPage.GetProperty("data")[0];
        Assert.Equal(new[] { "comment", "month", "stars" }, publicRow.EnumerateObject().Select(x => x.Name).Order().ToArray());
        Assert.Equal("Öffentlicher Hinweis", publicRow.GetProperty("comment").GetString());
        Assert.DoesNotContain("Privater Hinweis", publicPage.GetRawText());
        Assert.Equal(409, (await repo.PublicationAsync(s.Admin, s.Company, s.Location, review.Id, publish, default)).StatusCode);
        await db.CustomerLocationAccesses.Where(x => x.LocationId == s.Location).ExecuteDeleteAsync();
        Assert.Equal(404, (await repo.PublicationAsync(s.Other, s.Company, s.Location, review.Id, new() { Publish = false, Revision = published.Revision }, default)).StatusCode);
        Assert.Equal(404, (await repo.ListAsync(s.Customer, s.Company, s.Location, new(), default)).StatusCode);
        var hidden = Payload<EvaluationDTO>(await repo.PublicationAsync(s.Customer, s.Company, s.Location, review.Id,
            new() { Publish = false, Revision = published.Revision }, default));
        Assert.Equal(ReviewPublication.Hidden, hidden.Publication);
        Assert.Null(hidden.PublicComment);
        Assert.Equal("Privater Hinweis", hidden.Comment);
        Assert.Equal(0, Json(await repo.PublicAsync(new(), default)).GetProperty("totalCount").GetInt32());
    });

    [Fact]
    public Task Evaluation_EmployeeOnlyActuallyCompletedPeriod_WithoutPublicationData() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var workflow = new CleaningWorkflowRepository(db, s.Clock);
        await Approved(workflow, s);
        var run = Payload<DailyCleaningDTO>(await workflow.StartAsync(s.Employee, s.Company, s.Location, default), 201);
        foreach (var item in run.Items)
            Payload<DailyCleaningDTO>(await workflow.CheckAsync(s.Employee, s.Company, s.Location, run.ExecutionId!.Value,
                item.CheckId!.Value, new() { IsDone = true }, default));
        Payload<DailyCleaningDTO>(await workflow.SignAsync(s.Employee, s.Company, s.Location, run.ExecutionId!.Value,
            new() { Confirmed = true }, default));
        s.Clock.Now = new(2027, 2, 1, 12, 0, 0, TimeSpan.Zero);
        var repo = new EvaluationWorkflowRepository(db, s.Clock);
        Assert.Equal(201, (await repo.SubmitAsync(s.Customer, s.Company, s.Location, Monthly(false), default)).StatusCode);
        var result = await repo.ListAsync(s.Employee, s.Company, s.Location, new(), default);
        Assert.Equal(200, result.StatusCode);
        var row = Json(result).GetProperty("data")[0];
        Assert.Equal(2, row.GetProperty("stars").GetInt32());
        Assert.False(row.TryGetProperty("customerUserId", out _));
        Assert.False(row.TryGetProperty("publication", out _));
        Assert.False(row.TryGetProperty("publicComment", out _));
        Assert.Equal(404, (await repo.ListAsync(s.Second, s.Company, s.Location, new(), default)).StatusCode);
    });

    [Fact]
    public Task Evaluation_ConcurrentSubmission_OneSitePeriod() => WithScenario(async s =>
    {
        async Task<WorkflowResult> Submit()
        {
            await using var db = Database.CreateDbContext();
            return await new EvaluationWorkflowRepository(db, s.Clock).SubmitAsync(s.Customer, s.Company, s.Location, Weekly(), default);
        }
        var results = await Task.WhenAll(Submit(), Submit());
        Assert.Single(results, x => x.StatusCode == 201);
        Assert.Single(results, x => x.StatusCode == 409);
        await using var check = Database.CreateDbContext();
        Assert.Equal(1, await check.SiteEvaluations.CountAsync(x => x.CompanyId == s.Company));
    });

    [Fact]
    public Task Evaluation_NoConsentNeverPublishes_DeletedCustomerHidesPublicReview() => WithScenario(async s =>
    {
        s.Clock.Now = new(2027, 3, 1, 12, 0, 0, TimeSpan.Zero);
        await using var db = Database.CreateDbContext();
        var repo = new EvaluationWorkflowRepository(db, s.Clock);
        var privateReview = Payload<EvaluationDTO>(await repo.SubmitAsync(s.Customer, s.Company, s.Location, Monthly(false), default), 201);
        Assert.Equal(409, (await repo.PublicationAsync(s.Admin, s.Company, s.Location, privateReview.Id,
            new() { Publish = true, Revision = privateReview.Revision }, default)).StatusCode);
        var next = Monthly(); next.PeriodStart = new(2027, 2, 1);
        var review = Payload<EvaluationDTO>(await repo.SubmitAsync(s.Customer, s.Company, s.Location, next, default), 201);
        Payload<EvaluationDTO>(await repo.PublicationAsync(s.Admin, s.Company, s.Location, review.Id,
            new() { Publish = true, Revision = review.Revision }, default));
        db.ChangeTracker.Clear();
        await db.Users.Where(x => x.Id == s.Customer.UserId).ExecuteDeleteAsync();
        Assert.Equal(0, Json(await repo.PublicAsync(new(), default)).GetProperty("totalCount").GetInt32());
        Assert.Equal(2, await db.SiteEvaluations.CountAsync(x => x.CompanyId == s.Company && x.CustomerUserId == null));
    });

    private static ComplaintCreateDTO Complaint(string title = "Boden nicht sauber") => new()
    {
        Category = ComplaintCategory.Floors, Title = title, Description = "Bitte nacharbeiten"
    };

    [Fact]
    public Task Complaint_StateMachine_AssignmentHistory_DeadlineScope() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new QualityManagementRepository(db,s.Clock,new Smartclean.Application.Services.CleanCheck.ComplaintSla());
        Assert.Equal(404,(await repo.CreateComplaintAsync(s.Other,s.Company,s.Location,Complaint(),default)).StatusCode);
        Assert.Equal(403,(await repo.CreateComplaintAsync(s.Employee,s.Company,s.Location,Complaint(),default)).StatusCode);
        var urgent = Complaint(); urgent.Urgent = true;
        Assert.Equal(400,(await repo.CreateComplaintAsync(s.Customer,s.Company,s.Location,urgent,default)).StatusCode);
        var badVisit = Complaint(); badVisit.ExecutionId = int.MaxValue;
        Assert.Equal(404,(await repo.CreateComplaintAsync(s.Customer,s.Company,s.Location,badVisit,default)).StatusCode);
        var created = Payload<ComplaintDTO>(await repo.CreateComplaintAsync(s.Customer,s.Company,s.Location,Complaint(),default),201);
        Assert.Equal(ComplaintStatus.Open,created.Status);
        Assert.False(created.ResponseLate);
        Assert.Equal(0,Json(await repo.ComplaintsAsync(s.Employee,s.Company,s.Location,new(),default)).GetProperty("totalCount").GetInt32());
        var ack = Payload<ComplaintDTO>(await repo.UpdateComplaintAsync(s.Admin,s.Company,s.Location,created.Id,
            new(){Revision=created.Revision,Status=ComplaintStatus.Acknowledged},default));
        Assert.NotNull(ack.FirstResponseAtUtc);
        Assert.Equal(409,(await repo.UpdateComplaintAsync(s.Customer,s.Company,s.Location,created.Id,
            new(){Revision=ack.Revision,Status=ComplaintStatus.Resolved},default)).StatusCode);
        var assigned = Payload<ComplaintDTO>(await repo.AssignComplaintAsync(s.Admin,s.Company,s.Location,created.Id,
            new(){Revision=ack.Revision,EmployeeUserId=s.Employee.UserId},default));
        Assert.Equal(s.Employee.UserId,assigned.AssignedEmployeeUserId);
        Assert.Equal(404,(await repo.ComplaintEventsAsync(s.Second,s.Company,s.Location,created.Id,new(),default)).StatusCode);
        var work = Payload<ComplaintDTO>(await repo.UpdateComplaintAsync(s.Employee,s.Company,s.Location,created.Id,
            new(){Revision=assigned.Revision,Status=ComplaintStatus.InProgress},default));
        Assert.Null(work.AssignedEmployeeUserId);
        Assert.Equal(409,(await repo.UpdateComplaintAsync(s.Employee,s.Company,s.Location,created.Id,
            new(){Revision=assigned.Revision,Status=ComplaintStatus.Resolved},default)).StatusCode);
        var resolved = Payload<ComplaintDTO>(await repo.UpdateComplaintAsync(s.Employee,s.Company,s.Location,created.Id,
            new(){Revision=work.Revision,Status=ComplaintStatus.Resolved,Note="Nachgereinigt"},default));
        var closed = Payload<ComplaintDTO>(await repo.UpdateComplaintAsync(s.Customer,s.Company,s.Location,created.Id,
            new(){Revision=resolved.Revision,Status=ComplaintStatus.Closed},default));
        Assert.NotNull(closed.ClosedAtUtc);
        var reopened = Payload<ComplaintDTO>(await repo.UpdateComplaintAsync(s.Customer,s.Company,s.Location,created.Id,
            new(){Revision=closed.Revision,Status=ComplaintStatus.Reopened},default));
        Assert.Null(reopened.ClosedAtUtc);
        Assert.Equal(ack.FirstResponseAtUtc,reopened.FirstResponseAtUtc);
        Assert.Equal(7,Json(await repo.ComplaintEventsAsync(s.Customer,s.Company,s.Location,created.Id,new(),default)).GetProperty("totalCount").GetInt32());
    });

    [Fact]
    public Task Complaint_RepeatedWithin30Days_VisitAndOverdueEscalation() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new QualityManagementRepository(db,s.Clock,new Smartclean.Application.Services.CleanCheck.ComplaintSla());
        var first = Payload<ComplaintDTO>(await repo.CreateComplaintAsync(s.Customer,s.Company,s.Location,Complaint(),default),201);
        s.Clock.Now = new DateTimeOffset(first.ResponseDueAtUtc.AddMinutes(1));
        var repeated = Payload<ComplaintDTO>(await repo.CreateComplaintAsync(s.Customer,s.Company,s.Location,Complaint("  BODEN    nicht sauber "),default),201);
        Assert.True(repeated.RequiresVisit);
        var attention = Json(await repo.ComplaintsAsync(s.Admin,0,0,new(){NeedsAttention=true},default));
        Assert.Equal(2,attention.GetProperty("totalCount").GetInt32());
        var ack = Payload<ComplaintDTO>(await repo.UpdateComplaintAsync(s.Admin,s.Company,s.Location,first.Id,
            new(){Revision=first.Revision,Status=ComplaintStatus.Acknowledged},default));
        Assert.True(ack.ResponseLate);
        var visited = Payload<ComplaintDTO>(await repo.CompleteVisitAsync(s.Admin,s.Company,s.Location,repeated.Id,
            new(){Revision=repeated.Revision,Note="Besuch durchgeführt"},default));
        Assert.NotNull(visited.VisitCompletedAtUtc);
        Assert.Equal(0,Json(await repo.ComplaintsAsync(s.Admin,0,0,new(){NeedsAttention=true},default)).GetProperty("totalCount").GetInt32());
        s.Clock.Now = s.Clock.Now.AddDays(31);
        Assert.False(Payload<ComplaintDTO>(await repo.CreateComplaintAsync(s.Customer,s.Company,s.Location,Complaint(),default),201).RequiresVisit);
    });

    [Fact]
    public Task OfficeInspection_SixAreas_AdminOnly_PrivatePhoto_OnePerMonth() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new QualityManagementRepository(db,s.Clock,new Smartclean.Application.Services.CleanCheck.ComplaintSla());
        var dto = new OfficeInspectionWriteDTO { Items=Enum.GetValues<OfficeArea>().Select(a => new OfficeInspectionItemWriteDTO
            {Area=a,Condition=OfficeCondition.Good,Observation="Geprüft"}).ToList() };
        Assert.Equal(403,(await repo.CreateInspectionAsync(s.Customer,s.Company,s.Location,dto,default)).StatusCode);
        var bad = new OfficeInspectionWriteDTO{Items=dto.Items.Take(5).ToList()};
        Assert.Equal(400,(await repo.CreateInspectionAsync(s.Admin,s.Company,s.Location,bad,default)).StatusCode);
        var created = Payload<OfficeInspectionDTO>(await repo.CreateInspectionAsync(s.Admin,s.Company,s.Location,dto,default),201);
        Assert.Equal(6,created.Items.Count);
        Assert.Equal(409,(await repo.CreateInspectionAsync(s.Admin,s.Company,s.Location,dto,default)).StatusCode);
        Assert.Equal(404,(await repo.InspectionAsync(s.Other,s.Company,s.Location,created.Id,default)).StatusCode);
        Assert.Equal(403,(await repo.InspectionAsync(s.Employee,s.Company,s.Location,created.Id,default)).StatusCode);
        var item = created.Items[0].Id;
        // API sanitizer separately verifies and re-encodes actual images; DB test verifies restricted attachment storage/retrieval.
        byte[] jpeg = [255,216,255,217];
        Assert.Equal(403,(await repo.AddPhotoAsync(s.Customer,s.Company,s.Location,created.Id,item,jpeg,default)).StatusCode);
        Assert.Equal(201,(await repo.AddPhotoAsync(s.Admin,s.Company,s.Location,created.Id,item,jpeg,default)).StatusCode);
        Assert.Equal(409,(await repo.AddPhotoAsync(s.Admin,s.Company,s.Location,created.Id,item,jpeg,default)).StatusCode);
        Assert.Equal(404,(await repo.PhotoAsync(s.Other,s.Company,s.Location,created.Id,item,default)).StatusCode);
        Assert.Equal(jpeg,Payload<byte[]>(await repo.PhotoAsync(s.Customer,s.Company,s.Location,created.Id,item,default)));
        Assert.True(Payload<OfficeInspectionDTO>(await repo.InspectionAsync(s.Customer,s.Company,s.Location,created.Id,default)).Items[0].HasPhoto);
    });

    [Fact]
    public Task Complaint_ConcurrentRevision_OnlyOneTransition() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var repo = new QualityManagementRepository(db,s.Clock,new Smartclean.Application.Services.CleanCheck.ComplaintSla());
        var opened = Payload<ComplaintDTO>(await repo.CreateComplaintAsync(s.Customer,s.Company,s.Location,Complaint(),default),201);
        async Task<WorkflowResult> Acknowledge()
        {
            await using var ctx = Database.CreateDbContext();
            return await new QualityManagementRepository(ctx,s.Clock,new Smartclean.Application.Services.CleanCheck.ComplaintSla())
                .UpdateComplaintAsync(s.Admin,s.Company,s.Location,opened.Id,new(){Revision=opened.Revision,Status=ComplaintStatus.Acknowledged},default);
        }
        var results = await Task.WhenAll(Acknowledge(),Acknowledge());
        Assert.Single(results,x => x.StatusCode==200);
        Assert.Single(results,x => x.StatusCode==409);
        Assert.Equal(2,await db.ComplaintEvents.CountAsync(x => x.ComplaintId==opened.Id));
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

    [Fact]
    public Task MonthlyReport_ArchiveEmailConsentAndRevokedAccess() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var evaluations = new EvaluationWorkflowRepository(db, s.Clock);
        var repo = new MonthlyOperationsRepository(db, s.Clock, evaluations);
        var month = new ReportMonthDTO { Month = new(2027,1,1) };
        Assert.Equal(400, (await repo.CreateReportAsync(s.Admin,s.Company,s.Location,month,default)).StatusCode);
        s.Clock.Now = new(2027,2,1,12,0,0,TimeSpan.Zero);
        Assert.Equal(409, (await repo.CreateReportAsync(s.Admin,s.Company,s.Location,month,default)).StatusCode);
        Assert.Equal(201, (await evaluations.SubmitAsync(s.Customer,s.Company,s.Location,Monthly(false),default)).StatusCode);
        Assert.False(Json(await repo.PreferenceAsync(s.Customer,s.Company,null,default)).GetProperty("emailEnabled").GetBoolean());
        Assert.Equal(404, (await repo.PreferenceAsync(s.Other,s.Company,true,default)).StatusCode);
        Assert.Equal(200, (await repo.PreferenceAsync(s.Customer,s.Company,true,default)).StatusCode);
        Assert.Equal(403, (await repo.CreateReportAsync(s.Customer,s.Company,s.Location,month,default)).StatusCode);
        var report=Payload<ReportHeader>(await repo.CreateReportAsync(s.Admin,s.Company,s.Location,month,default),201);
        Assert.Equal(409, (await repo.CreateReportAsync(s.Admin,s.Company,s.Location,month,default)).StatusCode);
        var snapshot=Json(await repo.ReportAsync(s.Customer,s.Company,report.Id,false,default)).GetProperty("report");
        Assert.Equal(2,snapshot.GetProperty("stars").GetInt32());
        Assert.False(snapshot.TryGetProperty("profit",out _));
        Assert.False(snapshot.TryGetProperty("employeeUserId",out _));
        var pdf=Payload<byte[]>(await repo.ReportAsync(s.Customer,s.Company,report.Id,true,default));
        Assert.StartsWith("%PDF-1.4",System.Text.Encoding.ASCII.GetString(pdf));
        Assert.Equal(404,(await repo.ReportAsync(s.Other,s.Company,report.Id,true,default)).StatusCode);
        Assert.Equal(403,(await repo.ReportAsync(s.Employee,s.Company,report.Id,true,default)).StatusCode);
        var delivery=await db.ReportEmailDeliveries.SingleAsync(x=>x.ReportId==report.Id);
        var attachment=await repo.PrepareAsync(delivery.JobId,"sender@example.invalid",default);
        Assert.NotNull(attachment);
        Assert.Equal(pdf,attachment.AttachmentBytes);
        Assert.Equal("SmartClean-2027-01.pdf",attachment.AttachmentName);
        await repo.PreferenceAsync(s.Customer,s.Company,false,default);
        Assert.Null(await repo.PrepareAsync(delivery.JobId,"sender@example.invalid",default));
        var notifications=Json(await repo.NotificationsAsync(s.Customer,new(),default)).GetProperty("data");
        var notificationId=notifications[0].GetProperty("id").GetInt32();
        Assert.Equal(404,(await repo.MarkReadAsync(s.Other,notificationId,default)).StatusCode);
        var read=Json(await repo.MarkReadAsync(s.Customer,notificationId,default)).GetProperty("readAtUtc");
        Assert.Equal(read.GetString(),Json(await repo.MarkReadAsync(s.Customer,notificationId,default)).GetProperty("readAtUtc").GetString());
        await db.CustomerLocationAccesses.Where(x=>x.LocationId==s.Location).ExecuteDeleteAsync();
        Assert.Equal(404,(await repo.ReportAsync(s.Customer,s.Company,report.Id,true,default)).StatusCode);
        Assert.Equal(pdf,Payload<byte[]>(await repo.ReportAsync(s.Admin,s.Company,report.Id,true,default)));
    });

    private static ContractLocationMonthWriteDTO Amounts(decimal revenue, decimal employeeCosts) =>
        new() { RevenueNet = revenue, EmployeeCosts = employeeCosts, EmployerCosts = 0,
            MaterialCosts = 0, TransportCosts = 0, OtherAllocatedCosts = 0 };

    [Fact]
    public Task FinancialMonth_Lifecycle_IndependentSiteCaps_AndImmutableClose() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var firstLink = await db.ContractLocations.SingleAsync(x => x.LocationId == s.Location);
        var contractId = firstLink.ContractId;
        var secondLink = new ContractLocation { CompanyId = s.Company, ContractId = contractId,
            LocationId = s.SecondLocation, StartDate = Day, AgreedMonthlyRevenue = 100 };
        db.ContractLocations.Add(secondLink);
        await db.SaveChangesAsync();
        var service = new ContractFinanceRepository(db, s.Clock);
        var january = new ContractMonthCreateDTO { Month = new(2027, 1, 1) };
        Assert.Equal(403, (await service.CreateAsync(s.Customer, s.Company, contractId, january, default)).StatusCode);
        Assert.Equal(403, (await service.ListAsync(s.Employee, s.Company, contractId, new(), default)).StatusCode);
        Assert.Equal(404, (await service.CreateAsync(s.Admin, s.OtherCompany, contractId, january, default)).StatusCode);
        Assert.Equal(400, (await service.CreateAsync(s.Admin, s.Company, contractId, new() { Month = Day }, default)).StatusCode);
        Assert.Equal(400, (await service.CreateAsync(s.Admin, s.Company, contractId, new() { Month = new(2027, 2, 1) }, default)).StatusCode);
        var month = Payload<ContractMonthDTO>(await service.CreateAsync(s.Admin, s.Company, contractId, january, default), 201);
        var monthId = month.Id;
        Assert.Equal(2, month.MissingLocationCount);
        Assert.Equal(0m, month.MaximumBonus);
        Assert.Equal(409, (await service.CreateAsync(s.Admin, s.Company, contractId, january, default)).StatusCode);
        Assert.Equal(404, (await service.DetailAsync(s.Admin, s.OtherCompany, contractId, monthId, default)).StatusCode);
        var sites = Json(await service.ListLocationsAsync(s.Admin, s.Company, contractId, monthId, new(), default));
        Assert.Equal(2, sites.GetProperty("totalCount").GetInt32());
        Assert.All(sites.GetProperty("data").EnumerateArray(), x => Assert.Equal(JsonValueKind.Null, x.GetProperty("finance").ValueKind));
        var empty = Payload<ContractMonthLocationDTO>(await service.GetLocationAsync(s.Admin, s.Company, contractId, monthId, firstLink.Id, default));
        Assert.Null(empty.Finance);
        Assert.Equal(500m, empty.SuggestedMonthlyRevenue);
        Assert.Equal(400, (await service.SaveLocationAsync(s.Admin, s.Company, contractId, monthId, firstLink.Id, new(), default)).StatusCode);
        Assert.Equal(400, (await service.SaveLocationAsync(s.Admin, s.Company, contractId, monthId, firstLink.Id, Amounts(1.001m, 0), default)).StatusCode);
        Assert.Equal(400, (await service.SaveLocationAsync(s.Admin, s.Company, contractId, monthId, firstLink.Id, Amounts(10, -1), default)).StatusCode);
        Assert.Equal(404, (await service.SaveLocationAsync(s.Admin, s.Company, contractId, monthId, int.MaxValue, Amounts(10, 0), default)).StatusCode);
        var finance = Payload<ContractLocationMonthDTO>(await service.SaveLocationAsync(s.Admin, s.Company, contractId, monthId, firstLink.Id, Amounts(1500, 500), default), 201);
        Assert.Equal(1000m, finance.ProfitBeforeBonusAndTaxes);
        Assert.Equal(200m, finance.MaximumBonus);
        var updated = Payload<ContractLocationMonthDTO>(await service.SaveLocationAsync(s.Admin, s.Company, contractId, monthId, firstLink.Id, Amounts(1500.03m, 500), default));
        Assert.Equal(finance.Id, updated.Id);
        Assert.Equal(200m, updated.MaximumBonus); // floor fractional cents, not nearest cent
        Assert.Equal(409, (await service.CloseAsync(s.Admin, s.Company, contractId, monthId, default)).StatusCode);
        s.Clock.Now = new(2027, 2, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(409, (await service.CloseAsync(s.Admin, s.Company, contractId, monthId, default)).StatusCode);
        var loss = Payload<ContractLocationMonthDTO>(await service.SaveLocationAsync(s.Admin, s.Company, contractId, monthId, secondLink.Id, Amounts(100, 500), default), 201);
        Assert.Equal(-400m, loss.ProfitBeforeBonusAndTaxes);
        Assert.Equal(0m, loss.MaximumBonus);
        month = Payload<ContractMonthDTO>(await service.DetailAsync(s.Admin, s.Company, contractId, monthId, default));
        Assert.Equal(600.03m, month.ProfitBeforeBonusAndTaxes);
        Assert.Equal(200m, month.MaximumBonus);
        Assert.Equal(2, month.RecordedLocationCount);
        Assert.Equal(0, month.MissingLocationCount);
        month = Payload<ContractMonthDTO>(await service.CloseAsync(s.Admin, s.Company, contractId, monthId, default));
        Assert.Equal(ContractMonthStatus.Closed, month.Status);
        Assert.Equal(s.Admin.UserId, month.ClosedByUserId);
        Assert.Equal(s.Clock.Now.UtcDateTime, month.ClosedAtUtc);
        Assert.Equal(409, (await service.CloseAsync(s.Admin, s.Company, contractId, monthId, default)).StatusCode);
        Assert.Equal(409, (await service.SaveLocationAsync(s.Admin, s.Company, contractId, monthId, firstLink.Id, Amounts(0, 0), default)).StatusCode);
        var archived = Payload<ContractMonthLocationDTO>(await service.GetLocationAsync(s.Admin, s.Company, contractId, monthId, firstLink.Id, default));
        Assert.Null(archived.SuggestedMonthlyRevenue);
        Assert.Equal(1500.03m, archived.Finance!.RevenueNet);
        var closedList = Json(await service.ListAsync(s.Admin, s.Company, contractId, new() { Status = ContractMonthStatus.Closed }, default));
        Assert.Equal(1, closedList.GetProperty("totalCount").GetInt32());
        Assert.Equal(200m, closedList.GetProperty("data")[0].GetProperty("maximumBonus").GetDecimal());
    });

    [Fact]
    public Task FinancialMonth_ActualContractEndAndCoverage() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var firstLink = await db.ContractLocations.SingleAsync(x => x.LocationId == s.Location);
        var contract = await db.Contracts.AsTracking().SingleAsync(x => x.Id == firstLink.ContractId);
        var later = new ContractLocation { CompanyId = s.Company, ContractId = contract.Id, LocationId = s.SecondLocation,
            StartDate = Day.AddDays(10), AgreedMonthlyRevenue = 500 };
        db.ContractLocations.Add(later);
        contract.Status = ContractStatus.Terminated;
        contract.ActualEndDate = Day.AddDays(1);
        await db.SaveChangesAsync();
        s.Clock.Now = new(2027, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var service = new ContractFinanceRepository(db, s.Clock);
        Assert.Equal(409, (await service.CreateAsync(s.Admin, s.Company, contract.Id, new() { Month = new(2027, 2, 1) }, default)).StatusCode);
        var month = Payload<ContractMonthDTO>(await service.CreateAsync(s.Admin, s.Company, contract.Id, new() { Month = new(2027, 1, 1) }, default), 201);
        Assert.Equal(1, month.LocationCount);
        Assert.Equal(409, (await service.SaveLocationAsync(s.Admin, s.Company, contract.Id, month.Id, later.Id, Amounts(10, 0), default)).StatusCode);
        Assert.Equal(404, (await service.GetLocationAsync(s.Admin, s.Company, contract.Id, month.Id, later.Id, default)).StatusCode);
        Payload<ContractLocationMonthDTO>(await service.SaveLocationAsync(s.Admin, s.Company, contract.Id, month.Id, firstLink.Id, Amounts(0, 0), default), 201);
        Assert.Equal(ContractMonthStatus.Closed, Payload<ContractMonthDTO>(await service.CloseAsync(s.Admin, s.Company, contract.Id, month.Id, default)).Status);
    });

    [Fact]
    public Task FinancialMonth_ConcurrentCreationAndClose_OnlyOneSucceeds() => WithScenario(async s =>
    {
        await using var db = Database.CreateDbContext();
        var link = await db.ContractLocations.SingleAsync(x => x.LocationId == s.Location);
        var service = new ContractFinanceRepository(db, s.Clock);
        async Task<WorkflowResult> Create()
        {
            await using var context = Database.CreateDbContext();
            return await new ContractFinanceRepository(context, s.Clock).CreateAsync(s.Admin, s.Company, link.ContractId,
                new() { Month = new(2027, 1, 1) }, default);
        }
        var results = await Task.WhenAll(Create(), Create());
        var month = Payload<ContractMonthDTO>(Assert.Single(results, x => x.StatusCode == 201), 201);
        Assert.Single(results, x => x.StatusCode == 409);
        Payload<ContractLocationMonthDTO>(await service.SaveLocationAsync(s.Admin, s.Company, link.ContractId, month.Id, link.Id, Amounts(10, 0), default), 201);
        s.Clock.Now = new(2027, 2, 1, 0, 0, 0, TimeSpan.Zero);
        async Task<WorkflowResult> Close()
        {
            await using var context = Database.CreateDbContext();
            return await new ContractFinanceRepository(context, s.Clock).CloseAsync(s.Admin, s.Company, link.ContractId, month.Id, default);
        }
        var closes = await Task.WhenAll(Close(), Close());
        Assert.Single(closes, x => x.StatusCode == 200);
        Assert.Single(closes, x => x.StatusCode == 409);
        Assert.Equal(1, await db.ContractMonths.CountAsync(x => x.ContractId == link.ContractId));
        Assert.Equal(1, await db.ContractLocationMonths.CountAsync(x => x.ContractMonthId == month.Id));
    });

    [Fact]
    public Task FinancialMonth_QueryCountConstantAcrossPageSizes() => WithScenario(async s =>
    {
        var counter = new QueryCounter();
        await using var db = Database.CreateDbContext(counter);
        var link = await db.ContractLocations.SingleAsync(x => x.LocationId == s.Location);
        db.ContractLocations.Add(new ContractLocation { CompanyId = s.Company, ContractId = link.ContractId,
            LocationId = s.SecondLocation, StartDate = Day, AgreedMonthlyRevenue = 500 });
        await db.SaveChangesAsync();
        s.Clock.Now = new(2027, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var service = new ContractFinanceRepository(db, s.Clock);
        var month = Payload<ContractMonthDTO>(await service.CreateAsync(s.Admin, s.Company, link.ContractId, new() { Month = new(2027, 1, 1) }, default), 201);
        Payload<ContractMonthDTO>(await service.CreateAsync(s.Admin, s.Company, link.ContractId, new() { Month = new(2027, 2, 1) }, default), 201);
        counter.Count = 0;
        Assert.Equal(200, (await service.ListAsync(s.Admin, s.Company, link.ContractId, new() { PageSize = 1 }, default)).StatusCode);
        var small = counter.Count;
        counter.Count = 0;
        Assert.Equal(200, (await service.ListAsync(s.Admin, s.Company, link.ContractId, new() { PageSize = 50 }, default)).StatusCode);
        Assert.Equal(small, counter.Count);
        Assert.InRange(small, 1, 4);
        counter.Count = 0;
        Assert.Equal(200, (await service.ListLocationsAsync(s.Admin, s.Company, link.ContractId, month.Id, new() { PageSize = 1 }, default)).StatusCode);
        small = counter.Count;
        counter.Count = 0;
        Assert.Equal(200, (await service.ListLocationsAsync(s.Admin, s.Company, link.ContractId, month.Id, new() { PageSize = 50 }, default)).StatusCode);
        Assert.Equal(small, counter.Count);
        Assert.InRange(small, 1, 4);
    });

    [Fact]
    public Task MonthlyBonus_TwoWorkers_Replacement_ApprovedOnly_ExactCents() => WithScenario(async s =>
    {
        await using var db=Database.CreateDbContext();
        var workflow=new CleaningWorkflowRepository(db,s.Clock);
        var evaluations=new EvaluationWorkflowRepository(db,s.Clock);
        var repo=new MonthlyOperationsRepository(db,s.Clock,evaluations);
        var link=await db.ContractLocations.AsTracking().SingleAsync(x=>x.LocationId==s.Location);
        link.EndDate=Day.AddDays(1);
        await db.SaveChangesAsync();
        await Approved(workflow,s);
        var first=Payload<DailyCleaningDTO>(await workflow.StartAsync(s.Employee,s.Company,s.Location,default),201);
        Payload<DailyCleaningDTO>(await workflow.StartAsync(s.Second,s.Company,s.Location,default));
        async Task Finish(DailyCleaningDTO run,CleanCheckActor who)
        {
            foreach(var item in run.Items)
                Payload<DailyCleaningDTO>(await workflow.CheckAsync(who,s.Company,s.Location,run.ExecutionId!.Value,item.CheckId!.Value,new(){IsDone=true},default));
            Payload<DailyCleaningDTO>(await workflow.SignAsync(who,s.Company,s.Location,run.ExecutionId!.Value,new(){Confirmed=true},default));
        }
        await Finish(first,s.Employee);
        Payload<DailyCleaningDTO>(await workflow.SignAsync(s.Second,s.Company,s.Location,first.ExecutionId!.Value,new(){Confirmed=true},default));
        s.Clock.Now=s.Clock.Now.AddDays(1);
        var second=Payload<DailyCleaningDTO>(await workflow.StartAsync(s.Second,s.Company,s.Location,default),201);
        await Finish(second,s.Second);
        s.Clock.Now=new(2027,2,1,12,0,0,TimeSpan.Zero);
        var evaluation=Monthly(false);
        evaluation.Stars=5;evaluation.CleanlinessStars=5;evaluation.ThoroughnessStars=5;evaluation.ChecklistStars=5;
        Assert.Equal(201,(await evaluations.SubmitAsync(s.Customer,s.Company,s.Location,evaluation,default)).StatusCode);
        var financeWorkflow = new ContractFinanceRepository(db, s.Clock);
        var month = Payload<ContractMonthDTO>(await financeWorkflow.CreateAsync(s.Admin, s.Company, link.ContractId,
            new() { Month = new(2027, 1, 1) }, default), 201);
        var finance = Payload<ContractLocationMonthDTO>(await financeWorkflow.SaveLocationAsync(s.Admin, s.Company, link.ContractId,
            month.Id, link.Id, Amounts(750, 250), default), 201);
        Assert.Equal(409,(await repo.CreateBonusAsync(s.Admin,s.Company,finance.Id,default)).StatusCode);
        Payload<ContractMonthDTO>(await financeWorkflow.CloseAsync(s.Admin, s.Company, link.ContractId, month.Id, default));
        Assert.Equal(409,(await repo.CreateBonusAsync(s.Admin,s.Company,finance.Id,default)).StatusCode);
        Assert.Equal(201,(await repo.CreateReportAsync(s.Admin,s.Company,s.Location,new(){Month=month.Month},default)).StatusCode);
        var bonus=Payload<BonusDetailDTO>(await repo.CreateBonusAsync(s.Admin,s.Company,finance.Id,default),201);
        Assert.Equal(10000L,bonus.MaximumCents);
        Assert.Equal(10000L,bonus.AwardedCents);
        Assert.Equal(2,bonus.ScheduledDays);
        Assert.Equal(2500L,bonus.Shares.Where(x=>x.EmployeeUserId==s.Employee.UserId).Sum(x=>x.AmountCents));
        Assert.Equal(7500L,bonus.Shares.Where(x=>x.EmployeeUserId==s.Second.UserId).Sum(x=>x.AmountCents));
        Assert.Equal(0,Json(await repo.MyBonusesAsync(s.Employee,new(),default)).GetProperty("totalCount").GetInt32());
        Assert.Equal(0,Json(await repo.NotificationsAsync(s.Employee,new(),default)).GetProperty("totalCount").GetInt32());
        Assert.Equal(403,(await repo.BonusAsync(s.Customer,s.Company,bonus.Id,default)).StatusCode);
        Assert.Equal(404,(await repo.BonusAsync(s.Admin,s.OtherCompany,bonus.Id,default)).StatusCode);
        Assert.Equal(409,(await repo.CreateBonusAsync(s.Admin,s.Company,finance.Id,default)).StatusCode);
        async Task<WorkflowResult> Approve()
        {
            await using var context=Database.CreateDbContext();
            var service=new MonthlyOperationsRepository(context,s.Clock,new EvaluationWorkflowRepository(context,s.Clock));
            return await service.ApproveBonusAsync(s.Admin,s.Company,bonus.Id,default);
        }
        var approvals=await Task.WhenAll(Approve(),Approve());
        Assert.Single(approvals,x=>x.StatusCode==200);
        Assert.Single(approvals,x=>x.StatusCode==409);
        db.ChangeTracker.Clear();
        Assert.Equal(409,(await repo.ApproveBonusAsync(s.Admin,s.Company,bonus.Id,default)).StatusCode);
        var own=Json(await repo.MyBonusesAsync(s.Employee,new(),default)).GetProperty("data")[0];
        Assert.Equal(2500L,own.GetProperty("amountCents").GetInt64());
        Assert.False(own.TryGetProperty("maximumCents",out _));
        Assert.Equal(1,Json(await repo.NotificationsAsync(s.Employee,new(),default)).GetProperty("totalCount").GetInt32());
        Assert.Equal(1,Json(await repo.NotificationsAsync(s.Second,new(),default)).GetProperty("totalCount").GetInt32());
        var dashboard=new CleanCheckDashboardRepository(db,s.Clock);
        var financeSummary=Json(await dashboard.DashboardAsync(s.Admin,new(){CompanyId=s.Company},default)).GetProperty("finance");
        Assert.Equal(750m,financeSummary.GetProperty("revenueNet").GetDecimal());
        Assert.Equal(250m,financeSummary.GetProperty("costs").GetDecimal());
        Assert.Equal(500m,financeSummary.GetProperty("profitBeforeTaxAndBonus").GetDecimal());
        var events=Json(await dashboard.HistoryAsync(s.Admin,s.Company,new(){FromDate=Day,ToDate=new(2027,2,1)},default)).GetProperty("data");
        Assert.Contains(events.EnumerateArray(),x=>x.GetProperty("type").GetString()=="Prämie genehmigt");
        Assert.Contains(events.EnumerateArray(),x=>x.GetProperty("type").GetString()=="Finanzmonat geschlossen");
        Assert.Contains(events.EnumerateArray(),x=>x.GetProperty("type").GetString()=="Monatsbericht archiviert");
    });

    [Fact]
    public Task Dashboard_ResourceScopeAndCurrentRole_RevocationImmediate() => WithScenario(async s =>
    {
        await using var db=Database.CreateDbContext();
        var repo=new CleanCheckDashboardRepository(db,s.Clock);
        var customer=Json(await repo.DashboardAsync(s.Customer,new(),default));
        Assert.Equal(2,customer.GetProperty("totalCount").GetInt32());
        Assert.False(customer.TryGetProperty("finance",out _));
        Assert.DoesNotContain(customer.GetProperty("data").EnumerateArray(),x=>x.GetProperty("locationId").GetInt32()==s.ForeignLocation);
        Assert.Equal(404,(await repo.DashboardAsync(s.Customer,new(){CompanyId=s.OtherCompany},default)).StatusCode);
        var worker=Json(await repo.DashboardAsync(s.Employee,new(),default));
        Assert.Equal(1,worker.GetProperty("totalCount").GetInt32());
        Assert.False(worker.TryGetProperty("finance",out _));
        Assert.Equal(s.Location,worker.GetProperty("data")[0].GetProperty("locationId").GetInt32());
        var admin=Json(await repo.DashboardAsync(s.Admin,new(){CompanyId=s.Company},default));
        Assert.Equal(2,admin.GetProperty("totalCount").GetInt32());
        Assert.Equal(2,admin.GetProperty("activeEmployees").GetInt32());
        Assert.Equal(1,admin.GetProperty("activeContracts").GetInt32());
        Assert.True(admin.TryGetProperty("finance",out _));
        Assert.Equal(400,(await repo.DashboardAsync(s.Admin,new(){PageSize=51},default)).StatusCode);
        await db.CustomerLocationAccesses.Where(x=>x.LocationId==s.Location).ExecuteDeleteAsync();
        Assert.Equal(1,Json(await repo.DashboardAsync(s.Customer,new(),default)).GetProperty("totalCount").GetInt32());
        Assert.Equal(403,(await repo.DashboardAsync(new(s.Customer.UserId,AppRoles.Admin),new(),default)).StatusCode);
    });

    [Fact]
    public Task Dashboard_ConstantSqlQueriesAcrossPages() => WithScenario(async s =>
    {
        var counter=new QueryCounter();
        await using var db=Database.CreateDbContext(counter);
        var repo=new CleanCheckDashboardRepository(db,s.Clock);
        Assert.Equal(200,(await repo.DashboardAsync(s.Customer,new(){PageSize=1},default)).StatusCode);
        var small=counter.Count;
        counter.Count=0;
        Assert.Equal(200,(await repo.DashboardAsync(s.Customer,new(){PageSize=50},default)).StatusCode);
        Assert.Equal(small,counter.Count);
        Assert.InRange(small,1,7);
    });

    [Fact]
    public Task AuditHistory_ImmutableWorkflowEvents_AdminOnly_StablePagination() => WithScenario(async s =>
    {
        await using var db=Database.CreateDbContext();
        var workflow=new CleaningWorkflowRepository(db,s.Clock);
        var dashboard=new CleanCheckDashboardRepository(db,s.Clock);
        await Approved(workflow,s);
        var run=Payload<DailyCleaningDTO>(await workflow.StartAsync(s.Employee,s.Company,s.Location,default),201);
        foreach(var item in run.Items)
            Payload<DailyCleaningDTO>(await workflow.CheckAsync(s.Employee,s.Company,s.Location,run.ExecutionId!.Value,item.CheckId!.Value,new(){IsDone=true},default));
        Payload<DailyCleaningDTO>(await workflow.SignAsync(s.Employee,s.Company,s.Location,run.ExecutionId!.Value,new(){Confirmed=true},default));
        Assert.Equal(403,(await dashboard.HistoryAsync(s.Customer,s.Company,new(),default)).StatusCode);
        Assert.Equal(403,(await dashboard.HistoryAsync(s.Employee,s.Company,new(),default)).StatusCode);
        Assert.Equal(404,(await dashboard.HistoryAsync(s.Admin,s.Company,new(){LocationId=s.ForeignLocation},default)).StatusCode);
        Assert.Equal(400,(await dashboard.HistoryAsync(s.Admin,s.Company,new(){FromDate=Day.AddYears(-2),ToDate=Day},default)).StatusCode);
        var result=await dashboard.HistoryAsync(s.Admin,s.Company,new(){LocationId=s.Location,FromDate=Day,ToDate=Day},default);
        Assert.Equal(200,result.StatusCode);
        var data=Json(result);
        var types=data.GetProperty("data").EnumerateArray().Select(x=>x.GetProperty("type").GetString()).ToArray();
        Assert.Equal(5,types.Length);
        Assert.Contains("Reinigungsplan erstellt",types);
        Assert.Contains("Reinigungsplan genehmigt",types);
        Assert.Contains("Reinigung begonnen",types);
        Assert.Contains("Reinigung bestätigt",types);
        Assert.Contains("Reinigung abgeschlossen",types);
        var page1=Json(await dashboard.HistoryAsync(s.Admin,s.Company,new(){PageSize=2},default));
        var page2=Json(await dashboard.HistoryAsync(s.Admin,s.Company,new(){PageSize=2,PageNumber=2},default));
        Assert.Equal(5,page1.GetProperty("totalCount").GetInt32());
        Assert.NotEqual(page1.GetProperty("data")[0].GetRawText(),page2.GetProperty("data")[0].GetRawText());
        var other=Json(await dashboard.HistoryAsync(s.Admin,s.OtherCompany,new(),default));
        Assert.Equal(0,other.GetProperty("totalCount").GetInt32());
    });
}
