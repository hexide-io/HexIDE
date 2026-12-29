using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Media.Imaging;
using HexIDE.Imaging;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using Vector = System.Numerics.Vector;

namespace HexIDE.Runtime.AvaloniaInterop;

// Image and PaintPicture (#992), and a Picture under a drawing: docs/vb6-fidelity-oracle/paintpicture-and-image.md.
internal sealed partial class RuntimeDrawing
{
    private const int SrcCopy = 0xCC;

    private DrawnPicture? image;
    private (Bitmap From, PicturePixels Pixels)? backdrop;

    /// <summary>What shows where nothing is drawn: the Picture, and BackColor round it and through it.</summary>
    internal readonly record struct Ground(int Colour, PicturePixels? Picture)
    {
        internal int At(int x, int y) => Picture is not null && x < Picture.Size.Width && y < Picture.Size.Height
            ? Over(Picture[x, y], Colour) : Colour;

        // A premultiplied colour over an opaque one.
        internal static int Over(int colour, int beneath) => (colour >>> 24) switch
        {
            255 => colour,
            0 => beneath,
            _ => Beneath(colour, beneath),
        };
    }

    // A form's own Picture (#8883), or a UserControl's. It lies at the top left, at its size, and shows through the drawing's bitmap, which
    // is all it has behind its controls. A PictureBox shows its own.
    private readonly bool isForm;
    private bool HasPicture => isForm || owner is VBUserControl;
    private PanelPicture? formPicture;
    private PicturePixels? formPixels;
    private string? savedPictureRefusal;

    private PanelPicture FormPicture() => savedPictureRefusal is null ? formPicture ??= new PanelPicture([])
        : throw new NotImplementedException(savedPictureRefusal);

    /// <summary>The companion file's record of the Picture a form was saved with, or null where it has none or an empty one.</summary>
    internal static byte[]? SavedPicture(ComponentInstance form) =>
        form.UnknownRawProperties.FirstOrDefault(p => p.Name.Equals("Picture", StringComparison.OrdinalIgnoreCase))
            .Records is { Count: 1 } records && records.Values.Single() is { Length: > 12 } record ? record : null;

    private void TakeSavedPicture(ComponentInstance component)
    {
        if (SavedPicture(component) is not { } record) return;
        try
        {
            TakePicture(PanelPicture.FromFile(FrxImageHelper.PicturePayload(record)
                ?? throw new NotImplementedException("its record isn't laid out as a picture's (#8883)"), loadPicture: true));
        }
        catch (Exception e) when (e is VBRunTimeException or NotImplementedException)
        {
            savedPictureRefusal = $"The saved Picture can't be read: {e.Message}";
        }
    }

    private void TakePicture(PanelPicture picture)
    {
        (formPicture, savedPictureRefusal) = (picture, null);
        formPixels = picture.Shown() is { } shown ? PicturePixels.From(shown) : null;
    }

    /// <summary>Gives a form its Picture, which wipes what's drawn and leaves CurrentX and CurrentY (measured). With Set it's the same
    /// object afterwards. The form's own Image is copied first, since what it shows is wiped.</summary>
    internal static void SetFormPicture(Avalonia.Controls.Control owner, PanelPicture picture, bool byReference)
    {
        if (Of(owner) is not { isForm: true } drawing) throw Refused("Picture of this object");
        if (!picture.IsEmpty) picture.RequireDrawable();
        if (!byReference || picture.IsDrawn) picture = picture.Copy();
        BeforePicture(owner);
        drawing.TakePicture(picture);
        drawing.EnsureSurface();
        drawing.Changed();
    }

    // The Picture as it's shown, made once: a program that draws shows its drawing again at every call.
    private (PixelSize Size, double Scale, PicturePixels Of, int[] Data)? pictureShown;

    private int[] PictureShown(PixelSize size, double scale)
    {
        if (pictureShown is { } made && made.Size == size && made.Scale == scale && ReferenceEquals(made.Of, formPixels))
            return made.Data;
        var data = new int[checked(size.Width * size.Height)];
        for (var y = 0; y < size.Height && (int)((y + 0.5) / scale) is var fromY && fromY < formPixels!.Size.Height; y++)
        for (var x = 0; x < size.Width && (int)((x + 0.5) / scale) is var fromX && fromX < formPixels.Size.Width; x++)
            data[y * size.Width + x] = formPixels[fromX, fromY];
        pictureShown = (size, scale, formPixels!, data);
        return data;
    }

