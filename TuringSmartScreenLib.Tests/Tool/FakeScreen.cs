namespace TuringSmartScreenLib.Tool;

using TuringSmartScreenTool;

internal sealed class FakeScreen : IScreen, IScreenResolver
{
    public int Width => Orientation is ScreenOrientation.Landscape or ScreenOrientation.ReverseLandscape ? 480 : 320;

    public int Height => Orientation is ScreenOrientation.Landscape or ScreenOrientation.ReverseLandscape ? 320 : 480;

    public ScreenOrientation Orientation
    {
        get;
        set
        {
            field = value;
            Calls.Add($"Orientation={value}");
        }
    }

    public List<string> Calls { get; } = [];

    public ScreenBufferBgr888? Displayed { get; private set; }

    public bool Result { get; set; } = true;

    public void Dispose()
    {
    }

    public IScreen Resolve(string revision, string port) => this;

    public void Reset() => Calls.Add("Reset");

    public void Clear() => Calls.Add("Clear");

    public void Clear(byte r, byte g, byte b) => Calls.Add($"Clear={r},{g},{b}");

    public void ScreenOff() => Calls.Add("ScreenOff");

    public void ScreenOn() => Calls.Add("ScreenOn");

    public void SetBrightness(byte level) => Calls.Add($"Brightness={level}");

    public IScreenBuffer CreateBuffer(int width, int height) => new ScreenBufferBgr888(width, height);

    public bool DisplayBuffer(int x, int y, IScreenBuffer buffer)
    {
        Calls.Add($"Display={x},{y},{buffer.Width},{buffer.Height}");
        Displayed = new ScreenBufferBgr888(buffer.Width, buffer.Height);
        ((ScreenBufferBgr888)buffer).Buffer.AsSpan(0, buffer.Width * buffer.Height * 3).CopyTo(Displayed.Buffer);
        return Result;
    }
}
