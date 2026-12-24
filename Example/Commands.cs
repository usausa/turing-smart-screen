#pragma warning disable CA1303
namespace Example;

using System.Threading;

using HidSharp;

using LibUsbDotNet.LibUsb;
using LibUsbDotNet.Main;

using SkiaSharp;

using Smart.CommandLine.Hosting;

using TuringSmartScreenLib;
using TuringSmartScreenLib.Helpers.SkiaSharp;

public static class CommandBuilderExtensions
{
    public static void AddCommands(this ICommandBuilder commands)
    {
        commands.AddCommand<Tss35Command>();
        commands.AddCommand<Tss5Command>();
        commands.AddCommand<Tss8UsbCommand>(sub =>
        {
            sub.AddSubCommand<Tss8UsbCapacityCommand>();
            sub.AddSubCommand<Tss8UsbUploadCommand>();
            sub.AddSubCommand<Tss8UsbDeleteCommand>();
            sub.AddSubCommand<Tss8UsbPlayCommand>();
            sub.AddSubCommand<Tss8UsbStopCommand>();
            sub.AddSubCommand<Tss8UsbStreamCommand>();
        });
        commands.AddCommand<TrofeoCommand>();
        commands.AddCommand<TrofeoLyCommand>();
        commands.AddCommand<Ds339Command>();
    }
}

//--------------------------------------------------------------------------------
// Device
//--------------------------------------------------------------------------------
internal static class DeviceHelper
{
    public static HidDevice? FindHidDevice(int vendorId, int productId) =>
        DeviceList.Local.GetHidDevices(vendorId, productId).FirstOrDefault();

    public static UsbDevice? OpenUsbDevice(UsbContext usbContext, int vendorId, int productId)
    {
        var finder = new UsbDeviceFinder
        {
            Vid = vendorId,
            Pid = productId
        };
        if (usbContext.Find(finder) is not UsbDevice device)
        {
            return null;
        }

        device.Open();
        return device;
    }
}

//--------------------------------------------------------------------------------
// Image
//--------------------------------------------------------------------------------
internal static class ImageHelper
{
    public static SKBitmap? LoadBitmap(string path, int width, int height)
    {
        using var bitmap = SKBitmap.Decode(path);
        return bitmap?.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKFilterMode.Linear));
    }

    public static byte[] CreateJpeg(SKBitmap source, int quarterTurns, int maxSize = 450_000)
    {
        using var surface = CreateRotated(source, quarterTurns);
        using var image = surface.Snapshot();

        var quality = 95;
        while (true)
        {
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
            if ((data.Size < maxSize) || (quality <= 50))
            {
                return data.ToArray();
            }

            quality -= 5;
        }
    }

    public static byte[] CreateBgr888(SKBitmap source, int quarterTurns)
    {
        using var surface = CreateRotated(source, quarterTurns);
        using var pixmap = surface.PeekPixels();

        var pixels = pixmap.GetPixelSpan();
        var buffer = new byte[pixels.Length / 4 * 3];
        for (int i = 0, j = 0; j < buffer.Length; i += 4, j += 3)
        {
            buffer[j] = pixels[i];
            buffer[j + 1] = pixels[i + 1];
            buffer[j + 2] = pixels[i + 2];
        }
        return buffer;
    }

    private static SKSurface CreateRotated(SKBitmap source, int quarterTurns)
    {
        var swap = (quarterTurns % 2) != 0;
        var width = swap ? source.Height : source.Width;
        var height = swap ? source.Width : source.Height;

        var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888));
        var canvas = surface.Canvas;
        canvas.Translate(width / 2f, height / 2f);
        canvas.RotateDegrees(quarterTurns * 90);
        canvas.Translate(-source.Width / 2f, -source.Height / 2f);
        canvas.DrawBitmap(source, 0, 0, SKSamplingOptions.Default);
        return surface;
    }
}

//--------------------------------------------------------------------------------
// Trofeo Vision
//--------------------------------------------------------------------------------
[Command("trofeo", "Trofeo Vision")]
public sealed class TrofeoCommand : ICommandHandler
{
    private const int Width = 1280;
    private const int Height = 480;

    [Option<LcdDriver.TrofeoVision.ScreenOrientation>("--orientation", "-o", Description = "Orientation", DefaultValue = LcdDriver.TrofeoVision.ScreenOrientation.Landscape)]
    public LcdDriver.TrofeoVision.ScreenOrientation Orientation { get; set; }

