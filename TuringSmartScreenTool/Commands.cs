// ReSharper disable AutoPropertyCanBeMadeGetOnly.Global
// ReSharper disable ClassNeverInstantiated.Global
// ReSharper disable MemberCanBeProtected.Global
// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedAutoPropertyAccessor.Global
namespace TuringSmartScreenTool;

using Smart.CommandLine.Hosting;

public static class CommandBuilderExtensions
{
    public static void AddCommands(this ICommandBuilder commands)
    {
        commands.AddCommand<OnCommand>();
        commands.AddCommand<OffCommand>();
        commands.AddCommand<BrightCommand>();
        commands.AddCommand<ResetCommand>();
        commands.AddCommand<ClearCommand>();
        commands.AddCommand<ImageCommand>();
        commands.AddCommand<FillCommand>();
        commands.AddCommand<TextCommand>();
    }
}

public abstract class CommandBase
{
    [Option<string>("--revision", "-r", Description = "Revision", Required = true)]
    public string Revision { get; set; } = default!;

    [Option<string>("--port", "-p", Description = "Port", Required = true)]
    public string Port { get; set; } = default!;
}

public abstract class DrawCommandBase : CommandBase
{
    [Option<string>("--orientation", "-o", Description = "Orientation", Completions = ["l", "p", "rl", "rp"])]
    public string? Orientation { get; set; }

    protected ScreenOrientation? ParseOrientation() =>
        Orientation switch
        {
            null => null,
            "l" or "landscape" => ScreenOrientation.Landscape,
            "p" or "portrait" => ScreenOrientation.Portrait,
            "rl" => ScreenOrientation.ReverseLandscape,
            "rp" => ScreenOrientation.ReversePortrait,
            _ => throw new ArgumentException($"Unknown orientation. orientation=[{Orientation}], available=[l, p, rl, rp]")
        };

    protected static void DisplayBuffer(IScreen screen, int x, int y, IScreenBuffer buffer)
    {
        if (!screen.DisplayBuffer(x, y, buffer))
        {
            throw new IOException("Display failed.");
        }
    }
}

// On
[Command("on", "Screen ON")]
public sealed class OnCommand : CommandBase, ICommandHandler
{
    private readonly IScreenResolver screenResolver;

    public OnCommand(IScreenResolver screenResolver)
    {
        this.screenResolver = screenResolver;
    }

    public ValueTask ExecuteAsync(CommandContext context)
    {
        using var screen = screenResolver.Resolve(Revision, Port);
        screen.ScreenOn();

        return ValueTask.CompletedTask;
    }
}

// Off
[Command("off", "Screen OFF")]
public sealed class OffCommand : CommandBase, ICommandHandler
{
    private readonly IScreenResolver screenResolver;

    public OffCommand(IScreenResolver screenResolver)
    {
        this.screenResolver = screenResolver;
    }

    public ValueTask ExecuteAsync(CommandContext context)
    {
        using var screen = screenResolver.Resolve(Revision, Port);
        screen.ScreenOff();

        return ValueTask.CompletedTask;
    }
}

// Bright
[Command("bright", "Set brightness")]
public sealed class BrightCommand : CommandBase, ICommandHandler
{
    private readonly IScreenResolver screenResolver;

    [Option<byte>("--level", "-l", Description = "Level", Required = true)]
    public byte Level { get; set; } = default;

    public BrightCommand(IScreenResolver screenResolver)
    {
        this.screenResolver = screenResolver;
    }

    public async ValueTask ExecuteAsync(CommandContext context)
    {
        if (Level > 100)
        {
            await Console.Error.WriteLineAsync($"Level must be between 0 and 100. level=[{Level}]");
            context.ExitCode = 1;
            return;
        }

        using var screen = screenResolver.Resolve(Revision, Port);
        screen.SetBrightness(Level);
    }
}

// Reset
[Command("reset", "Reset screen")]
public sealed class ResetCommand : CommandBase, ICommandHandler
{
    private readonly IScreenResolver screenResolver;

    public ResetCommand(IScreenResolver screenResolver)
    {
        this.screenResolver = screenResolver;
    }

    public ValueTask ExecuteAsync(CommandContext context)
    {
        using var screen = screenResolver.Resolve(Revision, Port);
        screen.Reset();

        return ValueTask.CompletedTask;
    }
}

// Clear
[Command("clear", "Clear screen")]
public sealed class ClearCommand : CommandBase, ICommandHandler
{
    private readonly IScreenResolver screenResolver;

    public ClearCommand(IScreenResolver screenResolver)
    {
        this.screenResolver = screenResolver;
    }

