using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Smartclean.infrastructure.Services.EmailAgent;

if (args is not ["--live-synthetic"])
{
    Console.WriteLine("Kein API-Aufruf. Start nur mit --live-synthetic und einem kostenlosen Testprojekt ohne Abrechnung.");
    return 0;
}

var key = Environment.GetEnvironmentVariable("EmailAgent__GeminiApiKey");
if (string.IsNullOrWhiteSpace(key))
{
    Console.Error.WriteLine("Gemini-Testschlüssel fehlt.");
    return 1;
}

// No mailbox, database, SMTP, attachment, or arbitrary user input.
var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["EmailAgent:Provider"] = "Gemini",
    ["EmailAgent:CloudEnabled"] = "true",
    ["EmailAgent:CloudRegion"] = "Global",
    ["EmailAgent:GeminiSyntheticDataOnly"] = "true",
    ["EmailAgent:GeminiApiKey"] = key,
    ["EmailAgent:GeminiModel"] = CloudEmailAnalysisProvider.DevelopmentGeminiModel,
    ["EmailAgent:MailboxSyncEnabled"] = "false",
    ["EmailAgent:SendingEnabled"] = "false"
}).Build();

using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(65));
var provider = new CloudEmailAnalysisProvider(client, config, new ProbeEnvironment());
const string sample = "Bitte bis 15.01.2027 ein unverbindliches Angebot für die Büroreinigung erstellen.";
try
{
    var analysis = await provider.AnalyzeAsync(sample, cancellation.Token);
    var validated = AnalysisValidation.Validate(analysis, sample);
    if (!analysis.ReplyRequired || validated.ExplicitDueDate != new DateOnly(2027, 1, 15) ||
        string.IsNullOrWhiteSpace(analysis.DraftText))
    {
        Console.Error.WriteLine("Antwort formal gültig, aber fachlicher Test nicht bestanden.");
        return 2;
    }
    Console.WriteLine("PASS: Gemini analysierte die synthetische Anfrage, erkannte die Frist und erstellte einen Entwurf.");
    return 0;
}
catch (Exception)
{
    // Do not print provider payloads, exception details, credentials or model output.
    Console.Error.WriteLine("Gemini-Test fehlgeschlagen (Schlüssel, Kontingent, Modell, Netzwerk oder Antwortformat prüfen).");
    return 1;
}

sealed class ProbeEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Development;
    public string ApplicationName { get; set; } = "Smartclean.GeminiProbe";
    public string ContentRootPath { get; set; } = ".";
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
