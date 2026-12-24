namespace LcdDriver.JonsboMs9132;

public readonly record struct DeviceInfo(
    int Width,
    int Height)
{
    public RotateOption GetRotateOption(ScreenOrientation orientation)
    {
        // 376x960 panel is mounted in landscape
        var rotate = Width < Height ? RotateOption.Rotate90 : RotateOption.None;
        return (RotateOption)(((int)rotate - (int)orientation + 4) % 4);
    }
}
