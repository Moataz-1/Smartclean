using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;
using Smartclean.Contracts.DTO;
using Smartclean.infrastructure.Services;
using Smartclean.IntegrationTests.Fixtures;
using Xunit;

namespace Smartclean.IntegrationTests.Smtp;

public sealed class EmailServiceSmtpIntegrationTests : IAsyncLifetime
{
    private readonly LocalSmtpServerFixture server = new();

    public ValueTask InitializeAsync() => server.InitializeAsync();

    public ValueTask DisposeAsync() => server.DisposeAsync();

    [Fact]
    public async Task SendEmail_UsesTlsAuthenticationAndReceivesSmtpAcceptance()
    {
        server.Reset();
        var service = CreateEmailService();

        await SendEmailWithDiagnosticsAsync(service, TestContext.Current.CancellationToken);

        var exchange = Assert.Single(server.Exchanges);
        Assert.True(exchange.Tls);
        Assert.True(exchange.Authenticated);
        Assert.True(exchange.Accepted);
        Assert.Contains("Subject: Integration test", exchange.Message);
        Assert.Equal(1, server.AuthenticationAttempts);
    }

    [Theory]
    [InlineData(450)]
    [InlineData(550)]
    public async Task SendEmail_PropagatesTemporaryAndPermanentSmtpResponses(
        int statusCode)
    {
        server.Reset();
        server.EnqueueScenario(new LocalSmtpScenario(DataResponseCode: statusCode));

        var exception = await Assert.ThrowsAsync<SmtpCommandException>(
            () => SendEmailWithDiagnosticsAsync(CreateEmailService(), TestContext.Current.CancellationToken));

        Assert.Equal((SmtpStatusCode)statusCode, exception.StatusCode);
        var exchange = Assert.Single(server.Exchanges);
        Assert.False(exchange.Accepted);
        Assert.Equal(statusCode, exchange.ResponseCode);
    }

    [Fact]
    public async Task SendEmail_ReportsSmtpAuthenticationFailure()
    {
        server.Reset();
        server.EnqueueScenario(new LocalSmtpScenario(RejectAuthentication: true));

        var exception = await Record.ExceptionAsync(
            () => SendEmailWithDiagnosticsAsync(CreateEmailService(), TestContext.Current.CancellationToken));

        Assert.NotNull(exception);
        Assert.IsAssignableFrom<MailKit.Security.AuthenticationException>(exception);
        var mechanisms = server.AuthenticationMechanisms;
        Assert.NotEmpty(mechanisms);
        Assert.Equal(server.AuthenticationAttempts, mechanisms.Count);
        Assert.All(mechanisms, mechanism =>
            Assert.Contains(mechanism, new[] { "PLAIN", "LOGIN" }));
        Assert.Empty(server.Exchanges);
    }

    [Fact]
    public async Task SendEmail_PropagatesNetworkDisconnectBeforeGreeting()
    {
        server.Reset();
        server.EnqueueScenario(new LocalSmtpScenario(
            DisconnectBeforeGreeting: true));

        var exception = await Record.ExceptionAsync(
            () => SendEmailWithDiagnosticsAsync(CreateEmailService(), TestContext.Current.CancellationToken));

        Assert.NotNull(exception);
        Assert.True(
            exception is IOException or SmtpProtocolException,
            $"Expected an SMTP/network failure, got {exception.GetType().Name}.");
        Assert.Empty(server.Exchanges);
    }

    [Fact]
    public async Task SendEmail_CancellationBeforeAcceptanceIsNotSwallowed()
    {
        server.Reset();
        server.EnqueueScenario(new LocalSmtpScenario(HoldBeforeGreeting: true));
        using var cancellation = new CancellationTokenSource(
            TimeSpan.FromMilliseconds(250));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SendEmailWithDiagnosticsAsync(CreateEmailService(), cancellation.Token));
    }

    [Fact]
    public async Task SendEmail_TimeoutWhenSmtpStopsRespondingIsReported()
    {
        server.Reset();
        server.EnqueueScenario(new LocalSmtpScenario(
            FinalResponseDelay: TimeSpan.FromSeconds(16)));

        var exception = await Record.ExceptionAsync(
            () => SendEmailWithDiagnosticsAsync(CreateEmailService(), TestContext.Current.CancellationToken));

        Assert.NotNull(exception);
        Assert.True(
            exception is IOException or SmtpProtocolException or OperationCanceledException,
            $"Expected an SMTP timeout, got {exception.GetType().Name}.");
    }

    [Fact]
    public async Task SendEmail_DisconnectFailureAfterAcceptanceDoesNotFailTheSend()
    {
        server.Reset();
        server.EnqueueScenario(new LocalSmtpScenario(
            DisconnectAfterAcceptance: true));

        await SendEmailWithDiagnosticsAsync(CreateEmailService(), TestContext.Current.CancellationToken);

        var exchange = Assert.Single(server.Exchanges);
        Assert.True(exchange.Accepted);
        Assert.True(exchange.Tls);
        Assert.True(exchange.Authenticated);
    }

    private EmailService CreateEmailService()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(server.CreateEmailSettings())
            .Build();
        return new EmailService(configuration);
    }

    private async Task SendEmailWithDiagnosticsAsync(
        EmailService service,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await service.SendEmail(CreateEmail(), cancellationToken);
        }
        catch (SslHandshakeException exception)
        {
            var diagnostics = server.ServerDiagnostics.Count == 0
                ? "No server-side TLS exception was recorded."
                : string.Join(" | ", server.ServerDiagnostics);
            throw new Xunit.Sdk.XunitException(
                $"MailKit TLS handshake failed ({exception.GetType().Name}, HResult=0x{exception.HResult:X8}). Local SMTP diagnostics: {diagnostics}");
        }
    }

    private static EmailDTO CreateEmail() => new(
        "recipient@example.invalid",
        "sender@example.invalid",
        "Integration test",
        "Controlled local SMTP integration test.");
}
