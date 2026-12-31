using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Smartclean.Contracts.DTO.EmailAgent;
using Smartclean.infrastructure.Services.EmailAgent;

namespace Smartclean.UnitTests.EmailAgent;

public sealed class GeminiProviderTests
{
    private const string ReviewedText = "Bitte bis 15.01.2027 antworten.";
    private const string MockKey = "synthetic-gemini-key";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task SendsOnlyReviewedTextThroughStableStatelessGeminiApi()
    {
        var handler = new StubHandler(Complete(ValidOutput()), assertRequest: true);
        using var http = new HttpClient(handler);
        var provider = new CloudEmailAnalysisProvider(http, Settings(), new TestEnvironment());
        var result = await provider.AnalyzeAsync(ReviewedText, TestContext.Current.CancellationToken);
        Assert.Equal("Anfrage", result.Summary);
        Assert.True(result.ReplyRequired);
        Assert.Equal(new DateOnly(2027, 1, 15), AnalysisValidation.Validate(result, ReviewedText).ExplicitDueDate);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData("CloudEnabled", "false")]
    [InlineData("GeminiSyntheticDataOnly", "false")]
    [InlineData("GeminiSyntheticDataOnly", null)]
    [InlineData("MailboxSyncEnabled", "true")]
    [InlineData("SendingEnabled", "true")]
    [InlineData("CloudRegion", "EU")]
    [InlineData("GeminiModel", "unapproved-model")]
    [InlineData("GeminiApiKey", null)]
    [InlineData("Provider", "Unsupported")]
    public async Task UnsafeOrMissingConfigurationNeverCallsProvider(string option, string? value)
    {
        var config = Settings();
        config[$"EmailAgent:{option}"] = value;
        var handler = new StubHandler(Complete(ValidOutput()));
        using var http = new HttpClient(handler);
        var provider = new CloudEmailAnalysisProvider(http, config, new TestEnvironment());
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.AnalyzeAsync(ReviewedText, TestContext.Current.CancellationToken));
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData(null)]
    public async Task GeminiRequiresActualDevelopmentEnvironment(string? name)
    {
        var handler = new StubHandler(Complete(ValidOutput()));
        using var http = new HttpClient(handler);
        var provider = new CloudEmailAnalysisProvider(http, Settings(), name is null ? null : new TestEnvironment { EnvironmentName = name });
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.AnalyzeAsync(ReviewedText, TestContext.Current.CancellationToken));
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("private@example.invalid")]
    public async Task InvalidOrSensitiveReviewedTextNeverLeavesApplication(string input)
    {
        var handler = new StubHandler(Complete(ValidOutput()));
        using var http = new HttpClient(handler);
        var provider = new CloudEmailAnalysisProvider(http, Settings(), new TestEnvironment());
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.AnalyzeAsync(input, TestContext.Current.CancellationToken));
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Redirect)]
    public async Task ProviderErrorsAreSanitizedAndNeverRetriedOrRoutedElsewhere(HttpStatusCode status)
    {
        var handler = new StubHandler("private-provider-error-body", status);
        using var http = new HttpClient(handler);
        var provider = new CloudEmailAnalysisProvider(http, Settings(), new TestEnvironment());
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => provider.AnalyzeAsync(ReviewedText, TestContext.Current.CancellationToken));
        Assert.Equal("AI provider returned an error.", ex.Message);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData("incomplete")]
    [InlineData("tool")]
    [InlineData("multiple")]
    [InlineData("unsupported-output")]
    [InlineData("invented-evidence")]
    [InlineData("oversized")]
    public async Task RejectsUnsafeOrInvalidResponse(string scenario)
    {
        var output = ValidOutput();
        var body = scenario switch
        {
            "incomplete" => Complete(output, status: "incomplete"),
            "tool" => Complete(output, extraStep: new { type = "function_call" }),
            "multiple" => Complete(output, extraStep: new { type = "model_output", content = new[] { new { type = "text", text = output } } }),
            "unsupported-output" => Complete(output, partType: "image"),
            "invented-evidence" => Complete(output.Replace("15.01.2027", "16.01.2027", StringComparison.Ordinal)),
            "oversized" => new string('a', 262145),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };
        var handler = new StubHandler(body);
        using var http = new HttpClient(handler);
        var provider = new CloudEmailAnalysisProvider(http, Settings(), new TestEnvironment());
        await Assert.ThrowsAsync<InvalidDataException>(() => provider.AnalyzeAsync(ReviewedText, TestContext.Current.CancellationToken));
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not-json")]
    public async Task RejectsIncompleteOrMalformedStructuredJson(string modelOutput)
    {
        var handler = new StubHandler(Complete(modelOutput));
        using var http = new HttpClient(handler);
        var provider = new CloudEmailAnalysisProvider(http, Settings(), new TestEnvironment());
        await Assert.ThrowsAsync<JsonException>(() => provider.AnalyzeAsync(ReviewedText, TestContext.Current.CancellationToken));
        Assert.Equal(1, handler.Calls);
    }

    private static IConfiguration Settings() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["EmailAgent:Provider"] = "Gemini", ["EmailAgent:CloudEnabled"] = "true",
        ["EmailAgent:GeminiSyntheticDataOnly"] = "true", ["EmailAgent:CloudRegion"] = "Global",
        ["EmailAgent:GeminiApiKey"] = MockKey, ["EmailAgent:GeminiModel"] = CloudEmailAnalysisProvider.DevelopmentGeminiModel,
        ["EmailAgent:MailboxSyncEnabled"] = "false", ["EmailAgent:SendingEnabled"] = "false",
        ["EmailAgent:ApiKey"] = "unused-openai-test-key", ["EmailAgent:Model"] = "unused-model"
    }).Build();

    private static string ValidOutput() => JsonSerializer.Serialize(new MailAnalysis("Anfrage", "Angebot", "QuoteRequest", "Normal", true,
        [new("Antwort", ReviewedText)], [new("2027-01-15", ReviewedText, true)], "Anfrage", "Danke."), JsonOptions);

    private static string Complete(string output, string status = "completed", object? extraStep = null, string partType = "text")
    {
        var steps = new List<object> { new { type = "thought" } };
        if (extraStep is not null) steps.Add(extraStep);
        steps.Add(new { type = "model_output", content = new[] { new { type = partType, text = output } } });
        return JsonSerializer.Serialize(new { status, steps });
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Smartclean.UnitTests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class StubHandler(string responseBody, HttpStatusCode status = HttpStatusCode.OK, bool assertRequest = false) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            if (assertRequest)
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("https://generativelanguage.googleapis.com/v1/interactions", request.RequestUri!.AbsoluteUri);
                Assert.Equal(MockKey, Assert.Single(request.Headers.GetValues("x-goog-api-key")));
                Assert.Null(request.Headers.Authorization);
                using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                var root = json.RootElement;
                Assert.Equal(CloudEmailAnalysisProvider.DevelopmentGeminiModel, root.GetProperty("model").GetString());
                Assert.Equal(ReviewedText, root.GetProperty("input").GetString());
                Assert.False(root.GetProperty("store").GetBoolean());
                Assert.False(root.GetProperty("background").GetBoolean());
                Assert.False(root.GetProperty("stream").GetBoolean());
                Assert.Equal("off", root.GetProperty("cache_control").GetString());
                foreach (var forbidden in new[] { "tools", "agent", "previous_interaction_id" })
                    Assert.False(root.TryGetProperty(forbidden, out _));
                var generation = root.GetProperty("generation_config");
                Assert.Equal("none", generation.GetProperty("tool_choice").GetString());
                Assert.Equal(2500, generation.GetProperty("max_output_tokens").GetInt32());
                var format = root.GetProperty("response_format");
                Assert.Equal("application/json", format.GetProperty("mime_type").GetString());
                Assert.False(format.GetProperty("schema").GetProperty("additionalProperties").GetBoolean());
                Assert.DoesNotContain(MockKey, root.GetRawText());
            }
            return new HttpResponseMessage(status) { Content = new StringContent(responseBody) };
        }
    }
}
