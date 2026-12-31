namespace TuringSmartScreenLib;

using SkiaSharp;

using TuringSmartScreenLib.Helpers.SkiaSharp;

public sealed class SkiaSharpExtensionsTests
{
    [Fact]
    public void SubsetIsReadWithStrideOfParent()
    {
        // Arrange
        using var bitmap = CreateBitmap(8, 6, SKAlphaType.Opaque);
        using var subset = new SKBitmap();
        Assert.True(bitmap.ExtractSubset(subset, SKRectI.Create(2, 1, 4, 3)));
        using var buffer = new ScreenBufferBgr888(4, 3);

        // Act
        buffer.ReadFrom(subset);

        // Assert
        AssertPixels(buffer, 2, 1, 4, 3);
    }

    [Theory]
    [InlineData(SKAlphaType.Opaque)]
    [InlineData(SKAlphaType.Premul)]
    public void BitmapLargerThanBufferIsRejected(SKAlphaType alphaType)
    {
        // Arrange
        using var bitmap = CreateBitmap(8, 6, alphaType);
        using var buffer = new ScreenBufferBgr888(8, 5);

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.ReadFrom(bitmap));
    }

    private static SKBitmap CreateBitmap(int width, int height, SKAlphaType alphaType)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, alphaType));
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, new SKColor((byte)(x * 20), (byte)(y * 20), 0x80));
            }
        }
        return bitmap;
    }

    private static void AssertPixels(ScreenBufferBgr888 buffer, int left, int top, int width, int height)
    {
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                Assert.Equal([0x80, (byte)((top + y) * 20), (byte)((left + x) * 20)], buffer.Buffer.AsSpan(((y * width) + x) * 3, 3).ToArray());
            }
        }
    }
}
