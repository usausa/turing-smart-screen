namespace TuringSmartScreenLib;

using System.Drawing;
using System.Runtime.Versioning;

using TuringSmartScreenLib.Helpers.GdiPlus;

[SupportedOSPlatform("windows")]
public sealed class GdiPlusExtensionsTests
{
    [Fact]
    public void BitmapLargerThanBufferIsRejected()
    {
        // Arrange
        Assert.SkipUnless(OperatingSystem.IsWindows(), "GDI+ is supported on Windows only.");
        using var bitmap = CreateBitmap(8, 6);
        using var buffer = new ScreenBufferBgr888(8, 5);

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.ReadFrom(bitmap));
    }

    private static Bitmap CreateBitmap(int width, int height)
    {
        var bitmap = new Bitmap(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, Color.FromArgb(x * 20, y * 20, 0x80));
            }
        }
        return bitmap;
    }
}
