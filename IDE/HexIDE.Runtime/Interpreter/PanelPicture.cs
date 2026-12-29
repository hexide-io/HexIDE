using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Serialization;
using HexIDE.Imaging;
using SkiaSharp;

namespace HexIDE.Runtime.Interpreter;

// #1087, issuecomment-6428228813: saved panel pictures contain the original BMP/ICO file.
internal sealed class PanelPicture : ICSharpProxy, ICSharpPropertyBag
{
    internal const int PersistenceHeaderLength = 28;
    internal static ReadOnlySpan<byte> PersistenceClsid => [0x04, 0x52, 0xe3, 0x0b, 0x91, 0x8f, 0xce, 0x11,
        0x9d, 0xe3, 0x00, 0xaa, 0x00, 0x4b, 0xb8, 0x51];
    internal const uint PersistenceTag = 0x746c;
    internal const string UnimplementedCursorImage = "This LoadPicture cursor image is not implemented (#6525)";

    private readonly Lazy<Bitmap?> bitmap;

    // A form's or PictureBox's Image, which goes on showing what's drawn there (#992). Whoever takes its file gets a copy.
    private readonly RuntimeDrawing.DrawnPicture? drawn;
    private readonly byte[] file = [];
    private PicturePixels? pixels;

    internal byte[] FileBytes => drawn?.File() ?? file;

    internal bool SaveLayoutUnmeasured { get; init; }
    internal bool FromCursor { get; init; }
    /// <summary>A resource group's icon, whose picture is 32 by 32 whatever its image's own size (#3969).</summary>
    /// <summary>Set by a host where SkiaSharp doesn't load, so nothing decodes (#8123).</summary>
    internal static bool SkiaMissing { get; set; }

    internal bool FromResource { get; }
    internal bool HasInvertingPixels { get; init; }

    // A saved tab picture carries its decoding refusal even when assigned to another tab (#7566).
    internal NotImplementedException? SavedTabDrawRefusal { get; init; }

    // The LoadPicture sources measured for PictureBox.Picture and Image.Picture (oracle PR #6578).
    // Oracle PR #7009 adds a single-frame GIF without transparent pixels.
    internal bool ControlPictureIdentityMeasured { get; private set; }

    // Measured on an empty OLE container's DragIcon and MouseIcon (oracle PR #5333).
    // Also measured on a form's empty MouseIcon, including after assignment (oracle PR #6477).
    internal bool EmptyHandleMeasured { get; set; }

    // #7581 measured the Palette picture's Handle.
    internal bool AmbientPalette { get; init; }
    internal bool EmptyLoadPicture { get; private init; }

    /// <summary>The pixel size a PNG's IHDR declares, for one that doesn't decode (#4967), or that an ImageList knows; null for any other picture.</summary>
    private Avalonia.PixelSize? DeclaredSize { get; init; }

    private (short Type, int Width, int Height)? Metafile { get; init; }
    internal bool IsMetafile => Metafile.HasValue;
    internal bool IsEnhancedMetafile => Metafile is { Type: 4 };

    // The size in a PNG's IHDR, which follows its 8-byte signature as the first chunk: a 4-byte length, "IHDR", then the
    // width and height, big-endian. Null unless the whole chunk is there, 33 bytes in all.
    private static Avalonia.PixelSize? PngDeclaredSize(byte[] file) =>
        file.Length >= 33 && file.AsSpan(12, 4).SequenceEqual("IHDR"u8)
            ? new Avalonia.PixelSize((int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(16)),
                (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(20)))
            : null;

    /// <summary>
    /// The most pixels this picture decodes to (#5461): the tight preview limit, unless whoever made it gave the run's,
    /// as <c>LoadPicture</c> and a running control's own picture do.
    /// </summary>
    internal long Limit { get; init; } = PictureLimits.Preview;

    internal PanelPicture(RuntimeDrawing.DrawnPicture drawn)
    {
        this.drawn = drawn;
        bitmap = new(() => null);
    }

    internal bool IsDrawn => drawn is not null;
    internal bool IsEmpty => drawn is null && file.Length == 0;

    /// <summary>The picture as it's shown, with what's see-through in it, or null where there's nothing to show.</summary>
    internal Bitmap? Shown() => IsEmpty ? null : bitmap.Value;

    internal bool IsImageOf(RuntimeDrawing drawing) => drawn?.IsLiveOn(drawing) == true;

