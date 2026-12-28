using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;

namespace Smartclean.API.Helper;

public static class OfficePhotoSanitizer
{
    // The compressed input, decoded pixels and re-encoded output are bounded.
    // No original filename, encoded metadata or original upload is stored.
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
            var options = new DecoderOptions { SkipMetadata = true, MaxFrames = 1 };
            using var source = new MemoryStream(bytes, writable: false);
            var info = Image.Identify(options, source);
            if (info.Width is < 1 or > 4096 || info.Height is < 1 or > 4096 ||
                (long)info.Width * info.Height > 8000000) return null;
            source.Position = 0;
            using var image = Image.Load(options, source);
            if (image.Width > 1280 || image.Height > 1280)
                image.Mutate(x => x.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(1280,1280) }));
            using var output = new MemoryStream();
            image.Save(output, new JpegEncoder { Quality = 80, SkipMetadata = true });
            return output.Length <= 1000000 ? output.ToArray() : null;
        }
        catch (Exception ex) when (ex is FormatException or UnknownImageFormatException or InvalidImageContentException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }
}