    public async ValueTask ExecuteAsync(CommandContext context)
    {
        var device = DeviceHelper.FindHidDevice(LcdDriver.TrofeoVision.UsbIds.VendorId, LcdDriver.TrofeoVision.UsbIds.ProductId);
        if (device is null)
        {
            Console.WriteLine("Device not found.");
            return;
        }

        using var screen = new LcdDriver.TrofeoVision.ScreenDevice(device);

        var info = screen.Handshake();
        if (info is null)
        {
            Console.WriteLine("Handshake failed.");
            return;
        }

        var rotateOption = info.Value.GetRotateOption(Orientation);
        Console.WriteLine($"PM={info.Value.Pm}, SUB={info.Value.Sub}, Rotate={rotateOption}");

        var portrait = Orientation is LcdDriver.TrofeoVision.ScreenOrientation.Portrait or LcdDriver.TrofeoVision.ScreenOrientation.ReversePortrait;
        using var bitmap = portrait
            ? ImageHelper.LoadBitmap("image-480x1920.jpg", Height, Width)
            : ImageHelper.LoadBitmap("image-1920x480.jpg", Width, Height);
        if (bitmap is null)
        {
            Console.WriteLine("Cannot load image.");
            return;
        }

        var jpegBytes = ImageHelper.CreateJpeg(bitmap, (int)rotateOption);

        var interval = TimeSpan.FromSeconds(1);
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            // ReSharper disable once AccessToDisposedClosure
            cts.Cancel();
        };

