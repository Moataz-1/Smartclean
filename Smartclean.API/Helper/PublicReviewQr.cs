using QRCoder;

namespace Smartclean.API.Helper;

// Singleton: a fixed public frontend link, never sourced from a request,
// tenant, Host header, account, or user-controlled redirect.
public sealed class PublicReviewQr
{
    public string? TargetUrl { get; }
    public byte[]? Image { get; }

    public PublicReviewQr(IConfiguration configuration)
    {
        var raw = configuration["AppSettings:FrontendBaseUrl"];
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 400 ||
            !Uri.TryCreate(raw, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrWhiteSpace(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return;
        TargetUrl = uri.AbsoluteUri.TrimEnd('/') + "/bewertungen";
        // PngByteQRCode does not require platform-specific drawing APIs.
        using var data = QRCodeGenerator.GenerateQrCode(TargetUrl, QRCodeGenerator.ECCLevel.Q);
        using var renderer = new PngByteQRCode(data);
        Image = renderer.GetGraphic(10);
    }
}
