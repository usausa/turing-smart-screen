namespace TuringSmartScreenLib.Tool;

using Microsoft.Extensions.DependencyInjection;

using SkiaSharp;

using Smart.CommandLine.Hosting;

using TuringSmartScreenTool;

public sealed class CommandTests : IDisposable
{
    private readonly FakeScreen screen = new();

    private readonly string imageFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");

    private readonly StringWriter error = new();

    public CommandTests()
    {
        using var bitmap = new SKBitmap(20, 10);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(imageFile, data.ToArray());
    }

    public void Dispose()
    {
        screen.Dispose();
        error.Dispose();
        File.Delete(imageFile);
    }

    [Theory]
    [InlineData("l", ScreenOrientation.Landscape, "Display=0,0,480,320")]
    [InlineData("landscape", ScreenOrientation.Landscape, "Display=0,0,480,320")]
    [InlineData("p", ScreenOrientation.Portrait, "Display=0,0,320,480")]
    [InlineData("portrait", ScreenOrientation.Portrait, "Display=0,0,320,480")]
    [InlineData("rl", ScreenOrientation.ReverseLandscape, "Display=0,0,480,320")]
    [InlineData("rp", ScreenOrientation.ReversePortrait, "Display=0,0,320,480")]
    public async Task OrientationIsSetBeforeDrawing(string value, ScreenOrientation orientation, string expected)
    {
        // Act
        var exitCode = await RunAsync("fill", "-o", value);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal([$"Orientation={orientation}", expected], screen.Calls);
    }

    [Theory]
    [InlineData("image")]
    [InlineData("fill")]
    [InlineData("text")]
    public async Task DisplayFailureIsError(string command)
    {
        // Arrange
        screen.Result = false;

        // Act
        var exitCode = await RunAsync(command);

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Equal($"Display failed.{Environment.NewLine}", error.ToString());
        Assert.StartsWith("Display=", screen.Calls[^1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("gy")]
    [InlineData("jÅ")]
    [InlineData("TEST")]
    public async Task TextIsDrawnWithoutClipping(string text)
    {
        // Arrange
        using var font = new SKFont();
        font.Size = 96;
        using var paint = new SKPaint();
        paint.IsAntialias = true;
        paint.Color = SKColors.White;
        using var bitmap = new SKBitmap(600, 300);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        canvas.DrawText(text, 100, 150, SKTextAlign.Left, font, paint);
        canvas.Flush();
        var expected = 0L;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                expected += bitmap.GetPixel(x, y).Red;
            }
        }

        // Act
        var exitCode = await RunAsync("text", "-t", text, "-s", "96");

        // Assert
        Assert.Equal(0, exitCode);
        var actual = 0L;
        var buffer = screen.Displayed!;
        for (var i = 0; i < buffer.Width * buffer.Height; i++)
        {
            actual += buffer.Buffer[i * 3];
        }
        Assert.InRange(actual, expected * 0.99, expected * 1.01);
    }

    private async Task<int> RunAsync(string command, params string[] options)
    {
        string[] args = command switch
        {
            "image" => ["image", "-r", "a", "-p", "COM1", "-f", imageFile, "-x", "1", "-y", "2", .. options],
            "text" when !options.Contains("-t") => ["text", "-r", "a", "-p", "COM1", "-t", "TEST", .. options],
            _ => [command, "-r", "a", "-p", "COM1", .. options]
        };
        var builder = CommandHost.CreateBuilder(args);
        builder.Services.AddSingleton<IScreenResolver>(screen);
        builder.ConfigureCommands(static commands =>
        {
            commands.AddGlobalFilter<ExceptionFilter>();
            commands.AddCommands();
        });
        var host = builder.Build();
        await using (host.ConfigureAwait(false))
        {
            var originalError = Console.Error;
            Console.SetError(error);
            try
            {
                return await host.RunAsync().ConfigureAwait(false);
            }
            finally
            {
                Console.SetError(originalError);
            }
        }
    }
}
