using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Smartclean.Contracts.DTO.EmailAgent;
using Smartclean.Domain.Entities.EmailAgent;
using Smartclean.infrastructure.Services.EmailAgent;

namespace Smartclean.UnitTests.EmailAgent;

public sealed class AgentSecurityTests
{
    [Theory]
    [InlineData(1u, 0L)]
    [InlineData(100u, 99L)]
    [InlineData(4294967295u, 4294967294L)]
    public void InitialCheckpointSkipsExistingMessages(uint uidNext, long expected)
    {
        Assert.Equal(expected, MailboxCursorLogic.InitialCheckpoint(uidNext));
        Assert.Equal(expected, MailboxCursorLogic.WindowEnd(expected, uidNext));
    }

    [Fact]
    public void UidWindowBoundedForLargeMailboxes()
    {
        Assert.Equal(1050L, MailboxCursorLogic.WindowEnd(50, 100000));
    }

    [Fact]
    public void EncryptionUsesRandomNonceAndBindsRecordAndField()
    {
        var config = Settings();
        var crypto = new AgentProtection(config);
        var id = Guid.NewGuid();
        var one = crypto.Seal(id, "original", "vertraulicher Vertrag");
        var two = crypto.Seal(id, "original", "vertraulicher Vertrag");
        Assert.NotEqual(one, two);
        Assert.Equal("vertraulicher Vertrag", crypto.Open<string>(id, "original", one));
        Assert.ThrowsAny<CryptographicException>(() => crypto.Open<string>(Guid.NewGuid(), "original", one));
        Assert.ThrowsAny<CryptographicException>(() => crypto.Open<string>(id, "draft", one));
        one[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => crypto.Open<string>(id, "original", one));
    }

    [Fact]
    public void PrivacyReplacesKnownIdentifiersAndKeepsEvidence()
    {
        var original = new OriginalMail("Max Muster", "max@example.invalid", "Vertrag",
            "Max Muster; max@example.invalid; IBAN: DE00123456789012345678\nBitte bis 15.01.2027 antworten.", null);
        var preview = PrivacyPreview.Create(original, ["Rechnung: 450 EUR"], false);
        Assert.DoesNotContain("Max Muster", preview.Text);
        Assert.DoesNotContain("max@example.invalid", preview.Text);
        Assert.DoesNotContain("DE00123456789012345678", preview.Text);
        Assert.Contains("15.01.2027", preview.Text);
        Assert.Contains("450 EUR", preview.Text);
        Assert.False(PrivacyPreview.ContainsObviousSensitiveData(preview.Text));
        Assert.Contains("Max Muster", PrivacyPreview.Restore(preview.Text, preview));
    }

    [Fact]
    public void TruncatedInputIsExplicitlyMarkedIncomplete()
    {
        var preview = PrivacyPreview.Create(new("", "", "", new string('a', 25000), null), [], false);
        Assert.True(preview.Incomplete);
        Assert.Equal(24000, preview.Text.Length);
    }

    [Fact]
    public void ExplicitDateRequiresExactEvidence()
    {
        var valid = Example();
        var extracted = AnalysisValidation.Validate(valid, "Bitte bis 15.01.2027 antworten.");
        Assert.Equal(MailCategory.QuoteRequest, extracted.Category);
        Assert.Equal(new DateOnly(2027, 1, 15), extracted.ExplicitDueDate);
        Assert.Throws<InvalidDataException>(() => AnalysisValidation.Validate(valid, "Bitte zeitnah antworten."));
        var invented = valid with { Deadlines = [new("2027-01-16", "Bitte bis 15.01.2027 antworten.", true)] };
        Assert.Throws<InvalidDataException>(() => AnalysisValidation.Validate(invented, "Bitte bis 15.01.2027 antworten."));
        var suggested = valid with { Deadlines = [new("2027-01-16", "", false)] };
        Assert.Null(AnalysisValidation.Validate(suggested, "Bitte bis 15.01.2027 antworten.").ExplicitDueDate);
    }

    [Fact]
    public async Task CloudSendsOnlyReviewedTextAndDoesNotEnableToolsOrStorage()
    {
        var config = Settings();
        var handler = new InspectHandler();
        using var http = new HttpClient(handler);
        var provider = new CloudEmailAnalysisProvider(http, config);
        var result = await provider.AnalyzeAsync("Bitte bis 15.01.2027 antworten.", CancellationToken.None);
        Assert.Equal("Anfrage", result.Summary);
        Assert.Equal(1, handler.Calls);
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.AnalyzeAsync("max@example.invalid", CancellationToken.None));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task ProviderDisabledNeverMakesRequest()
    {
        var config = Settings();
        config["EmailAgent:CloudEnabled"] = "false";
        var handler = new InspectHandler();
        using var http = new HttpClient(handler);
        var provider = new CloudEmailAnalysisProvider(http, config);
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.AnalyzeAsync("synthetische Anfrage", CancellationToken.None));
        Assert.Equal(0, handler.Calls);
    }

    private static IConfiguration Settings() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["EmailAgent:EncryptionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        ["EmailAgent:CloudEnabled"] = "true", ["EmailAgent:CloudRegion"] = "EU",
        ["EmailAgent:ApiKey"] = "test-only", ["EmailAgent:Model"] = "gpt-6-luna"
    }).Build();

    private static MailAnalysis Example() => new("Anfrage", "Angebot", "QuoteRequest", "Normal", true,
        [new("Antwort", "Bitte bis 15.01.2027 antworten.")], [new("2027-01-15", "Bitte bis 15.01.2027 antworten.", true)], "Anfrage", "Danke.");

    private sealed class InspectHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal("https://eu.api.openai.com/v1/responses", request.RequestUri!.AbsoluteUri);
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            Assert.False(json.RootElement.GetProperty("store").GetBoolean());
            Assert.False(json.RootElement.TryGetProperty("tools", out _));
            Assert.Equal("Bitte bis 15.01.2027 antworten.", json.RootElement.GetProperty("input").GetString());
            Assert.True(json.RootElement.GetProperty("text").GetProperty("format").GetProperty("strict").GetBoolean());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { status = "completed", output = new[]
                {
                    new { type = "message", content = new[] { new { type = "output_text", text = JsonSerializer.Serialize(Example(), new JsonSerializerOptions(JsonSerializerDefaults.Web)) } } }
                }}))
            };
        }
    }
}
