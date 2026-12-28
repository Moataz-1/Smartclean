using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Formats.Png;
using Smartclean.API.Helper;
using Smartclean.Application.Services.CleanCheck;

namespace Smartclean.UnitTests;

public sealed class QualityManagementTests
{
    [Fact]
    public void Sla_MorningWithinDay()
    {
        var due = new ComplaintSla().DueAt(new(2027,1,4,8,0,0,DateTimeKind.Utc)); // 09:00 CET
        Assert.Equal(new DateTime(2027,1,4,14,0,0,DateTimeKind.Utc), due);
    }

    [Fact]
    public void Sla_FridayEveningRollsOverWeekend()
    {
        var due = new ComplaintSla().DueAt(new(2027,1,8,15,0,0,DateTimeKind.Utc)); // 16:00 CET
        Assert.Equal(new DateTime(2027,1,11,11,0,0,DateTimeKind.Utc), due);
    }

    [Fact]
    public void Sla_DstAndExactDeadline()
    {
        var due = new ComplaintSla().DueAt(new(2027,3,26,18,0,0,DateTimeKind.Utc)); // after work Friday
        Assert.Equal(new DateTime(2027,3,29,12,0,0,DateTimeKind.Utc), due); // 14:00 CEST
        Assert.False(ComplaintSla.Late(due,due,due.AddDays(1)));
        Assert.True(ComplaintSla.Late(due,null,due.AddTicks(1)));
    }

    [Fact]
    public void PhotoReencode_ValidPngOnlyStoresNewJpeg()
    {
        using var img = new Image<Rgba32>(10,10);
        using var buffer = new MemoryStream();
        img.Save(buffer,new PngEncoder());
        var jpeg = OfficePhotoSanitizer.Reencode(Convert.ToBase64String(buffer.ToArray()));
        Assert.NotNull(jpeg);
        Assert.Equal(255,jpeg[0]);
        Assert.Equal(216,jpeg[1]);
        using var decoded = Image.Load(jpeg);
        Assert.Equal(10,decoded.Width);
        Assert.Equal(10,decoded.Height);
    }

    [Fact]
    public void PhotoReencode_RejectsFakeAndOversizedData()
    {
        Assert.Null(OfficePhotoSanitizer.Reencode("invalid@"));
        Assert.Null(OfficePhotoSanitizer.Reencode(Convert.ToBase64String(new byte[20])));
        Assert.Null(OfficePhotoSanitizer.Reencode(new string('A',1400001)));
        Assert.Null(OfficePhotoSanitizer.Reencode(Convert.ToBase64String(new byte[] {137,80,78,71,13,10,26,10,0,0,0,0})));
    }
}
