namespace TuringSmartScreenLib;

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

#pragma warning disable IDE0032
// ReSharper disable ConvertToAutoProperty
public sealed class ScreenBufferBgr888 : IScreenBuffer
{
    private int width;

    private int height;

    private readonly byte[] buffer;

    public int Width => width;

    public int Height => height;

    internal byte[] Buffer => buffer;

    public ScreenBufferBgr888(int width, int height)
    {
        this.width = width;
        this.height = height;
        buffer = ArrayPool<byte>.Shared.Rent(width * height * 3);
        buffer.AsSpan().Clear();
    }

    public void Dispose()
    {
        if (width > 0)
        {
            width = 0;
            height = 0;
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetPixel(int x, int y, byte r, byte g, byte b)
    {
        ref var p = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buffer), ((y * width) + x) * 3);
        p = b;
        Unsafe.Add(ref p, 1) = g;
        Unsafe.Add(ref p, 2) = r;
    }

    public void Clear() => Clear(0, 0, 0);

    public void Clear(byte r, byte g, byte b)
    {
        var pattern = (Span<byte>)stackalloc byte[3];
        pattern[0] = b;
        pattern[1] = g;
        pattern[2] = r;
        Helper.Fill(buffer.AsSpan(0, Width * Height * 3), pattern);
    }
}
// ReSharper restore ConvertToAutoProperty
#pragma warning restore IDE0032