        while (!cts.Token.IsCancellationRequested)
        {
            screen.DrawJpeg(jpegBytes);

            try
            {
                await Task.Delay(interval, cts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}

//--------------------------------------------------------------------------------
// Trofeo Vision LY (9.16)
//--------------------------------------------------------------------------------
[Command("trofeoly", "Trofeo Vision LY")]
public sealed class TrofeoLyCommand : ICommandHandler
{
    private const int Width = 1920;
    private const int Height = 480;

    [Option<LcdDriver.TrofeoVisionLy.ScreenOrientation>("--orientation", "-o", Description = "Orientation", DefaultValue = LcdDriver.TrofeoVisionLy.ScreenOrientation.Landscape)]
    public LcdDriver.TrofeoVisionLy.ScreenOrientation Orientation { get; set; }

    public async ValueTask ExecuteAsync(CommandContext context)
    {
        using var usbContext = new UsbContext();
        using var device = DeviceHelper.OpenUsbDevice(usbContext, LcdDriver.TrofeoVisionLy.UsbIds.VendorId, LcdDriver.TrofeoVisionLy.UsbIds.ProductId);
        if (device is null)
        {
            Console.WriteLine("Device not found.");
            return;
        }

        using var screen = new LcdDriver.TrofeoVisionLy.ScreenDevice(device);

        var info = screen.Handshake();
        if (info is null)
        {
            Console.WriteLine("Handshake failed.");
            return;
        }

        var rotateOption = info.Value.GetRotateOption(Orientation);
        Console.WriteLine($"PM={info.Value.Pm}, SUB={info.Value.Sub}, Rotate={rotateOption}");

        var portrait = Orientation is LcdDriver.TrofeoVisionLy.ScreenOrientation.Portrait or LcdDriver.TrofeoVisionLy.ScreenOrientation.ReversePortrait;
        using var bitmap = portrait
            ? ImageHelper.LoadBitmap("image-480x1920.jpg", Height, Width)
            : ImageHelper.LoadBitmap("image-1920x480.jpg", Width, Height);
        if (bitmap is null)
        {
            Console.WriteLine("Cannot load image.");
            return;
        }

        var jpegBytes = ImageHelper.CreateJpeg(bitmap, (int)rotateOption);

        // Panel returns to the logo a few seconds after the last frame
        var interval = TimeSpan.FromMilliseconds(500);
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            // ReSharper disable once AccessToDisposedClosure
            cts.Cancel();
        };

        while (!cts.Token.IsCancellationRequested)
        {
            if (!screen.DrawJpeg(jpegBytes))
            {
                Console.WriteLine("Draw jpeg failed.");
            }

            try
            {
                await Task.Delay(interval, cts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}

//--------------------------------------------------------------------------------
// JONSBO DS339
//--------------------------------------------------------------------------------
[Command("ds339", "JONSBO DS339")]
public sealed class Ds339Command : ICommandHandler
{
    private const int Width = 960;
    private const int Height = 376;

    [Option<LcdDriver.JonsboMs9132.ScreenOrientation>("--orientation", "-o", Description = "Orientation", DefaultValue = LcdDriver.JonsboMs9132.ScreenOrientation.Landscape)]
    public LcdDriver.JonsboMs9132.ScreenOrientation Orientation { get; set; }

    public async ValueTask ExecuteAsync(CommandContext context)
    {
        using var usbContext = new UsbContext();
        using var device = DeviceHelper.OpenUsbDevice(usbContext, LcdDriver.JonsboMs9132.UsbIds.VendorId, LcdDriver.JonsboMs9132.UsbIds.ProductId);
        if (device is null)
        {
            Console.WriteLine("Device not found.");
            return;
        }

        using var screen = new LcdDriver.JonsboMs9132.ScreenDevice(device);

        var info = screen.Handshake();
        if (info is null)
        {
            Console.WriteLine("Handshake failed.");
            return;
        }

        var rotateOption = info.Value.GetRotateOption(Orientation);
        Console.WriteLine($"Size={info.Value.Width}x{info.Value.Height}, Rotate={rotateOption}");

        var portrait = Orientation is LcdDriver.JonsboMs9132.ScreenOrientation.Portrait or LcdDriver.JonsboMs9132.ScreenOrientation.ReversePortrait;
        using var bitmap = portrait
            ? ImageHelper.LoadBitmap("image-480x1920.jpg", Height, Width)
            : ImageHelper.LoadBitmap("image-1920x480.jpg", Width, Height);
        if (bitmap is null)
        {
            Console.WriteLine("Cannot load image.");
            return;
        }

        var imageBytes = ImageHelper.CreateBgr888(bitmap, (int)rotateOption);

        // Device stops receiving a few seconds after the last frame
        var interval = TimeSpan.FromMilliseconds(500);
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            // ReSharper disable once AccessToDisposedClosure
            cts.Cancel();
        };

        while (!cts.Token.IsCancellationRequested)
        {
            if (!screen.DrawBgr888(imageBytes))
            {
                Console.WriteLine("Draw image failed.");
            }

            try
            {
                await Task.Delay(interval, cts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}

//--------------------------------------------------------------------------------
// Turing Smart Screen 8.8 USB revision
//--------------------------------------------------------------------------------
internal static class Tss8UsbCommandHelper
{
    private const string RootPath = "/tmp/sdcard/mmcblk0p1";

    public static UsbDevice? OpenDevice(UsbContext usbContext) =>
        DeviceHelper.OpenUsbDevice(usbContext, LcdDriver.TuringSmartScreen.UsbIds.VendorId, LcdDriver.TuringSmartScreen.UsbIds.ProductId88);

    public static string? ResolvePath(string fileName)
    {
        // Only a bare file name is allowed. Reject directory components and traversal.
        if (String.IsNullOrEmpty(fileName) ||
            fileName.Contains('/', StringComparison.Ordinal) ||
            fileName.Contains('\\', StringComparison.Ordinal) ||
            (fileName is "." or ".."))
        {
            return null;
        }

        var ext = Path.GetExtension(fileName).ToUpperInvariant();
        return ext switch
        {
            ".JPG" => $"{RootPath}/img/{fileName}",
            ".H264" => $"{RootPath}/video/{fileName}",
            _ => null
        };
    }

    public static string FormatKilobytes(uint kb) =>
        kb >= 1_048_576u ? $"{kb / 1_048_576.0:F2} GB" :
        kb >= 1_024u ? $"{kb / 1_024.0:F2} MB" :
        $"{kb} KB";

    public static readonly byte[] ClearScreenPng = BuildClearScreenPng();

    private static byte[] BuildClearScreenPng()
    {
        ReadOnlySpan<byte> header =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
            0x00, 0x00, 0x01, 0xE0, 0x00, 0x00, 0x07, 0x80, 0x08, 0x06, 0x00, 0x00, 0x00, 0x16, 0xF0, 0x84,
            0xF5, 0x00, 0x00, 0x00, 0x01, 0x73, 0x52, 0x47, 0x42, 0x00, 0xAE, 0xCE, 0x1C, 0xE9, 0x00, 0x00,
            0x00, 0x04, 0x67, 0x41, 0x4D, 0x41, 0x00, 0x00, 0xB1, 0x8F, 0x0B, 0xFC, 0x61, 0x05, 0x00, 0x00,
            0x00, 0x09, 0x70, 0x48, 0x59, 0x73, 0x00, 0x00, 0x0E, 0xC3, 0x00, 0x00, 0x0E, 0xC3, 0x01, 0xC7,
            0x6F, 0xA8, 0x64, 0x00, 0x00, 0x0E, 0x0C, 0x49, 0x44, 0x41, 0x54, 0x78, 0x5E, 0xED, 0xC1, 0x01,
            0x0D, 0x00, 0x00, 0x00, 0xC2, 0xA0, 0xF7, 0x4F, 0x6D, 0x0F, 0x07, 0x14, 0x00, 0x00, 0x00, 0x00
        ];
        ReadOnlySpan<byte> footer =
        [
            0x00, 0xF0, 0x66, 0x4A, 0xC8, 0x00, 0x01, 0x11, 0x9D, 0x82, 0x0A,
            0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82
        ];

        const int zeroMiddle = 3568;
        var data = new byte[header.Length + zeroMiddle + footer.Length];
        header.CopyTo(data);
        footer.CopyTo(data.AsSpan(header.Length + zeroMiddle));

        return data;
    }
}

[Command("tss8usb", "Turing Smart Screen 8.8inch USB")]
public sealed class Tss8UsbCommand : ICommandHandler
{
    public async ValueTask ExecuteAsync(CommandContext context)
    {
        using var usbContext = new UsbContext();
        using var device = Tss8UsbCommandHelper.OpenDevice(usbContext);
        if (device is null)
        {
            Console.WriteLine("Device not found.");
            return;
        }

        using var screen = new LcdDriver.TuringSmartScreen.ScreenDevice(device);

        if (!screen.Sync())
        {
            Console.WriteLine("Sync failed.");
        }

        if (!screen.SetOrientation(LcdDriver.TuringSmartScreen.ScreenOrientation.Portrait))
        {
            Console.WriteLine("Set orientation failed.");
        }

        if (!screen.DrawJpeg(await File.ReadAllBytesAsync("image-480x1920.jpg")))
        {
            Console.WriteLine("Draw jpeg failed.");
        }

        for (var i = 0; i <= 100; i++)
        {
            var ret = screen.SetBrightness((byte)i);
            if (!ret)
            {
                Console.WriteLine("Set brightness failed.");
            }
            await Task.Delay(1);
        }
    }
}

[Command("capacity", "Query capacity")]
public sealed class Tss8UsbCapacityCommand : ICommandHandler
{
    public ValueTask ExecuteAsync(CommandContext context)
    {
        using var usbContext = new UsbContext();
        using var device = Tss8UsbCommandHelper.OpenDevice(usbContext);
        if (device is null)
        {
            Console.WriteLine("Device not found.");
            return ValueTask.CompletedTask;
        }

        using var screen = new LcdDriver.TuringSmartScreen.ScreenDevice(device);

        if (!screen.Sync())
        {
            Console.WriteLine("Sync failed.");
        }

        var capacity = screen.RefreshStorage();
        if (capacity is null)
        {
            Console.WriteLine("Failed to read storage info.");
        }
        else
        {
            Console.WriteLine($"Total : {Tss8UsbCommandHelper.FormatKilobytes(capacity.Value.Total)}");
            Console.WriteLine($"Used  : {Tss8UsbCommandHelper.FormatKilobytes(capacity.Value.Used)}");
            Console.WriteLine($"Valid : {Tss8UsbCommandHelper.FormatKilobytes(capacity.Value.Valid)}");
        }
        return ValueTask.CompletedTask;
    }
}

[Command("upload", "Upload to device storage")]
public sealed class Tss8UsbUploadCommand : ICommandHandler
{
    [Option<string>("--file", "-f", Description = "Local file path", Required = true)]
    public string FilePath { get; set; } = default!;

    public async ValueTask ExecuteAsync(CommandContext context)
    {
        if (!File.Exists(FilePath))
        {
            Console.WriteLine($"File not found: {FilePath}");
            return;
        }

        var devicePath = Tss8UsbCommandHelper.ResolvePath(Path.GetFileName(FilePath));
        if (devicePath is null)
        {
            Console.WriteLine("Unsupported file type. Use .jpg, or .h264.");
            return;
        }

        using var usbContext = new UsbContext();
        using var device = Tss8UsbCommandHelper.OpenDevice(usbContext);
        if (device is null)
        {
            Console.WriteLine("Device not found.");
            return;
        }

        using var screen = new LcdDriver.TuringSmartScreen.ScreenDevice(device);
        screen.Sync();

        var fileSize = new FileInfo(FilePath).Length;
        Console.WriteLine($"Uploading {fileSize} bytes to: {devicePath}");

        await using var fileStream = File.OpenRead(FilePath);
        var success = await screen.WriteFileAsync(fileStream, devicePath, (sent, total) =>
        {
            var pct = total > 0 ? $" ({100.0 * sent / total:F1}%)" : string.Empty;
            Console.WriteLine($"  {sent}/{total} bytes{pct}");
        });

        Console.WriteLine(success ? "Upload complete." : "Upload failed.");
    }
}

[Command("delete", "Delete file from storage")]
public sealed class Tss8UsbDeleteCommand : ICommandHandler
{
    [Option<string>("--file", "-f", Description = "File name on device", Required = true)]
    public string FileName { get; set; } = default!;

    public ValueTask ExecuteAsync(CommandContext context)
    {
        using var usbContext = new UsbContext();
        using var device = Tss8UsbCommandHelper.OpenDevice(usbContext);
        if (device is null)
        {
            Console.WriteLine("Device not found.");
            return ValueTask.CompletedTask;
        }

        using var screen = new LcdDriver.TuringSmartScreen.ScreenDevice(device);
        screen.Sync();

        var devicePath = Tss8UsbCommandHelper.ResolvePath(FileName);
        if (devicePath is null)
        {
            Console.WriteLine("Unsupported file type. Use .jpg or .h264.");
            return ValueTask.CompletedTask;
        }

        var success = screen.DeleteFile(devicePath);
        Console.WriteLine(success ? $"Deleted: {devicePath}" : $"DeleteFile failed: {devicePath}");

        return ValueTask.CompletedTask;
    }
}

[Command("play", "Play file on device")]
public sealed class Tss8UsbPlayCommand : ICommandHandler
{
    [Option<string>("--file", "-f", Description = "File name on device", Required = true)]
    public string FileName { get; set; } = default!;

    public ValueTask ExecuteAsync(CommandContext context)
    {
        using var usbContext = new UsbContext();
        using var device = Tss8UsbCommandHelper.OpenDevice(usbContext);
        if (device is null)
        {
            Console.WriteLine("Device not found.");
            return ValueTask.CompletedTask;
        }

        var ext = Path.GetExtension(FileName).ToUpperInvariant();
        if (ext is not (".JPG" or ".H264"))
        {
            Console.WriteLine($"Unsupported file type '{ext}'. Use .jpg or .h264.");
            return ValueTask.CompletedTask;
        }

        using var screen = new LcdDriver.TuringSmartScreen.ScreenDevice(device);
        screen.Sync();

        screen.StopPlayback();
        screen.ResetPlayback();
        screen.SetOrientation(LcdDriver.TuringSmartScreen.ScreenOrientation.Portrait);
        screen.SetBrightness(255);
        screen.PrepareStreamBuffer();

        var devicePath = Tss8UsbCommandHelper.ResolvePath(FileName)!;

        var result = ext is ".JPG"
            ? screen.PlayFile3(devicePath)
            : screen.PlayFile2(devicePath);
        Console.WriteLine(result ? $"Playback started: {devicePath}" : "PlayFile failed.");

        return ValueTask.CompletedTask;
    }
}

[Command("stop", "Stop playback")]
public sealed class Tss8UsbStopCommand : ICommandHandler
{
    public ValueTask ExecuteAsync(CommandContext context)
    {
        using var usbContext = new UsbContext();
        using var device = Tss8UsbCommandHelper.OpenDevice(usbContext);
        if (device is null)
        {
            Console.WriteLine("Device not found.");
            return ValueTask.CompletedTask;
        }

        using var screen = new LcdDriver.TuringSmartScreen.ScreenDevice(device);
        screen.Sync();
        screen.StopPlayback();
        screen.ResetPlayback();

        Console.WriteLine("Playback stopped.");
        return ValueTask.CompletedTask;
    }
}

[Command("stream", "Stream H264 bitstream to device (.h264)")]
public sealed class Tss8UsbStreamCommand : ICommandHandler
{
    [Option<string>("--file", "-f", Description = "Local H264 bitstream file (.h264)", Required = true)]
    public string FilePath { get; set; } = default!;

    public async ValueTask ExecuteAsync(CommandContext context)
    {
        if (!File.Exists(FilePath))
        {
            Console.WriteLine($"File not found: {FilePath}");
            return;
        }

        using var usbContext = new UsbContext();
        using var device = Tss8UsbCommandHelper.OpenDevice(usbContext);
        if (device is null)
        {
            Console.WriteLine("Device not found.");
            return;
        }

        using var screen = new LcdDriver.TuringSmartScreen.ScreenDevice(device);
        screen.Sync();

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            // ReSharper disable once AccessToDisposedClosure
            cts.Cancel();
        };

        try
        {
            screen.StopPlayback();
            screen.ResetPlayback();
            screen.SetOrientation(LcdDriver.TuringSmartScreen.ScreenOrientation.Portrait);
            screen.SetBrightness(255);
            screen.PrepareStreamBuffer();
            screen.DrawPng(Tss8UsbCommandHelper.ClearScreenPng);
            screen.SetFrameRate(25);

            await using var fileStream = File.OpenRead(FilePath);
            await screen.PlayStreamAsync(fileStream, cts.Token);

            Console.WriteLine("Stream completed.");
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Stream interrupted.");
        }
    }
}

//--------------------------------------------------------------------------------
// Turing Smart Screen 8.8
//--------------------------------------------------------------------------------
[Command("tss8", "8.8inch")]
public sealed class Tss8Command : ICommandHandler
{
    [Option<string>("--port", "-p", Description = "COM Port", Required = true)]
    public string Port { get; set; } = default!;

    public async ValueTask ExecuteAsync(CommandContext context)
    {
        using var screen = ScreenFactory.Create(ScreenType.RevisionE, Port);
        screen.Orientation = ScreenOrientation.Landscape;
        screen.Clear();
        screen.SetBrightness(100);

        using var bitmap = SKBitmap.Decode("image-1920x480.jpg");
        using var bitmap2 = SKBitmap.Decode("image-logo.png");
        if ((bitmap is null) || (bitmap2 is null))
        {
            Console.WriteLine("Cannot load image.");
            return;
        }

        using var buffer = screen.CreateBufferFrom(bitmap);
        using var buffer2 = screen.CreateBufferFrom(bitmap2);

        screen.DisplayBuffer(0, 0, buffer);

        for (var i = 0; i < screen.Height - bitmap2.Height; i++)
        {
            screen.DisplayBuffer(i * 3, i, buffer2);
            await Task.Delay(0);
        }
    }
}

//--------------------------------------------------------------------------------
// Turing Smart Screen 5
//--------------------------------------------------------------------------------
[Command("tss5", "5inch")]
public sealed class Tss5Command : ICommandHandler
{
    [Option<string>("--port", "-p", Description = "COM Port", Required = true)]
    public string Port { get; set; } = default!;

    public async ValueTask ExecuteAsync(CommandContext context)
    {
        // Create screen
        using var screen = ScreenFactory.Create(ScreenType.RevisionC, Port);

        for (var i = 100; i >= 0; i--)
        {
            screen.SetBrightness((byte)i);
            await Task.Delay(10);
        }
        screen.SetBrightness(100);

        screen.Clear();

        using var bitmap1 = SKBitmap.Decode("image-800x480.png");
        using var bitmap2 = SKBitmap.Decode("image-logo.png");
        if ((bitmap1 is null) || (bitmap2 is null))
        {
            Console.WriteLine("Cannot load image.");
            return;
        }

        using var buffer1 = screen.CreateBufferFrom(bitmap1);
        using var buffer2 = screen.CreateBufferFrom(bitmap2);

        screen.DisplayBuffer(0, 0, buffer1);

        // loop
        for (var y = 0; y <= screen.Height - bitmap2.Height; y += 2)
        {
            screen.DisplayBuffer(0, y, buffer2);
        }
        for (var x = 0; x <= screen.Width - bitmap2.Width; x += 2)
        {
            screen.DisplayBuffer(x, screen.Height - bitmap2.Height, buffer2);
        }
        for (var y = screen.Height - bitmap2.Height; y >= 0; y -= 2)
        {
            screen.DisplayBuffer(screen.Width - bitmap2.Width, y, buffer2);
        }
        for (var x = screen.Width - bitmap2.Width; x >= 0; x -= 2)
        {
            screen.DisplayBuffer(x, 0, buffer2);
        }

        screen.DisplayBuffer(0, 0, buffer1);

        // corner
        screen.DisplayBuffer(0, 0, buffer2);
        screen.DisplayBuffer(0, screen.Height - bitmap2.Height, buffer2);
        screen.DisplayBuffer(screen.Width - bitmap2.Width, 0, buffer2);
        screen.DisplayBuffer(screen.Width - bitmap2.Width, screen.Height - bitmap2.Height, buffer2);
    }
}

//--------------------------------------------------------------------------------
// Turing Smart Screen 3.5 type B
//--------------------------------------------------------------------------------
[Command("tss35", "3.5inch")]
public sealed class Tss35Command : ICommandHandler
{
    private const int Margin = 2;

    private const int Digits = 6;

    [Option<string>("--port", "-p", Description = "COM Port", Required = true)]
    public string Port { get; set; } = default!;

    public async ValueTask ExecuteAsync(CommandContext context)
    {
        // Create screen
        using var screen = ScreenFactory.Create(ScreenType.RevisionB, Port);

        screen.SetBrightness(100);
        screen.Orientation = ScreenOrientation.ReverseLandscape;

        screen.Clear();

        // Clear
        using var clearBuffer = screen.CreateBuffer();
        clearBuffer.Clear(255, 255, 255);
        screen.DisplayBuffer(clearBuffer);

        // Paint
        using var paint = new SKPaint();
        paint.IsAntialias = true;
        paint.Color = SKColors.Red;
        using var font = new SKFont();
        font.Size = 96;

        // Calc image size
        var imageWidth = 0;
        var imageHeight = 0;
        for (var i = 0; i < 10; i++)
        {
            font.MeasureText($"{i}", out var rect);
            imageWidth = Math.Max(imageWidth, (int)Math.Floor(rect.Width));
            imageHeight = Math.Max(imageHeight, (int)Math.Floor(rect.Height));
        }

        imageWidth += Margin * 2;
        imageHeight += Margin * 2;

        // Create digit image
        var digitImages = new IScreenBuffer[10];
        try
        {
            for (var i = 0; i < 10; i++)
            {
                using var bitmap = new SKBitmap(imageWidth, imageHeight);
                using var canvas = new SKCanvas(bitmap);
                canvas.Clear(SKColors.White);
                canvas.DrawText($"{i}", Margin, imageHeight - Margin, SKTextAlign.Left, font, paint);
                canvas.Flush();

                var buffer = screen.CreateBuffer(imageWidth, imageHeight);
                buffer.ReadFrom(bitmap, 0, 0, imageWidth, imageHeight);
                digitImages[i] = buffer;
            }

            // Prepare display setting
            var baseX = (screen.Width - (imageWidth * Digits)) / 2;
            var baseY = (screen.Height / 2) - (imageHeight / 2);

            var previousValues = new int[Digits];
            for (var i = 0; i < previousValues.Length; i++)
            {
                previousValues[i] = Int32.MinValue;
            }

            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                // ReSharper disable once AccessToDisposedClosure
                cts.Cancel();
            };

            // Display loop
            var max = Math.Pow(10, Digits);
            var counter = 0;
            while (!cts.Token.IsCancellationRequested)
            {
                var value = counter;
                for (var i = Digits - 1; i >= 0; i--)
                {
                    var number = value % 10;
                    if (previousValues[i] != number)
                    {
                        screen.DisplayBuffer(baseX + (imageWidth * i), baseY, digitImages[number]);
                        previousValues[i] = number;
                    }

                    value /= 10;
                }

                counter++;
                if (counter >= max)
                {
                    counter = 0;
                }

                try
                {
                    await Task.Delay(50, cts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
        finally
        {
            foreach (var digitImage in digitImages)
            {
                digitImage.Dispose();
            }
        }
    }
}