    /// <summary>What PaintPicture takes its pixels from, premultiplied ARGB, and whether it's an icon, which has see-through ones.</summary>
    internal (Avalonia.PixelSize Size, Func<int, int, int> Read, bool Icon) ForPainting()
    {
        if (drawn is not null)
            return (drawn.Size, drawn.Reader(), false);
        if (FileBytes.Length == 0)
            throw new VBRunTimeException(VBStandardError.InvalidPicture);
        RequireDrawable();
        var kind = FrxImageHelper.DetectKind(FileBytes);
        // A GIF's see-through colour is painted as the colour it is (measured), which its decoded picture doesn't have any more.
        using var opaque = pixels is null && kind == FrxImageHelper.FrxBlobKind.Gif
            ? FrxImageHelper.TryDecodeToAvaloniaBitmap(OpaqueGif(FileBytes), maxPixels: Limit) : null;
        pixels ??= PicturePixels.From(opaque ?? bitmap.Value
            ?? throw new NotImplementedException("PaintPicture of a picture that can't be decoded is not implemented (#992)"));
        return (pixels.Size, (x, y) => pixels[x, y], kind is FrxImageHelper.FrxBlobKind.Icon or FrxImageHelper.FrxBlobKind.Cursor);
    }

    // The same GIF with each picture's see-through colour switched off in the block before it.
    private static byte[] OpaqueGif(byte[] file)
    {
        var gif = (byte[])file.Clone();
        if (gif.Length < 13) return gif;
        static int Table(byte packed) => (packed & 0x80) == 0 ? 0 : 3 * (2 << (packed & 7));
        var at = 13 + Table(gif[10]);
        while (at + 1 < gif.Length && gif[at] is 0x21 or 0x2C)
        {
            if (gif[at] == 0x21)
            {
                if (gif[at + 1] == 0xF9 && at + 3 < gif.Length) gif[at + 3] &= 0xFE;
                at += 2;
            }
            else if (at + 9 < gif.Length)
                at += 11 + Table(gif[at + 9]);
            else
                break;
            while (at < gif.Length && gif[at] != 0) at += gif[at] + 1;
            at++;
        }
        return gif;
    }

    internal PanelPicture(byte[] file, bool resourceIcon = false)
    {
        this.file = file;
        FromResource = resourceIcon;
        bitmap = new(() =>
        {
            // A picture holding a PNG was let in by FromFile's png, so it is drawn (#4967).
            var decoded = FrxImageHelper.TryDecodeToAvaloniaBitmap(file, png: true, maxPixels: Limit);
            if (!resourceIcon || decoded is null || decoded.PixelSize == new Avalonia.PixelSize(32, 32)) return decoded;
            using (decoded) return decoded.CreateScaledBitmap(new Avalonia.PixelSize(32, 32));
        });
    }

    /// <summary>A picture whose size its owner knows, so that reading it needs no decoding: an ImageList's entry (#8962).</summary>
    internal static PanelPicture OfSize(byte[] file, int width, int height) => new(file) { DeclaredSize = new Avalonia.PixelSize(width, height) };

    // Give another owner its own Picture identity and flags while sharing the same image.
    internal PanelPicture Copy() => drawn is null ? (PanelPicture)MemberwiseClone() : new PanelPicture(FileBytes) { Limit = PictureLimits.Run };

    internal static bool IsPictureRecord(byte[] record) =>
        record.Length >= PersistenceHeaderLength && BitConverter.ToInt32(record, 0) == record.Length - 4
        && record.AsSpan(4, 16).SequenceEqual(PersistenceClsid)
        && BitConverter.ToUInt32(record, 20) == PersistenceTag
        && BitConverter.ToInt32(record, 24) == record.Length - PersistenceHeaderLength;

    internal static PanelPicture FromRecord(byte[] record) => FromRecord(record, PictureLimits.Preview);

    internal static PanelPicture FromRecord(byte[] record, long limit)
    {
        if (!IsPictureRecord(record))
            throw new NotImplementedException("This Panel.Picture record is not implemented (#4882)");
        return FromFile(record[PersistenceHeaderLength..], limit: limit);
    }

