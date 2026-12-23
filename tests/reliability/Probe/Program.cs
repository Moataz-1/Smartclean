using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Data;
using Smartclean.infrastructure.Repositories;

if (args.Length != 1 || args[0] is not ("prepare" or "verify"))
    throw new InvalidOperationException("Specify prepare or verify.");
var connection = new NpgsqlConnectionStringBuilder(
    Environment.GetEnvironmentVariable("ConnectionStrings__Smartclean"));
if (connection.Host != "127.0.0.1" || connection.Port != 5432
    || connection.Username != "smartclean_perf_test" || connection.Database != "smartclean_performance_test"
    || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
    throw new InvalidOperationException("Disposable CI database required.");

await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
    .UseNpgsql(connection.ConnectionString).Options);

if (args[0] == "prepare")
{
    if (await db.EmailJobs.AnyAsync()) throw new InvalidOperationException("Fresh email queue required.");
    var queue = new EmailQueueRepository(db);
    var abandoned = await queue.EnqueuePasswordResetAsync("abandoned-nonexistent@example.invalid");
    var claimed = await queue.ClaimNextAsync();
    if (claimed is null || claimed.Id != abandoned || claimed.Attempts != 1 || claimed.LockId is null)
        throw new InvalidOperationException("Could not simulate an abandoned claim.");
    db.ChangeTracker.Clear();
    await db.EmailJobs.Where(job => job.Id == abandoned).ExecuteUpdateAsync(setters =>
        setters.SetProperty(job => job.LockedUntilUtc, DateTime.UtcNow.AddSeconds(-1)));
    await queue.EnqueuePasswordResetAsync("pending-nonexistent@example.invalid");
    Console.WriteLine("PASS: persisted one pending job and one abandoned/expired claim before API startup.");
    return;
}

var deadline = DateTime.UtcNow.AddSeconds(45);
while (DateTime.UtcNow < deadline)
{
    var jobs = await db.EmailJobs.AsNoTracking().ToListAsync();
    if (jobs.Count == 2 && jobs.All(job => job.Status == EmailJobStatus.Skipped))
    {
        if (!jobs.Select(job => job.Attempts).Order().SequenceEqual(new[] { 1, 2 })
            || jobs.Any(job => job.LockId is not null || job.LockedUntilUtc is not null
                || job.RecipientEmail is not null || job.UserId is not null || job.ProcessedAtUtc is null))
            throw new InvalidOperationException("Unexpected attempt count or retained job payload.");
        Console.WriteLine("PASS: actual worker reclaimed expired job and completed pending job; payloads/locks cleared.");
        return;
    }
    await Task.Delay(500);
}
throw new InvalidOperationException("Worker recovery deadline exceeded.");
