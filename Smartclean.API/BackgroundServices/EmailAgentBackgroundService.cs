using Smartclean.infrastructure.Services.EmailAgent;

namespace Smartclean.API.BackgroundServices;

public sealed class EmailAgentBackgroundService(IServiceScopeFactory scopes, IConfiguration configuration,
    ILogger<EmailAgentBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue<bool>("EmailAgent:Enabled")) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("EmailAgent:PollSeconds", 30), 15, 300)));
        do
        {
            await RunAsync(async sp =>
            {
                if (configuration.GetValue<bool>("EmailAgent:MailboxSyncEnabled"))
                    await sp.GetRequiredService<InboxSynchronizer>().SyncAsync(stoppingToken);
            }, "Postfach", stoppingToken);
            await RunAsync(async sp =>
            {
                var workflow = sp.GetRequiredService<AgentWorkflow>();
                await workflow.RecoverAsync(stoppingToken);
                await workflow.PrepareOneAsync(stoppingToken);
                await workflow.AnalyzeOneAsync(stoppingToken);
            }, "Verarbeitung", stoppingToken);
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunAsync(Func<IServiceProvider, Task> action, string operation, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await action(scope.ServiceProvider);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Content, credentials and provider error bodies must never appear in application logs.
            logger.LogWarning("E-Mail-Assistent: {Operation} fehlgeschlagen; Konfiguration und Status prüfen.", operation);
        }
    }
}