    // What's drawn over the Picture, both premultiplied. Where neither has anything, the form's BackColor shows through.
    private static void LayOver(ReadOnlySpan<int> drawn, ReadOnlySpan<int> picture, Span<int> result)
    {
        var x = 0;
        while (x < drawn.Length)
        {
            if (Vector<int>.Count <= drawn.Length - x)
            {
                var colours = new Vector<int>(drawn[x..]);
                var bare = Vector.Equals(colours, Vector<int>.Zero);
                if (Vector.EqualsAll(bare | Vector.Equals(Vector.ShiftRightLogical(colours, 24), new Vector<int>(255)), Vector<int>.AllBitsSet))
                {
                    Vector.ConditionalSelect(bare, new Vector<int>(picture[x..]), colours).CopyTo(result[x..]);
                    x += Vector<int>.Count;
                    continue;
                }
            }
            result[x] = Both(drawn[x], picture[x]);
            x++;
        }

        static int Both(int colour, int beneath)
        {
            var left = 255 - (colour >>> 24);
            int Part(int shift) => (colour >>> shift & 255) + ((beneath >>> shift & 255) * left + 127) / 255;
            return Part(24) << 24 | Part(16) << 16 | Part(8) << 8 | Part(0);
        }
    }

    private Ground GroundNow()
    {
        if (formPixels is not null)
            return new(Background(), formPixels);
        if (owner is not VBPictureBox { Picture: Bitmap shown })
            return new(Background(), null);
        if (backdrop is not { } held || !ReferenceEquals(held.From, shown))
            backdrop = held = (shown, PicturePixels.From(shown));
        return new(Background(), held.Pixels);
    }

    private static int Shown(int[] data, int across, int down, int x, int y, in Ground ground) =>
        Ground.Over(x < across && y < down ? data[y * across + x] : 0, ground.At(x, y));

    /// <summary>The <c>Image</c> of a form or a PictureBox: one picture that goes on showing what's drawn, until the drawing starts
    /// afresh. It has what AutoRedraw keeps, and not what was drawn without.</summary>
    internal static PanelPicture ImageOf(Avalonia.Controls.Control owner)
    {
        var drawing = Of(owner) ?? throw Refused("Image of this object");
        drawing.EnsureSurface();
        drawing.image ??= new DrawnPicture(drawing, drawing.ImageSize());
        return drawing.image.Picture;
    }

    // A form's is the screen's size, and a PictureBox's or a UserControl's the largest it has been (measured, #991, #7123).
    private PixelSize ImageSize()
    {
        if (IsBox)
        {
            RememberSize();
            return new(pictureWidth, pictureHeight);
        }
        if (Avalonia.Controls.TopLevel.GetTopLevel(owner) is not Avalonia.Controls.Window window)
            return new(width, height);
        var screen = FormScreenSize(window);
        return new(Math.Max(1, (int)Math.Floor(screen.Width)), Math.Max(1, (int)Math.Floor(screen.Height)));
    }

    /// <summary>Lets go of the Image: Cls, BackColor, a Picture and a larger box each start another one, and the one a program still has
    /// keeps what it showed (measured).</summary>
    private void LetGoOfImage(bool cleared)
    {
        if (image is null) return;
        image.Keep(keptPixels.LetGo(cleared), keptPixels.Width, keptPixels.Height, GroundNow());
        image = null;
    }

    /// <summary>A PictureBox is given a Picture, which wipes what's drawn and leaves CurrentX and CurrentY (measured).</summary>
    internal static void BeforePicture(Avalonia.Controls.Control owner)
    {
        if (Of(owner) is not { } drawing) return;
        drawing.TakeUpFontTransparent();
        if (drawing.pixels.Data.Length == 0) return;
        drawing.EnsureSurface();
        drawing.LetGoOfImage(cleared: true);
        drawing.RenewRedrawHandle();
        drawing.pixels.Clear();
        drawing.keptPixels.Clear();
        drawing.Changed();
    }

    /// <summary>What a picture a program holds as Image reads: the drawing itself, or what it was when this was let go of.</summary>
    internal sealed class DrawnPicture
    {
        private RuntimeDrawing? drawing;
        private (int[] Data, int Width, int Height, Ground Ground) kept;

        internal DrawnPicture(RuntimeDrawing drawing, PixelSize size)
        {
            (this.drawing, Size) = (drawing, size);
            Picture = new PanelPicture(this);
        }

        internal PixelSize Size { get; }
        internal PanelPicture Picture { get; }

        internal void Keep(int[] data, int width, int height, Ground ground) => (kept, drawing) = ((data, width, height, ground), null);

