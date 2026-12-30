using Microsoft.Extensions.Configuration;
using Smartclean.Contracts.DTO;
using Smartclean.infrastructure.Services;

namespace Smartclean.IntegrationTests.EmailQueue;

public sealed class EmailServiceConfigurationTests
{
    [Fact]
    public async Task SendEmail_ReportsMissingSmtpSettingsBeforeAnyConnection()
    {
        var service = new EmailService(
            new ConfigurationBuilder().Build());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendEmail(new EmailDTO(
                "recipient@example.invalid",
                "sender@example.invalid",
                "Subject",
                "Body"), TestContext.Current.CancellationToken));

        Assert.Contains("EmailSettings:smtp", exception.Message);
    }

    [Fact]
    public async Task SendEmail_RejectsInvalidPortBeforeAnyConnection()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["EmailSettings:smtp"] = "127.0.0.1",
                ["EmailSettings:From"] = "sender@example.invalid",
                ["EmailSettings:userName"] = "test-user",
                ["EmailSettings:Password"] = "test-password",
                ["EmailSettings:Port"] = "70000"
            })
            .Build();
        var service = new EmailService(configuration);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendEmail(new EmailDTO(
                "recipient@example.invalid",
                "sender@example.invalid",
                "Subject",
                "Body"), TestContext.Current.CancellationToken));

        Assert.Equal("Invalid SMTP port.", exception.Message);
    }
}