    public ValueTask ExecuteAsync(CommandContext context)
    {
        using var screen = screenResolver.Resolve(Revision, Port);
        screen.Orientation = ScreenOrientation.Portrait;
        screen.Clear();

        return ValueTask.CompletedTask;
    }
}

// Image
[Command("image", "Display image")]
public sealed class ImageCommand : DrawCommandBase, ICommandHandler
{
    private readonly IScreenResolver screenResolver;

    [Option<string>("--file", "-f", Description = "Filename", Required = true)]
    public string File { get; set; } = default!;

    [Option<int>("-x", Description = "Position x", DefaultValue = 0)]
    public int X { get; set; }

    [Option<int>("-y", Description = "Position y", DefaultValue = 0)]
    public int Y { get; set; }

    public ImageCommand(IScreenResolver screenResolver)
    {
        this.screenResolver = screenResolver;
    }

    public async ValueTask ExecuteAsync(CommandContext context)
    {
        var orientation = ParseOrientation();

        await using var stream = System.IO.File.OpenRead(File);
        using var bitmap = SKBitmap.Decode(stream);
        if (bitmap is null)
        {
            await Console.Error.WriteLineAsync($"Cannot load image. file=[{File}]");
            context.ExitCode = 1;
            return;
        }

        using var screen = screenResolver.Resolve(Revision, Port);
        screen.Orientation = orientation ?? screen.Orientation;

        using var buffer = screen.CreateBufferFrom(bitmap);
        DisplayBuffer(screen, X, Y, buffer);
    }
}

// Fill
[Command("fill", "Fill screen")]
public sealed class FillCommand : DrawCommandBase, ICommandHandler
{
    private readonly IScreenResolver screenResolver;

    [Option<string>("--color", "-c", Description = "Color", DefaultValue = "000000")]
    public string Color { get; set; } = default!;

    public FillCommand(IScreenResolver screenResolver)
    {
        this.screenResolver = screenResolver;
    }

    public ValueTask ExecuteAsync(CommandContext context)
    {
        var orientation = ParseOrientation();

        using var screen = screenResolver.Resolve(Revision, Port);
        screen.Orientation = orientation ?? screen.Orientation;

        var c = SKColor.Parse(Color);
        using var buffer = screen.CreateBuffer(screen.Width, screen.Height);
        buffer.Clear(c.Red, c.Green, c.Blue);
        DisplayBuffer(screen, 0, 0, buffer);

        return ValueTask.CompletedTask;
    }
}

// Text
[Command("text", "Display text")]
public sealed class TextCommand : DrawCommandBase, ICommandHandler
{
    private readonly IScreenResolver screenResolver;

    [Option<string>("--text", "-t", Description = "Text", Required = true)]
    public string Text { get; set; } = default!;

    [Option<int>("-x", Description = "Position x", DefaultValue = 0)]
    public int X { get; set; }

    [Option<int>("-y", Description = "Position y", DefaultValue = 0)]
    public int Y { get; set; }

    [Option<int>("--size", "-s", Description = "Size", DefaultValue = 0)]
    public int Size { get; set; }

    [Option<string>("--font", "-f", Description = "Font", DefaultValue = "")]
    public string Font { get; set; } = default!;

    [Option<string>("--color", "-c", Description = "Color", DefaultValue = "FFFFFF")]
    public string Color { get; set; } = default!;

    [Option<string>("--background", "-b", Description = "Background", DefaultValue = "000000")]
    public string Background { get; set; } = default!;

    public TextCommand(IScreenResolver screenResolver)
    {
        this.screenResolver = screenResolver;
    }

    public ValueTask ExecuteAsync(CommandContext context)
    {
        var orientation = ParseOrientation();

        using var screen = screenResolver.Resolve(Revision, Port);
        screen.Orientation = orientation ?? screen.Orientation;

        using var typeface = String.IsNullOrEmpty(Font) ? null : SKTypeface.FromFamilyName(Font);
        using var paint = new SKPaint();
        using var font = new SKFont();
        paint.IsAntialias = true;
        if (typeface is not null)
        {
            font.Typeface = typeface;
        }
        if (Size > 0)
        {
            font.Size = Size;
        }
        paint.Color = SKColor.Parse(Color);

        font.MeasureText(Text, out var rect);
        var bounds = SKRectI.Ceiling(rect, true);

        using var bitmap = new SKBitmap(bounds.Width, bounds.Height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColor.Parse(Background));
        canvas.DrawText(Text, -bounds.Left, -bounds.Top, SKTextAlign.Left, font, paint);
        canvas.Flush();

        using var buffer = screen.CreateBufferFrom(bitmap);
        DisplayBuffer(screen, X, Y, buffer);

        return ValueTask.CompletedTask;
    }
}
