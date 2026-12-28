using SkiaSharp;

namespace Smartclean.API.Helper;

public static class OfficePhotoSanitizer
{
    // Bounded compressed input, decoded pixels and output. Decode pixels,
    // then draw to a new canvas so original metadata and filenames are discarded.
    public static byte[]? Reencode(string input)
    {
        if (input.Length is 0 or > 1400000) return null;
        try
        {
            var bytes = Convert.FromBase64String(input);
            if (bytes.Length is < 12 or > 1000000) return null;
            bool allowed = bytes.AsSpan(0, 3).SequenceEqual(new byte[] { 255, 216, 255 }) ||
                bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
                (bytes.AsSpan(0,4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8,4).SequenceEqual("WEBP"u8));
            if (!allowed) return null;
            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data);
            if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
                return null;
            var info = codec.Info;
            if (info.Width is < 1 or > 4096 || info.Height is < 1 or > 4096 ||
                (long)info.Width * info.Height > 8000000 || codec.FrameCount > 1) return null;
            var pixelInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
            using var decoded = new SKBitmap(pixelInfo);
            if (codec.GetPixels(pixelInfo, decoded.GetPixels()) != SKCodecResult.Success) return null;
            double scale = Math.Min(1d, 1280d / Math.Max(info.Width, info.Height));
            int width = Math.Max(1, (int)Math.Round(info.Width * scale));
            int height = Math.Max(1, (int)Math.Round(info.Height * scale));
            using var cleaned = new SKBitmap(width, height);
            using (var canvas = new SKCanvas(cleaned))
            {
                canvas.Clear(SKColors.White);
                canvas.DrawBitmap(decoded, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear));
                canvas.Flush();
            }
            using var image = SKImage.FromBitmap(cleaned);
            using var output = image.Encode(SKEncodedImageFormat.Jpeg, 80);
            return output is not null && output.Size <= 1000000 ? output.ToArray() : null;
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
