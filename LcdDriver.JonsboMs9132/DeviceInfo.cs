namespace LcdDriver.JonsboMs9132;

public readonly record struct DeviceInfo(
    int Width,
    int Height)
{
    public RotateOption GetRotateOption(ScreenOrientation orientation)
    {
        var rotate = Width < Height ? RotateOption.Rotate90 : RotateOption.None;
        return (RotateOption)(((int)rotate + (int)orientation - (int)ScreenOrientation.Landscape + 4) % 4);
    }
}
