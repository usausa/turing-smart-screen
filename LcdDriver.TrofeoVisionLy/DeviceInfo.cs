namespace LcdDriver.TrofeoVisionLy;

public readonly record struct DeviceInfo(
    PanelType Pm,
    byte Sub)
{
    public RotateOption GetRotateOption(ScreenOrientation orientation)
    {
        var rotate = Pm switch
        {
            // 1920x480 (9.16 inch) / 1920x400 (11.3 inch)
            PanelType.TrofeoVision916 or PanelType.TrofeoVision113 => Sub is 2 or 4 ? RotateOption.None : RotateOption.Rotate180,
            // 1280x480
            PanelType.TrofeoVision686 => Sub == 2 ? RotateOption.Rotate90 : RotateOption.None,
            _ => RotateOption.None
        };
        return (RotateOption)(((int)rotate + (int)orientation - (int)ScreenOrientation.Landscape + 4) % 4);
    }
}
