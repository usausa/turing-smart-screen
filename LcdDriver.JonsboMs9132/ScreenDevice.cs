namespace LcdDriver.JonsboMs9132;

using System.Buffers;

using LibUsbDotNet;
using LibUsbDotNet.LibUsb;
using LibUsbDotNet.Main;

public sealed class ScreenDevice : IDisposable
{
    private const int ControlInterface = 0;
    private const int VideoInterface = 3;

    private const int CommandSize = 8;

    private const int Width = 376;
    private const int Height = 960;

    // Frame: Header (8 bytes) + BGR888 pixels + Trailer (8 bytes)
    private const int ImageSize = Width * Height * 3;
    private const int BurstSize = 65536;
    private const byte Marker = 0xFF;

    private const int WriteTimeout = 3000;

    private readonly UsbDevice usbDevice;

    private readonly UsbEndpointWriter writer;

    private byte[] commandBuffer;

    private byte[] writeBuffer;

    private bool screenEnabled;

    // x (12 bits), y (12 bits), width (12 bits), height (12 bits)
    private static ReadOnlySpan<byte> FrameHeader => [Marker, 0x00, 0x00, 0x00, 0x00, Width >> 4, ((Width & 0x0F) << 4) | (Height >> 8), Height & 0xFF];

    private static ReadOnlySpan<byte> FrameTrailer => [Marker, 0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

    // --------------------------------------------------------------------------------
    // Constructor
    // --------------------------------------------------------------------------------

    public ScreenDevice(UsbDevice usbDevice)
    {
        this.usbDevice = usbDevice;

        usbDevice.SetAutoDetachKernelDriver(true);
        usbDevice.ClaimInterface(ControlInterface);
        usbDevice.ClaimInterface(VideoInterface);

        writer = usbDevice.OpenEndpointWriter(WriteEndpointID.Ep04);

        commandBuffer = ArrayPool<byte>.Shared.Rent(CommandSize);
        writeBuffer = ArrayPool<byte>.Shared.Rent(BurstSize);
    }

    public void Dispose()
    {
        if (usbDevice.IsOpen)
        {
            usbDevice.ReleaseInterface(VideoInterface);
            usbDevice.ReleaseInterface(ControlInterface);
            usbDevice.Close();
        }

        if (commandBuffer.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(commandBuffer);
            commandBuffer = [];
        }
        if (writeBuffer.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(writeBuffer);
            writeBuffer = [];
        }
    }

    // --------------------------------------------------------------------------------
    // Helper
    // --------------------------------------------------------------------------------

    private bool TransferCommand(byte requestType, byte request)
    {
        try
        {
            // Feature report, Report ID 0
            var packet = new UsbSetupPacket(requestType, request, 0x0300, ControlInterface, CommandSize);
            return usbDevice.ControlTransfer(packet, commandBuffer, 0, CommandSize) == CommandSize;
        }
        catch (UsbException)
        {
            return false;
        }
    }

    private bool SendCommand(ReadOnlySpan<byte> command, int delay = 0)
    {
        commandBuffer.AsSpan().Clear();
        command.CopyTo(commandBuffer);
        if (!TransferCommand(0x21, 0x09))
        {
            return false;
        }

        if (delay > 0)
        {
            Thread.Sleep(delay);
        }
        return true;
    }

    private bool ReceiveResponse(byte commandId) =>
        TransferCommand(0xA1, 0x01) && (commandBuffer[0] == commandId);

    private bool SendData(int length)
    {
        // Zero length packet can only be checked by the error code
        var error = writer.Write(writeBuffer.AsSpan(0, length), WriteTimeout, out var transferLength);
        return (error == Error.Success) && (transferLength == length);
    }

    private bool ReadRegister(int address, Span<byte> values)
    {
        if (!(SendCommand([0xB5, (byte)(address >> 8), (byte)address]) && ReceiveResponse(0xB5)))
        {
            return false;
        }

        commandBuffer.AsSpan(3, values.Length).CopyTo(values);
        return true;
    }

    private bool UpdateRegister(int address, byte clear, byte set) =>
        SendCommand([0xB5, (byte)(address >> 8), (byte)address]) && ReceiveResponse(0xB5) &&
        SendCommand([0xB6, (byte)(address >> 8), (byte)address, (byte)((commandBuffer[3] & ~clear) | set)]);

    private bool UpdatePort(byte address, byte clear, byte set) =>
        SendCommand([0xC5, address]) && ReceiveResponse(0xC5) &&
        SendCommand([0xC6, address, (byte)((commandBuffer[2] & ~clear) | set)]);

    private bool Initialize() =>
        // Power on, video off
        SendCommand([0xA6, 0x07, 0x01, 0x02], 150) &&
        SendCommand([0xA6, 0x05, 0x00], 30) &&
        // Panel output off, GPIO
        UpdateRegister(0xF005, 0x10, 0x00) &&
        UpdatePort(0xB0, 0x00, 0xDC) &&
        UpdatePort(0xA0, 0x18, 0x00) &&
        UpdatePort(0xA0, 0x04, 0x00) &&
        UpdateRegister(0xF016, 0x04, 0x00) &&
        // Transfer mode, input (RGB888), output (VIC 171), transfer on
        SendCommand([0xA6, 0x03, 0x03], 30) &&
        SendCommand([0xA6, 0x01, Width >> 8, Width & 0xFF, Height >> 8, Height & 0xFF, 0x11, 0x00], 30) &&
        SendCommand([0xA6, 0x02, 0xAB, 0x00, Width >> 8, Width & 0xFF, Height >> 8, Height & 0xFF], 30) &&
        SendCommand([0xA6, 0x04, 0x01], 400);

    private bool EnableScreen() =>
        UpdateRegister(0xF005, 0x00, 0x10) &&
        SendCommand([0xA6, 0x05, 0x01], 30);

    private bool SendFrame(ReadOnlySpan<byte> pixels)
    {
        FrameHeader.CopyTo(writeBuffer);
        var position = FrameHeader.Length;

        while (!pixels.IsEmpty)
        {
            var length = Math.Min(pixels.Length, BurstSize - position);
            // 0xFF is reserved as marker
            pixels[..length].Replace(writeBuffer.AsSpan(position, length), Marker, (byte)(Marker - 1));
            pixels = pixels[length..];
            position += length;

            if (position == BurstSize)
            {
                if (!SendData(BurstSize))
                {
                    return false;
                }
                position = 0;
            }
        }

        FrameTrailer.CopyTo(writeBuffer.AsSpan(position));
        return SendData(position + FrameTrailer.Length) && SendData(0);
    }

    // --------------------------------------------------------------------------------
    // Command
    // --------------------------------------------------------------------------------

    public DeviceInfo? Handshake()
    {
        screenEnabled = false;

        // Chip ID
        Span<byte> chip = stackalloc byte[3];
        if (!ReadRegister(0xF000, chip) || !chip.SequenceEqual((ReadOnlySpan<byte>)[0xB7, 0x16, 0x0A]))
        {
            return null;
        }

        // EDID detailed timing
        Span<byte> timing = stackalloc byte[8];
        if (!ReadRegister(0xC038, timing[..4]) || !ReadRegister(0xC03C, timing[4..]))
        {
            return null;
        }

        var width = timing[0] | ((timing[2] & 0xF0) << 4);
        var height = timing[3] | ((timing[5] & 0xF0) << 4);
        if ((width != Width) || (height != Height) || !Initialize())
        {
            return null;
        }

        return new DeviceInfo(width, height);
    }

    public bool ScreenOff() =>
        SendCommand([0xA6, 0x07, 0x00], 150);

    public bool DrawBgr888(ReadOnlySpan<byte> imageBytes)
    {
        if (imageBytes.Length != ImageSize)
        {
            throw new ArgumentException("Invalid image size.", nameof(imageBytes));
        }

        if (!SendFrame(imageBytes))
        {
            return false;
        }

        // Screen is enabled after both frame buffers are filled
        if (!screenEnabled)
        {
            screenEnabled = SendFrame(imageBytes) && EnableScreen();
        }
        return screenEnabled;
    }
}
