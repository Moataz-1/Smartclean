using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Smartclean.Application.Interfaces.EmailAgent;
using Smartclean.Contracts.DTO.EmailAgent;
using Smartclean.Domain.Entities.EmailAgent;
using Smartclean.IntegrationTests.Fixtures;
using Smartclean.infrastructure.Data;
using Smartclean.infrastructure.Services.EmailAgent;
using System.Security.Cryptography;

namespace Smartclean.IntegrationTests.EmailAgent;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class AgentWorkflowTests(PostgreSqlDatabaseFixture database)
{
    [Fact]
    public async Task WorkflowRequiresReviewThenExplicitSendAndPreventsDuplicates()
    {
        var config = Settings();
        var protection = new AgentProtection(config);
        var provider = new FakeProvider();
        var mailer = new RecordingEmailService();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = cts.Token;
        var id = Guid.NewGuid();
        string mailbox = Guid.NewGuid().ToString("N");
        await using var db = database.CreateDbContext();
        db.MailboxCheckpoints.Add(new MailboxCheckpoint { Id = mailbox, UidValidity = 1, LastUid = 2, InitializedAtUtc = DateTime.UtcNow });
        db.AgentMessages.Add(new AgentMessage { Id = id, MailboxId = mailbox, UidValidity = 1, Uid = 2,
            Stage = AgentStage.Received, UpdatedAtUtc = DateTime.UtcNow, ReceivedAtUtc = DateTime.UtcNow,
            Original = protection.Seal(id, "original", new OriginalMail("Test Person", "sender@example.invalid", "Anfrage",
                "Bitte bis 15.01.2027 antworten.", "fixture@example.invalid")),
            Header = protection.Seal(id, "header", new MailHeader("Anfrage", "sender@example.invalid")) });
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var day = DateOnly.FromDateTime(DateTime.UtcNow);
        await db.AgentDailyQuotas.Where(x => x.Day == day).ExecuteDeleteAsync(ct);
        var workflow = new AgentWorkflow(db, protection, new FakeExtractor(), provider, mailer, config, TimeProvider.System);
        try
        {
            await workflow.PrepareOneAsync(ct);
            var review = await workflow.GetAsync(id, ct);
            Assert.NotNull(review);
            Assert.Equal(AgentStage.ReviewRequired, review.Item.Stage);
            Assert.Equal("Anfrage", review.Item.Subject);
            await workflow.AnalyzeOneAsync(ct);
            Assert.Equal(0, provider.Calls);
            Assert.False(await workflow.ApproveAsync(id, new(review.Item.Revision, "sender@example.invalid", true), "admin", ct));
            Assert.False(await workflow.ApproveAsync(id, new(review.Item.Revision, review.ReviewText!, false), "admin", ct));
            Assert.True(await workflow.ApproveAsync(id, new(review.Item.Revision, review.ReviewText!, true), "admin", ct));
            Assert.False(await workflow.ApproveAsync(id, new(review.Item.Revision, review.ReviewText!, true), "admin", ct));
            await workflow.AnalyzeOneAsync(ct);
            await workflow.AnalyzeOneAsync(ct);
            Assert.Equal(1, provider.Calls);
            var analyzed = await workflow.GetAsync(id, ct);
            Assert.NotNull(analyzed);
            Assert.Equal(AgentStage.Analyzed, analyzed.Item.Stage);
            Assert.Equal(new DateOnly(2027, 1, 15), analyzed.Item.ExplicitDueDate);
            Assert.Empty(mailer.Messages);
            Assert.True(await workflow.EditDraftAsync(id, new(analyzed.Item.Revision, "Antwort", "Geprüfte Antwort"), ct));
            Assert.False(await workflow.SendAsync(id, new(analyzed.Item.Revision, "sender@example.invalid", true), "admin", ct));
            var edited = await workflow.GetAsync(id, ct);
            Assert.NotNull(edited);
            Assert.False(await workflow.SendAsync(id, new(edited.Item.Revision, "other@example.invalid", true), "admin", ct));
            Assert.False(await workflow.SendAsync(id, new(edited.Item.Revision, "sender@example.invalid", false), "admin", ct));
            await using var db2 = database.CreateDbContext();
            var other = new AgentWorkflow(db2, protection, new FakeExtractor(), provider, mailer, config, TimeProvider.System);
            var request = new SendMailInput(edited.Item.Revision, "sender@example.invalid", true);
            var results = await Task.WhenAll(workflow.SendAsync(id, request, "admin", ct), other.SendAsync(id, request, "admin", ct));
            Assert.Single(results, x => x);
            var sent = Assert.Single(mailer.Messages);
            Assert.True(sent.IsPlainText);
            Assert.Equal("Geprüfte Antwort", sent.Content);
            Assert.Equal("fixture@example.invalid", sent.InReplyTo);
            var final = await workflow.GetAsync(id, ct);
            Assert.NotNull(final);
            Assert.Equal(AgentStage.Sent, final.Item.Stage);
            Assert.Equal(1, await workflow.DeleteAsync(id, final.Item.Revision, ct));
            Assert.Null(await workflow.GetAsync(id, ct));
        }
        finally
        {
            await db.AgentMessages.Where(x => x.MailboxId == mailbox).ExecuteDeleteAsync(CancellationToken.None);
            await db.MailboxCheckpoints.Where(x => x.Id == mailbox).ExecuteDeleteAsync(CancellationToken.None);
            await db.AgentDailyQuotas.Where(x => x.Day == day).ExecuteDeleteAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task MigrationMatchesCurrentModel()
    {
        await using var db = database.CreateDbContext();
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private static IConfiguration Settings() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["EmailAgent:EncryptionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        ["EmailAgent:CloudEnabled"] = "true", ["EmailAgent:SendingEnabled"] = "true",
        ["Gmail:Email"] = "mail@example.invalid", ["EmailSettings:From"] = "mail@example.invalid"
    }).Build();

    private sealed class FakeExtractor : ILocalPdfExtractor
    {
        public Task<string> ExtractAsync(byte[] pdf, CancellationToken cancellationToken) => Task.FromResult("Rechnung");
    }

    private sealed class FakeProvider : IEmailAnalysisProvider
    {
        public int Calls { get; private set; }
        public Task<MailAnalysis> AnalyzeAsync(string reviewedText, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new MailAnalysis("Anfrage", "Angebot", "QuoteRequest", "Normal", true,
                [new("Antwort", "Bitte bis 15.01.2027 antworten.")],
                [new("2027-01-15", "Bitte bis 15.01.2027 antworten.", true)], "Antwort", "Danke."));
        }
    }
}