    /// <param name="png">
    /// Read a PNG, as RDCore's <c>LoadPicture</c> does (measured under RDC, #4967): it is a bitmap picture, Type 1. VB6
    /// refuses PNG with 481 (measured). So only a run that takes RDCore's additions sets this: for its
    /// <c>LoadPicture</c>, and to read back the picture a control was given. A Panel's record never does.
    /// </param>
    /// <param name="limit">
    /// The most pixels the picture decodes to (#5461). <c>LoadPicture</c> always takes the run's, and refuses a larger
    /// picture before decoding it.
    /// </param>
    internal static PanelPicture FromFile(byte[] file, bool loadPicture = false, bool png = false,
        long limit = PictureLimits.Preview)
    {
        var kind = FrxImageHelper.DetectKind(file);
        if (loadPicture)
        {
            limit = PictureLimits.Run;
            if (FrxImageHelper.DecodedSize(file) is { } size && TooLargeToLoad(kind, size))
                throw new VBRunTimeException(VBStandardError.OutOfMemoryHResult);
        }
        if (png && kind == FrxImageHelper.FrxBlobKind.Png)
        {
            var decoded = new PanelPicture(file) { Limit = limit };
            if (decoded.bitmap.Value is not null)
                return decoded;
            // RDC reads a PNG cut short by its header (measured, #4967): with its signature and a whole IHDR it is a
            // picture of the size IHDR declares, with no error; cut into IHDR it is 481. What such a picture draws is
            // unmeasured, and here it draws nothing (reasoned). A PNG over the limit is the same: its size and no drawing.
            return PngDeclaredSize(file) is { } declared
                ? new PanelPicture(file) { DeclaredSize = declared, Limit = limit }
                : throw new VBRunTimeException(VBStandardError.InvalidPicture);
        }
        var cursor = kind == FrxImageHelper.FrxBlobKind.Cursor;
        if (cursor && !loadPicture)
            throw new NotImplementedException("Cursor pictures outside LoadPicture are not implemented (#6525)");
        var placeableWmf = file.AsSpan().StartsWith(new byte[] { 0xd7, 0xcd, 0xc6, 0x9a });
        var standardWmf = IsStandardWmf(file);
        var emf = file.Length >= 44 && file.AsSpan().StartsWith(new byte[] { 1, 0, 0, 0 })
            && file.AsSpan(40, 4).SequenceEqual(" EMF"u8);
        if (placeableWmf || standardWmf || emf)
        {
            if (!loadPicture) throw UnmeasuredMetafile();
            if (placeableWmf) return LoadPlaceableWmf(file);
            if (emf) return LoadEmf(file);
            throw new VBRunTimeException(VBStandardError.InvalidPicture);
        }
        if (kind is not (FrxImageHelper.FrxBlobKind.Bitmap or FrxImageHelper.FrxBlobKind.Icon
            or FrxImageHelper.FrxBlobKind.Cursor or FrxImageHelper.FrxBlobKind.Jpeg or FrxImageHelper.FrxBlobKind.Gif))
            throw new VBRunTimeException(VBStandardError.InvalidPicture);
        var saveLayoutUnmeasured = kind == FrxImageHelper.FrxBlobKind.Icon
            && (file.Length < 22 || BitConverter.ToUInt16(file, 4) != 1 || file[6] != 32 || file[7] != 32);
        var hasInvertingPixels = false;
        if (loadPicture && kind is FrxImageHelper.FrxBlobKind.Icon or FrxImageHelper.FrxBlobKind.Cursor)
            file = LoadPictureIcon(file, cursor, out hasInvertingPixels);
        var picture = new PanelPicture(file)
        {
            SaveLayoutUnmeasured = saveLayoutUnmeasured,
            FromCursor = cursor,
            HasInvertingPixels = hasInvertingPixels,
            Limit = limit,
        };
        if (picture.bitmap.Value is not { } bitmap)
            throw SkiaMissing ? new NotImplementedException("Pictures can't be read here, as SkiaSharp didn't load. On Linux it needs libfontconfig1 (#8123)")
                : FrxImageHelper.DecodedSize(file) is { } decoded && PictureLimits.Exceeds(decoded, limit)
                ? new NotImplementedException("A picture this large is not implemented here (#5461)")
                : new NotImplementedException("HexIDE can't read this picture's file (#4882)");
        picture.ControlPictureIdentityMeasured = loadPicture && (kind is FrxImageHelper.FrxBlobKind.Bitmap
            or FrxImageHelper.FrxBlobKind.Icon or FrxImageHelper.FrxBlobKind.Cursor or FrxImageHelper.FrxBlobKind.Jpeg
            || kind == FrxImageHelper.FrxBlobKind.Gif && IsOpaqueSingleFrameGif(file, bitmap));
        return picture;
    }

