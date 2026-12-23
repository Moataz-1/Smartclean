using MimeKit;
using Smartclean.infrastructure.Services;

namespace Smartclean.UnitTests;

public class IncomingEmailTextConverterTests
{
    [Fact]
    public void PlainText_IsPreserved()
    {
        var message = new MimeMessage
        {
            Body = new TextPart("plain")
            {
                Text = "Müller & Söhne"
            }
        };

        var result = IncomingEmailTextConverter.GetPlainText(message);

        Assert.Equal("Müller & Söhne", result);
    }

    [Fact]
    public void HtmlContent_IsConvertedToText()
    {
        var message = new MimeMessage
        {
            Body = new TextPart("html")
            {
                Text = "<p>Hallo <strong>SmartClean</strong></p>"
            }
        };

        var result = IncomingEmailTextConverter.GetPlainText(message);

        Assert.Contains("Hallo", result);
        Assert.Contains("SmartClean", result);
        Assert.DoesNotContain("<strong>", result);
        Assert.DoesNotContain("<p>", result);
    }

    [Fact]
    public void PlainText_IsPreferredOverHtml()
    {
        var message = new MimeMessage
        {
            Body = new Multipart("alternative")
            {
                new TextPart("plain")
                {
                    Text = "Original text"
                },
                new TextPart("html")
                {
                    Text = "<p>HTML content</p>"
                }
            }
        };

        var result = IncomingEmailTextConverter.GetPlainText(message);

        Assert.Equal("Original text", result);
    }

    [Fact]
    public void MissingContent_ReturnsEmptyString()
    {
        var message = new MimeMessage();

        var result = IncomingEmailTextConverter.GetPlainText(message);

        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void LongHtmlContent_IsNotLimitedToPreviewLength()
    {
        var message = new MimeMessage
        {
            Body = new TextPart("html")
            {
                Text = $"<p>{new string('A', 1500)} End marker</p>"
            }
        };

        var result = IncomingEmailTextConverter.GetPlainText(message);

        Assert.True(result.Length > 1024);
        Assert.Contains("End marker", result);
    }
}