using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>A decoded picture's pixels, premultiplied ARGB.</summary>
internal sealed class PicturePixels(PixelSize size, int[] data)
{
    internal PixelSize Size => size;
    internal int this[int x, int y] => data[y * size.Width + x];

    internal static PicturePixels From(Bitmap picture)
    {
        var size = picture.PixelSize;
        var data = new int[checked(size.Width * size.Height)];
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            picture.CopyPixels(new PixelRect(size), pin.AddrOfPinnedObject(), checked(data.Length * 4), size.Width * 4);
        }
        finally
        {
            pin.Free();
        }
        if (picture.Format == PixelFormat.Rgba8888)
            for (var i = 0; i < data.Length; i++)
                data[i] = data[i] & unchecked((int)0xFF00FF00) | (data[i] & 255) << 16 | data[i] >> 16 & 255;
        else if (picture.Format != PixelFormat.Bgra8888)
            throw new NotImplementedException("Reading a picture in this pixel format is not implemented (#992)");
        return new PicturePixels(size, data);
    }
}