    private static bool IsOpaqueSingleFrameGif(byte[] file, Bitmap bitmap)
    {
        using var stream = new MemoryStream(file, writable: false);
        using var codec = SKCodec.Create(stream);
        if (codec?.FrameCount != 1) return false;
        if (codec.Info.IsOpaque) return true;
        if (bitmap.Format != PixelFormat.Bgra8888 && bitmap.Format != PixelFormat.Rgba8888) return false;

        // A GIF can declare a transparent index without using it, as the SavePicture fixture does.
        // Check the decoded pixels a row at a time, without decoding or allocating a second bitmap.
        var size = bitmap.PixelSize;
        var row = new byte[size.Width * 4];
        var pin = GCHandle.Alloc(row, GCHandleType.Pinned);
        try
        {
            for (var y = 0; y < size.Height; y++)
            {
                bitmap.CopyPixels(new PixelRect(0, y, size.Width, 1), pin.AddrOfPinnedObject(), row.Length, row.Length);
                for (var alpha = 3; alpha < row.Length; alpha += 4)
                    if (row[alpha] != byte.MaxValue) return false;
            }
            return true;
        }
        finally
        {
            pin.Free();
        }
    }

    private static bool IsStandardWmf(ReadOnlySpan<byte> file) =>
        file.Length >= 4 && file[0] is 1 or 2 && file[1] == 0 && file[2] == 9 && file[3] == 0;

    private static NotImplementedException UnmeasuredMetafile() =>
        new("This metafile picture layout is not implemented (#6526)");