        internal bool IsLiveOn(RuntimeDrawing other) => ReferenceEquals(drawing, other);

        /// <summary>Reads its pixels as they are now.</summary>
        internal Func<int, int, int> Reader()
        {
            var (data, width, height, ground) = drawing is null ? kept
                : (drawing.keptPixels.Data, drawing.keptPixels.Width, drawing.keptPixels.Height, drawing.GroundNow());
            return (x, y) => Shown(data, width, height, x, y, ground);
        }

        /// <summary>The picture as a file: a copy, which no later drawing changes.</summary>
        internal byte[] File() => PictureWriter.FromPixels(Size, Reader());
    }

    private void PaintPicture(IReadOnlyList<Vb6Value> args)
    {
        // Measured: the place's Y is looked at before its X, and there Null is "Invalid use of Null" and an argument left out further up a type
        // mismatch. In all the others Null is the type mismatch, and one left out counts as not written.
        for (var i = 2; i > 0; i--)
            if (args[i].Type == Vb6Value.ValueType.Null || args[i].IsMissing && !args[i].IsBlank)
                throw new VBRunTimeException(args[i].IsMissing ? VBStandardError.TypeMismatch : VBStandardError.InvalidUseOfNull);
        if (args.Skip(3).Any(arg => arg.Type == Vb6Value.ValueType.Null))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (args[0].IsBlank)
            throw new VBRunTimeException(VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        bool Given(int index) => args.Count > index && !args[index].IsMissing;
        int Place(int index, bool vertical) => Given(index) ? PointPixel(args[index], vertical) : 0;
        int? Length(int index, bool vertical) => !Given(index) ? null : DrawingState.Whole(
            Convert.ToSingle(VbNumeric.CoerceOnStore(args[index], Vb6Value.ValueType.Single, null).Value)
            * Scale.TwipsPerUnit(vertical) / VBScaleModeExtensions.PixelToTwips);

        var picture = PictureIn(args[0]);
        var (left, top) = (Place(1, false), Place(2, true));
        var (across, down) = (Length(3, false), Length(4, true));
        var (fromX, fromY) = (Place(5, false), Place(6, true));
        var (takenX, takenY) = (Length(7, false), Length(8, true));
        // Only one byte of the operation counts: what each combination of brush, source and what's there gives (measured).
        int? operation = Given(9)
            ? (int)(Convert.ToInt64(VbNumeric.CoerceOnStore(args[9], Vb6Value.ValueType.Long, null).Value) >> 16) & 0xFF : null;

        EnsureSurface();
        var (size, read, icon) = picture.ForPainting();
        if (icon && operation is not null)
            throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
        var columns = PictureStretch.Along(left, across, fromX, takenX, size.Width, width);
        var rows = PictureStretch.Along(top, down, fromY, takenY, size.Height, height);
        // A picture that's being drawn on can't be read from as well, so its own Image paints nothing (measured).
        if (columns is null || rows is null || autoRedraw && picture.IsImageOf(this))
            return;

        var how = operation ?? SrcCopy;
        var brush = 0;
        if (how >> 4 != (how & 15))
        {
            // With FillStyle 1 there's no brush, and an operation that needs one does nothing (measured).
            if (state.FillStyle == 1) return;
            if (state.FillStyle != 0) throw Refused("PaintPicture with a hatched FillStyle");
            brush = MethodColor(new Vb6Value((long)state.FillColor.ToOle()));
        }
        var ground = GroundNow();
        for (var row = 0; row < rows.From.Length; row++)
        {
            if (rows.From[row] is not (>= 0 and var sourceY)) continue;
            var y = rows.First + row;
            for (var column = 0; column < columns.From.Length; column++)
            {
                if (columns.From[column] is not (>= 0 and var sourceX)) continue;
                var x = columns.First + column;
                var colour = read(sourceX, sourceY);
                if (icon && colour >>> 24 == 0) continue;
                if (icon && colour >>> 24 != 255)
                    colour = Ground.Over(colour, PixelNow(x, y, ground));
                else if (how != SrcCopy)
                    colour = Combined(how, brush, colour, PixelNow(x, y, ground));
                Put(x, y, unchecked((int)0xFF000000) | colour);
            }
        }
        Changed();
    }

    private static PanelPicture PictureIn(Vb6Value value)
    {
        // A PictureBox or an Image stands for its Picture (measured).
        if (value.Value is VBPictureBox or VBImage)
            AvaloniaInteroperability.TryGet((Avalonia.Controls.Control)value.Value, VBProperties.PictureProperty, out value);
        return value.Value switch
        {
            PanelPicture picture => picture,
            null when value.Type == Vb6Value.ValueType.Object =>
                throw new VBRunTimeException(VBStandardError.ObjectVariableOrWithBlockVariableNotSet),
            ImageListPictureObject => throw Refused("PaintPicture of this object"),
            // A form as the picture gives this (measured), and any other object that isn't one is taken to do the same.
            VbObject => throw new VBRunTimeException(VBStandardError.InvalidPicture),
            _ => throw new VBRunTimeException(VBStandardError.TypeMismatch),
        };
    }

    private int PixelNow(int x, int y, in Ground ground)
    {
        var layer = autoRedraw ? keptPixels : pixels;
        return Shown(layer.Data, layer.Width, layer.Height, x, y, ground);
    }

    // Windows' ternary raster operation on a colour: bit n of the operation is the result where brush, source and target make up n.
    private static int Combined(int operation, int brush, int source, int target)
    {
        var result = 0;
        for (var n = 0; n < 8; n++)
            if ((operation >> n & 1) != 0)
                result |= ((n & 4) != 0 ? brush : ~brush) & ((n & 2) != 0 ? source : ~source) & ((n & 1) != 0 ? target : ~target);
        return result;
    }
}

/// <summary>Which column of the source each column of the target takes, or row of row, or -1: the picking <c>PaintPicture</c> does along
/// one side. Fitted to VB6 SP6 on 276 calls, and right on 160 random ones made afterwards (paintpicture-and-image.md).</summary>
internal sealed record PictureStretch(int First, int[] From)
{
    /// <param name="to">Where the target begins.</param>
    /// <param name="across">How long it is, mirrored where it's negative, or null for as long as what's taken.</param>
    /// <param name="from">Where the source begins.</param>
    /// <param name="taken">How much of it, mirrored where it's negative, or null for the rest.</param>
    /// <param name="size">The picture's own size.</param>
    /// <param name="extent">Up to where the target can be drawn on.</param>
    /// <returns>Null where nothing is drawn.</returns>
    /// <exception cref="VBRunTimeException">Nothing is left to stretch or to stretch to.</exception>
    internal static PictureStretch? Along(long to, long? across, long from, long? taken, int size, int extent)
    {
        var source = taken ?? size - from;
        var target = across ?? source;
        var (whole, part) = (target, source);
        long Trimmed(long cut) => part == 0 ? 0 : RoundHalfEven((Int128)whole * cut, part);
        static VBRunTimeException Nothing() => new(VBStandardError.InvalidProcedureCall);
        if (target == 0 || source == 0) throw Nothing();

        // What lies outside the picture is cut off at the start and at the end, and the target's edges move with it, to whole pixels.
        var near = source > 0 ? 0 : size;
        if (source > 0 ? from < 0 : from > size)
        {
            var cut = Trimmed(near - from);
            (to, target, source, from) = (to + cut, target - cut, source - (near - from), near);
            if (target == 0 || source == 0) throw Nothing();
        }
        var end = Math.Clamp(from + source, 0, size);
        if (end != from + source)
        {
            (target, source) = (target - Trimmed(from + source - end), end - from);
            if (target == 0 || source == 0) throw Nothing();
        }

        // A mirrored run goes from its first pixel down, so both runs are taken from their low end here.
        var (length, count) = (Math.Abs(target), Math.Abs(source));
        var low = target > 0 ? to : to - length + 1;
        var lowest = source > 0 ? from : from - count + 1;
        var mirrored = target < 0 != source < 0;
        var highest = Math.Min(lowest + count - 1, size - 1);
        var first = Math.Max(low, 0);
        var last = Math.Min(low + length, extent);
        if (first >= last) return null;
        var picked = new int[last - first];
        for (var i = 0; i < picked.Length; i++)
        {
            // Each pixel shows the source under its middle.
            var step = (long)((2 * (Int128)(first - low + i) + 1) * count / (2 * length));
            var pixel = mirrored ? highest - step : lowest + step;
            picked[i] = pixel >= Math.Max(lowest, 0) && pixel < size ? (int)pixel : -1;
        }
        return new PictureStretch((int)first, picked);
    }

    private static long RoundHalfEven(Int128 number, Int128 by)
    {
        if (by < 0) (number, by) = (-number, -by);
        var floor = number / by;
        if (number % by < 0) floor--;
        var twice = 2 * (number - floor * by);
        return (long)(twice > by || twice == by && floor % 2 != 0 ? floor + 1 : floor);
    }
}
