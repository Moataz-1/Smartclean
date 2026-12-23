using Smartclean.Contracts.Sharing;

namespace Smartclean.UnitTests;

public class EmailTemplateSecurityTests
{
    [Fact]
    public void InvitationEmail_EncodesUserNameAndLink()
    {
        var body = InvitationEmailBody.Create(
            "<b>Test User</b>",
            "https://localhost:4200/accept-invitation#userId=123&token=test");

        Assert.Contains("&lt;b&gt;Test User&lt;/b&gt;", body);
        Assert.DoesNotContain("<b>Test User</b>", body);
        Assert.Contains("userId=123&amp;token=test", body);
    }

    [Fact]
    public void PasswordResetEmail_EncodesLink()
    {
        var body = PasswordResetEmailBody.Create(
            "https://localhost:4200/reset#email=test&token=123");

        Assert.Contains("email=test&amp;token=123", body);
    }

    [Fact]
    public void ConfirmationEmail_EncodesMessageAndLink()
    {
        var body = EmailStringBody.send(
            "test@example.invalid",
            "test-token",
            "https://localhost:4200/activ",
            "<b>Test Message</b>");

        Assert.Contains("&lt;b&gt;Test Message&lt;/b&gt;", body);
        Assert.DoesNotContain("<b>Test Message</b>", body);
        Assert.Contains("&amp;token=test-token", body);
    }

    [Theory]
    [InlineData("http://localhost:4200/reset")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/reset")]
    [InlineData("https://user:password@localhost:4200/reset")]
    [InlineData("https://localhost:4200/\nreset")]
    public void EmailTemplates_RejectInvalidLinks(string url)
    {
        Assert.Throws<ArgumentException>(() =>
            InvitationEmailBody.Create("Test User", url));

        Assert.Throws<ArgumentException>(() =>
            PasswordResetEmailBody.Create(url));

        Assert.Throws<ArgumentException>(() =>
            EmailStringBody.send(
                "test@example.invalid",
                "test-token",
                url,
                "Test Message"));
    }
}