    private static PanelPicture LoadPlaceableWmf(byte[] file)
    {
        if (file.Length < 46 || !IsStandardWmf(file.AsSpan(22))) throw UnmeasuredMetafile();
        var width = BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(10)) - BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(6));
        var height = BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(12)) - BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(8));
        if (width < 0 || height < 0) throw new VBRunTimeException(VBStandardError.InvalidPicture);

        // VB6 SP6 truncates to whole twips before rounding to HiMetric, even for inch zero and a bad checksum
        // (oracle PR #6643, W1–W10 and all 86 shipped WMFs).
        var inch = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(14));
        var unitsPerInch = inch == 0 ? 1440 : inch;
        var widthTwips = width * 1440 / unitsPerInch;
        var heightTwips = height * 1440 / unitsPerInch;
        if (widthTwips == 0 && heightTwips == 0) throw new VBRunTimeException(VBStandardError.InvalidPicture);
        if (widthTwips == 0 || heightTwips == 0)
            throw new NotImplementedException("A WMF with one zero dimension in twips is not implemented (#6526)");
        static int Himetric(int twips) => (int)Math.Round(twips * 2540d / 1440, MidpointRounding.AwayFromZero);
        return new PanelPicture(file) { Metafile = (2, Himetric(widthTwips), Himetric(heightTwips)) };
    }

    private static PanelPicture LoadEmf(byte[] file)
    {
        // PR #6643 measured an 88-byte EMR_HEADER without a description. Only rclFrame gives the size.
        int Read(int offset) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(offset));
        if (file.Length < 108 || Read(4) != 88 || Read(48) != file.Length || Read(60) != 0)
            throw UnmeasuredMetafile();
        var width = (long)Read(32) - Read(24);
        var height = (long)Read(36) - Read(28);
        if (width is < int.MinValue or > int.MaxValue || height is < int.MinValue or > int.MaxValue)
            throw UnmeasuredMetafile();
        return new PanelPicture(file) { Metafile = (4, (int)width, (int)height) };
    }

    // VB6's LoadPicture holds a picture whole at its own depth, and refuses one that needs more than about 1.75 GB before
    // decoding it. That's measured for JPEG, which it holds at 24 bits whatever the file's own depth. A GIF, at 8 bits or
    // fewer, reaches HexIDE's own limit first, which refuses a GIF VB6 loads past 2^30 pixels. BMP, ICO and CUR are
    // unmeasured, so only HexIDE's limit applies to them (#5461, the-largest-picture-loadpicture-loads.md).
    private const long Vb6LoadPictureBytes = 7L << 28;

    internal static bool TooLargeToLoad(FrxImageHelper.FrxBlobKind kind, Avalonia.PixelSize size) =>
        (kind == FrxImageHelper.FrxBlobKind.Jpeg && (size.Width * 24L + 31) / 32 * 4 * size.Height > Vb6LoadPictureBytes)
        || PictureLimits.Exceeds(size, PictureLimits.Run);

    private static int SelectIconEntry(byte[] file, bool cursor)
    {
        // #4623 / #4748: SP6 takes the first 32-by-32 image, or the first image if none is 32-by-32.
        if (file.Length < 6) return -1;
        var count = BitConverter.ToUInt16(file, 4);
        if (count == 0 || file.Length < 6 + count * 16) return -1;
        var selected = -1;
        var truncated = -1;
        for (var entry = 6; entry < 6 + count * 16; entry += 16)
        {
            var length = BitConverter.ToUInt32(file, entry + 8);
            var offset = BitConverter.ToUInt32(file, entry + 12);
            if ((ulong)offset + length > (ulong)file.Length)
            {
                if (!cursor || truncated >= 0 || offset >= file.Length) return -1;
                truncated = entry;
            }
            if (count == 1 || (selected < 0 && file[entry] == 32 && file[entry + 1] == 32))
                selected = entry;
        }
        if (selected < 0) selected = 6;
        return truncated < 0 || truncated == selected ? selected : -1;
    }

    /// <summary>An icon file cut down to the one image VB6 takes from it (#4623, #4748), or null when it can't be read.</summary>
    internal static byte[]? SelectedIcon(byte[] file)
    {
        if (SelectIconEntry(file, cursor: false) is not (>= 0 and var selected)) return null;
        if (BitConverter.ToUInt16(file, 4) == 1) return file;
        var length = (int)BitConverter.ToUInt32(file, selected + 8);
        var start = (int)BitConverter.ToUInt32(file, selected + 12);
        var single = new byte[22 + length];
        file.AsSpan(0, 4).CopyTo(single);
        single[4] = 1;
        file.AsSpan(selected, 12).CopyTo(single.AsSpan(6));
        single[18] = 22;
        file.AsSpan(start, length).CopyTo(single.AsSpan(22));
        return single;
    }

    private static byte[] LoadPictureIcon(byte[] file, bool cursor, out bool hasInvertingPixels)
    {
        hasInvertingPixels = false;
        var selected = SelectIconEntry(file, cursor);
        if (selected < 0) return cursor ? throw UnsupportedCursor() : file;
        var declaredSize = BitConverter.ToUInt32(file, selected + 8);
        var start = (int)BitConverter.ToUInt32(file, selected + 12);
        var size = (int)Math.Min(declaredSize, file.Length - start);
        var image = file.AsSpan(start, size);
        var dib = image.Length >= 40 && BitConverter.ToUInt32(image) == 40;
        // #6478 (oracle PR #6524): a 1-bit cursor draws as an icon of the selected image. The CUR entry's words are
        // hotspot coordinates, so the icon gets its planes and depth from the DIB.
        // #6525 (oracle PR #6642): convert the image to the monochrome pixels VB6 actually draws.
        if (cursor && (!dib || BitConverter.ToUInt16(image[12..]) != 1
            || BitConverter.ToUInt16(image[14..]) is not (1 or 4 or 8 or 24 or 32)
            || BitConverter.ToInt32(image[16..]) != 0))
            throw UnsupportedCursor();
        if (image.StartsWith(new byte[] { 0x89, 0x50, 0x4e, 0x47 }))
            throw new VBRunTimeException(VBStandardError.InvalidPicture);
        if (dib)
        {
            var width = Math.Abs((long)BitConverter.ToInt32(image[4..]));
            var height = Math.Abs((long)BitConverter.ToInt32(image[8..])) / 2;
            var depth = BitConverter.ToUInt16(image[14..]);
            var colours = BitConverter.ToUInt32(image[32..]);
            var palette = (colours != 0 ? colours : depth <= 8 ? 1L << depth : 0) * 4;
            var xor = (width * depth + 31) / 32 * 4 * (decimal)height;
            var and = (width + 31) / 32 * 4 * height;
            if (cursor && (width is < 1 or > 256 || height is < 1 or > 256
                || BitConverter.ToInt32(image[4..]) != width || BitConverter.ToInt32(image[8..]) != 2 * height
                || (depth <= 8 && colours > 1 << depth)))
                throw UnsupportedCursor();
            if (image.Length < 40 + palette + xor + and)
            {
                if (cursor && (depth != 1 || image.Length < 40 + palette)) throw UnsupportedCursor();
                throw new VBRunTimeException(cursor ? VBStandardError.UnexpectedError : VBStandardError.InvalidPicture);
            }
            if (cursor)
            {
                if (size != declaredSize) throw UnsupportedCursor();
                return MonochromeCursorIcon(image, (int)width, (int)height, depth, (int)palette, out hasInvertingPixels);
            }
        }
        if (BitConverter.ToUInt16(file, 4) == 1) return file;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)1);
        writer.Write(file.AsSpan(selected, 12)); writer.Write(22); writer.Write(image);
        return stream.ToArray();
    }

    private static NotImplementedException UnsupportedCursor() => new(UnimplementedCursorImage);

    private static byte[] MonochromeCursorIcon(ReadOnlySpan<byte> image, int width, int height, int depth, int paletteBytes,
        out bool hasInvertingPixels)
    {
        hasInvertingPixels = false;
        var stride = (width * depth + 31) / 32 * 4;
        var maskStride = (width + 31) / 32 * 4;
        var maskSize = maskStride * height;
        var xor = image.Slice(40 + paletteBytes, stride * height);
        var mask = image.Slice(40 + paletteBytes + xor.Length, maskSize);
        var white = depth <= 8 ? NearestWhiteIndex(image.Slice(40, paletteBytes)) : -1;
        var mono = new byte[48 + 2 * maskSize];
        image[..14].CopyTo(mono);
        mono[14] = 1;
        mono.AsSpan(44, 3).Fill(255);
        mask.CopyTo(mono.AsSpan(48 + maskSize));
        for (var y = 0; y < height; y++)
        {
            var row = xor.Slice(y * stride, stride);
            for (var x = 0; x < width; x++)
            {
                if (!IsWhiteCursorPixel(row, x, depth, paletteBytes / 4, white)) continue;
                var offset = y * maskStride + x / 8;
                var bit = (byte)(0x80 >> (x % 8));
                hasInvertingPixels |= (mask[offset] & bit) != 0;
                mono[48 + offset] |= bit;
            }
        }
        return SingleImageIcon(mono);
    }

    private static int NearestWhiteIndex(ReadOnlySpan<byte> palette)
    {
        // Squared RGB distance is reasoned beyond the exact/near whites and red/yellow measured in PR #6642.
        var best = 0;
        var bestDistance = int.MaxValue;
        for (var offset = 0; offset < palette.Length; offset += 4)
        {
            var b = 255 - palette[offset];
            var g = 255 - palette[offset + 1];
            var r = 255 - palette[offset + 2];
            var distance = r * r + g * g + b * b;
            if (distance >= bestDistance) continue;
            best = offset / 4;
            bestDistance = distance;
        }
        return best;
    }

    private static bool IsWhiteCursorPixel(ReadOnlySpan<byte> row, int x, int depth, int paletteCount, int white)
    {
        if (depth <= 8)
        {
            var bitOffset = x * depth;
            var index = (row[bitOffset / 8] >> (8 - depth - bitOffset % 8)) & ((1 << depth) - 1);
            if (index >= paletteCount) throw UnsupportedCursor();
            return index == white;
        }
        var offset = x * (depth / 8);
        return row[offset] == 255 && row[offset + 1] == 255 && row[offset + 2] == 255
            && (depth == 24 || row[offset + 3] == 0);
    }

    internal static PanelPicture FromResourceBitmap(byte[] dib)
    {
        // Only the measured 24-bit BITMAPINFOHEADER layout is supported.
        if (dib.Length < 40 || BitConverter.ToInt32(dib, 0) != 40
            || BitConverter.ToInt16(dib, 12) != 1 || BitConverter.ToInt16(dib, 14) != 24
            || BitConverter.ToInt32(dib, 16) != 0 || BitConverter.ToInt32(dib, 32) != 0)
            throw new NotImplementedException("This resource bitmap layout is unmeasured (#2626)");
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0x4d42);
        writer.Write(14 + dib.Length);
        writer.Write(0);
        writer.Write(54);
        writer.Write(dib);
        // LoadResPicture runs in a program, so it takes the run's limit (#5461).
        return FromFile(stream.ToArray(), limit: PictureLimits.Run);
    }

    internal static PanelPicture FromResourceGroup(byte[] group, bool cursor, Func<ushort, byte[]?> image)
    {
        // #3969: 16/32 groups select 32; 16-only groups stretch to 32 (an-icon-pictures-size-and-the-image-it-draws.md).
        // Without 32 but with a larger image, selecting the largest remains unmeasured.
        static NotImplementedException Unsupported() => new("This resource icon/cursor layout is not implemented (#2626)");
        if (group.Length < 6 || BitConverter.ToUInt16(group, 0) != 0
            || BitConverter.ToUInt16(group, 2) != (cursor ? 2 : 1)) throw Unsupported();
        var count = BitConverter.ToUInt16(group, 4);
        if (count == 0 || group.Length != 6 + count * 14) throw Unsupported();
        var selected = 6;
        int Width(int offset) => cursor ? BitConverter.ToUInt16(group, offset) : group[offset] == 0 ? 256 : group[offset];
        for (var offset = 20; offset < group.Length; offset += 14)
            if (Width(selected) != 32 && (Width(offset) == 32 || Width(offset) > Width(selected))) selected = offset;
        var data = image(BitConverter.ToUInt16(group, selected + 12));
        if (data is null) throw Unsupported();
        if (cursor)
        {
            if (data.Length < 4) throw Unsupported();
            data = data[4..]; // RT_CURSOR stores the hotspot ahead of the DIB.
        }
        if (data.Length < 40 || BitConverter.ToInt32(data, 0) != 40
            || BitConverter.ToUInt16(data, 12) != 1 || BitConverter.ToUInt16(data, 14) != (cursor ? 1 : 32)
            || BitConverter.ToInt32(data, 16) != 0) throw Unsupported();
        var picture = new PanelPicture(SingleImageIcon(data), resourceIcon: true);
        if (picture.bitmap.Value is null) throw Unsupported();
        return picture;
    }

    private static byte[] SingleImageIcon(ReadOnlySpan<byte> data)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)1);
        var width = BitConverter.ToInt32(data[4..]);
        var height = BitConverter.ToInt32(data[8..]) / 2;
        writer.Write((byte)width); writer.Write((byte)height); writer.Write((ushort)0);
        writer.Write(BitConverter.ToUInt16(data[12..])); writer.Write(BitConverter.ToUInt16(data[14..]));
        writer.Write(data.Length); writer.Write(22); writer.Write(data);
        return stream.ToArray();
    }

    // The one place a picture that loads but can't be drawn is refused: before it is drawn, or before an assignment that
    // would draw it replaces the old picture.
    internal void RequireDrawable()
    {
        // How VB6 draws a metafile fitted no rule (oracle PR #6643).
        if (IsMetafile)
            throw new NotImplementedException("Drawing a metafile picture is not implemented (#6526)");
        // The icon decoder doesn't invert the background for AND 1 / XOR 1 (#6662).
        if (HasInvertingPixels) throw UnsupportedCursor();
    }

    internal Bitmap? Bitmap
    {
        get
        {
            RequireDrawable();
            return drawn is null ? bitmap.Value : FrxImageHelper.TryDecodeToAvaloniaBitmap(FileBytes, maxPixels: PictureLimits.Run);
        }
    }

    internal byte[] DrawingBytes
    {
        get
        {
            RequireDrawable();
            return FileBytes;
        }
    }

    internal Avalonia.PixelSize? PixelSize => drawn?.Size ?? bitmap.Value?.PixelSize ?? DeclaredSize;

    /// <param name="png">Whether PNG is read too, which RDCore's <c>LoadPicture</c> does (#4967); see <see cref="FromFile"/>.</param>
    internal static Vb6Value Load(IReadOnlyList<Vb6Value> args, VbFiles files, bool png = false)
    {
        // A size or a colour depth is no Null and no Error value, and one left out further up isn't written (measured, #7995).
        foreach (var number in args.Skip(1).Take(2))
            if (number.IsNull || number.Type == Vb6Value.ValueType.Error && !number.IsMissing)
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
        while (args.Count > 1 && args[^1].IsMissing)
            args = args.Take(args.Count - 1).ToList();
        // Clearing with LoadPicture() keeps an AutoSize PictureBox's dimensions (#922).
        // So does every other way of naming no file: "", vbNullString, vbNullChar, an empty Variant, or no first argument, whatever
        // follows it (measured, #7942).
        var path = args.Count == 0 || args[0].IsMissing || args[0].Type == Vb6Value.ValueType.EmptyVariant ? "" : args[0].Value as string;
        if (path is "" or "\0")
            return new Vb6Value(new PanelPicture([]) { ControlPictureIdentityMeasured = true, EmptyLoadPicture = true });
        if (args.Count == 1 && path is null && (args[0].IsNull || args[0].Type == Vb6Value.ValueType.Object && args[0].Value is null))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (args.Count != 1 || path is null)
            throw new NotImplementedException("LoadPicture with a size, a colour depth or a name that isn't text is not implemented (#992)");
        // Never cut short here: what checks a path and what opens it must see the same one.
        if (path.Contains('\0'))
            throw new NotImplementedException("LoadPicture of a name with a null character in it is not implemented (#992)");
        try
        {
            var fullPath = files.FullPath(path);
            if (Directory.Exists(fullPath))
                throw FileError(VBStandardError.PathFileAccessError);
            return new Vb6Value(FromFile(File.ReadAllBytes(fullPath), loadPicture: true, png: png));
        }
        catch (FileNotFoundException) { throw FileError(VBStandardError.FileNotFound); }
        catch (DirectoryNotFoundException) { throw FileError(VBStandardError.PathNotFound); }
        catch (IOException) { throw new NotImplementedException("LoadPicture file errors are unmeasured (#4882)"); }
        catch (UnauthorizedAccessException) { throw new NotImplementedException("LoadPicture file errors are unmeasured (#4882)"); }

        VBRunTimeException FileError(VBStandardError error) => new(new VBStandardError(error.ErrNo, $"{error.Description}: '{path}'"));
    }

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        value = default;
        if (drawn is not null)
        {
            if (name.Equals("Type", StringComparison.OrdinalIgnoreCase))
                value = new Vb6Value((short)1);
            else if (name.Equals("Width", StringComparison.OrdinalIgnoreCase))
                value = new Vb6Value((long)Math.Round(drawn.Size.Width * 2540d / 96));
            else if (name.Equals("Height", StringComparison.OrdinalIgnoreCase))
                value = new Vb6Value((long)Math.Round(drawn.Size.Height * 2540d / 96));
            else throw new NotImplementedException($"Image.{name} is not implemented (#992)");
            return true;
        }
        if ((EmptyHandleMeasured || AmbientPalette) && FileBytes.Length == 0 && name.Equals("Handle", StringComparison.OrdinalIgnoreCase))
        {
            value = new Vb6Value(0L);
            return true;
        }
        if (AmbientPalette && !name.Equals("Type", StringComparison.OrdinalIgnoreCase))
            throw PaletteMember(name);
        // Empty Type is measured by #3426; native handles remain refused (#2626).
        if (FileBytes.Length == 0 && name.Equals("Type", StringComparison.OrdinalIgnoreCase))
        {
            value = new Vb6Value((short)0);
            return true;
        }
        // The empty picture's extents are Long zero (#992, loadpicture-file-kinds-and-file-errors.md).
        if (FileBytes.Length == 0 && (name.Equals("Width", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Height", StringComparison.OrdinalIgnoreCase)))
        {
            value = new Vb6Value(0L);
            return true;
        }
        if (Metafile is { } metafile)
        {
            if (name.Equals("Type", StringComparison.OrdinalIgnoreCase))
                value = new Vb6Value(metafile.Type);
            else if (name.Equals("Width", StringComparison.OrdinalIgnoreCase))
                value = new Vb6Value((long)metafile.Width);
            else if (name.Equals("Height", StringComparison.OrdinalIgnoreCase))
                value = new Vb6Value((long)metafile.Height);
            else throw new NotImplementedException($"Panel.Picture.{name} is not implemented (#4882)");
            return true;
        }
        if (PixelSize is { } size)
        {
            if (name.Equals("Type", StringComparison.OrdinalIgnoreCase))
                value = new Vb6Value((short)(FrxImageHelper.DetectKind(FileBytes) == FrxImageHelper.FrxBlobKind.Icon ? 3 : 1));
            else if (name.Equals("Width", StringComparison.OrdinalIgnoreCase))
                value = new Vb6Value((long)Math.Round(size.Width * 2540d / 96));
            else if (name.Equals("Height", StringComparison.OrdinalIgnoreCase))
                value = new Vb6Value((long)Math.Round(size.Height * 2540d / 96));
            else throw new NotImplementedException($"Panel.Picture.{name} is not implemented (#4882)");
            return true;
        }
        throw new NotImplementedException($"Panel.Picture.{name} is not implemented (#4882)");
    }

    // Measured (#7699, oracle PR #7721): these three are 438 on the empty Palette. Its other members are unmeasured.
    private static Exception PaletteMember(string name) => name.ToLowerInvariant() is "keeporiginalformat" or "attributes" or "curdc"
        ? new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod)
        : new NotImplementedException($"Ambient.Palette.{name} is not implemented (#7699)");

    public bool TrySetProperty(string name, Vb6Value value) => throw (AmbientPalette ? PaletteMember(name) : new NotImplementedException($"Panel.Picture.{name} is not implemented (#4882)"));
    public void Call(string method, List<Vb6Value> args) => throw (AmbientPalette ? PaletteMember(method) : new NotImplementedException($"Panel.Picture.{method} is not implemented (#4882)"));
}
