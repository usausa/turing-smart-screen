namespace TuringSmartScreenLib;

using System.IO.Ports;

internal static class Helper
{
    private const int WriteBlockSize = 4096;

    public static void Fill(Span<byte> buffer, ReadOnlySpan<byte> pattern)
    {
        pattern.CopyTo(buffer);
        var length = pattern.Length;
        var size = buffer.Length;

        while (length < size - length)
        {
            buffer[..length].CopyTo(buffer[length..]);

            length += length;
        }

        if (length < size)
        {
            buffer[..(size - length)].CopyTo(buffer[length..]);
        }
    }

    public static void ValidateArea(int x, int y, int width, int height, int screenWidth, int screenHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, screenWidth - x);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, screenHeight - y);
    }

    public static void WriteBlocks(SerialPort port, byte[] data, int length)
    {
        for (var offset = 0; offset < length; offset += WriteBlockSize)
        {
            port.Write(data, offset, Math.Min(length - offset, WriteBlockSize));
        }
    }

    public static bool IsDeviceError(Exception exception, bool opened) =>
        (exception is IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException) ||
        (opened && (exception is InvalidOperationException));
}
