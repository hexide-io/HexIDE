using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Printing;

namespace HexIDE.Runtime.AvaloniaInterop;

// #988: docs/vb6-fidelity-oracle/the-drawing-methods-line-pset-circle-cls-and-point.md and the coordinate-system page.
// State belongs to the running object, not the designer. There are two pictures: what the window shows, and what AutoRedraw keeps, which
// Image reads. A smaller box, AutoRedraw off and what's drawn while it's off leave the kept one alone: what-is-kept-of-a-drawing.md.
internal sealed partial class RuntimeDrawing
{
    private static readonly ConditionalWeakTable<Control, RuntimeDrawing> drawings = new();
    private readonly DrawingHandles handles;
    private readonly int windowHandle;
    private int redrawHandle;
    private readonly Control owner;
    private readonly Canvas host;
    private readonly DrawingState state;
    private readonly IBasicStandardLibrary? standardLibrary;
    private bool autoRedraw;
    private readonly PixelBuffer pixels = new();
    private readonly PixelBuffer keptPixels = new();
    private int pictureWidth, pictureHeight;
    private int width, height;
    private int bitmapWidth, bitmapHeight;
    private WriteableBitmap? bitmap;
    private bool dirty;
    private bool drawnOn; // FontTransparent counts at once until something is drawn (measured).
    private bool keptUnshown; // Something was drawn with AutoRedraw on, and no event has run since.

    private RuntimeDrawing(Control owner, Canvas host, ComponentInstance component, DrawingHandles handles)
    {
        this.owner = owner;
        this.handles = handles;
        windowHandle = handles.Issue(this);
        this.host = host;
        isForm = owner is not (VBPictureBox or VBUserControl) && component.BaseClass is FormComponentClass and not MDIFormRootClass;
        if (isForm && FormRoot.View(owner)?.Context is { } context)
            standardLibrary = context.Program?.StandardLibrary ?? context.StandardLibrary;
        state = new DrawingState(owner,
            VBLoader.RawNumber(component, "DrawWidth") ?? 1,
            VBLoader.RawNumber(component, "DrawStyle") ?? 0,
            VBLoader.RawNumber(component, "DrawMode") ?? 13,
            VBLoader.RawNumber(component, "FillStyle") ?? (int)component.GetPropertyOrDefault(VBProperties.FillStyleProperty),
            SavedFillColor(component), (VBLoader.RawDouble(component, "FontTransparent") ?? -1) != 0);
        state.GoToStart();
        autoRedraw = VBLoader.RawDouble(component, "AutoRedraw") is { } savedAuto
            ? savedAuto != 0 : component.GetPropertyOrDefault(VBProperties.AutoRedrawProperty);
        if (autoRedraw) redrawHandle = handles.Issue(this);
        if (HasPicture) TakeSavedPicture(component);
        TakeUpFontTransparent();
        drawings.Add(owner, this);
        drawings.Add(host, this);
        if (owner is VBPictureBox picture)
        {
            if (autoRedraw) RememberSize();
            picture.PropertyChanged += (_, e) =>
            {
                if (autoRedraw && (e.Property == Layoutable.WidthProperty || e.Property == Layoutable.HeightProperty
                    || e.Property == VBPictureBox.ClientInsetProperty))
                    RememberSize();
            };
        }
        owner.SizeChanged += (_, _) => Republish();
        host.DetachedFromVisualTree += (_, _) =>
        {
            host.Background = Brushes.Transparent;
            bitmap?.Dispose();
            bitmap = null;
            CloseFont();
        };
        host.AttachedToVisualTree += (_, _) => Republish();
    }

    private static VBColor SavedFillColor(ComponentInstance component)
    {
        foreach (var property in component.UnknownRawProperties)
        {
            if (!property.Name.Equals("FillColor", StringComparison.OrdinalIgnoreCase) || property.Lines.Count == 0) continue;
            var line = property.Lines[0];
            if (VBColor.TryParse(line[(line.IndexOf('=') + 1)..].Trim(), out var colour)) return colour;
            if (VBLoader.RawDouble(component, "FillColor") is { } saved && double.IsFinite(saved)
                && saved == Math.Truncate(saved) && saved >= int.MinValue && saved <= int.MaxValue
                && VBColor.TryParse($"&H{unchecked((uint)(long)saved):X8}&", out var numberColour))
                return numberColour;
            throw Refused("Saved FillColor without a representable colour");
        }
        return component.GetPropertyOrDefault(VBProperties.FillColorProperty);
    }

    internal static void Initialize(Control owner, Canvas host, ComponentInstance component, DrawingHandles handles) =>
        _ = new RuntimeDrawing(owner, host, component, handles);

    internal static RuntimeDrawing? Of(Control owner) => drawings.TryGetValue(owner, out var drawing) ? drawing : null;

    private RuntimeScale Scale => RuntimeScale.Of(owner)!;

    internal static bool TryGet(Control owner, string name, out Vb6Value value)
    {
        value = default;
        if (Of(owner) is not { } drawing) return false;
        switch (name.ToUpperInvariant())
        {
            case "PICTURE" when drawing.HasPicture:
                value = new Vb6Value(drawing.FormPicture());
                return true;
            case "HDC":
                drawing.EnsureSurface();
                value = new Vb6Value((long)(drawing.autoRedraw ? drawing.redrawHandle : drawing.windowHandle));
                return true;
            case "AUTOREDRAW": value = new Vb6Value(drawing.autoRedraw); return true;
            case "IMAGE": value = new Vb6Value(ImageOf(owner)); return true;
            default: return drawing.state.TryGet(name, out value);
        }
    }

    internal static bool TrySet(Control owner, string name, Vb6Value value)
    {
        if (Of(owner) is not { } drawing) return false;
        switch (name.ToUpperInvariant())
        {
            case "HDC" when owner is VBUserControl: return false;
            case "IMAGE":
                throw new VBRunTimeException(new VBStandardError(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty.ErrNo,
                    "'Image' property is read-only"));
            case "HDC": throw new NotImplementedException("Assigning PictureBox.hDC is unmeasured and not implemented (#4915)");
            case "AUTOREDRAW":
                var enabled = (bool)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Boolean, null).Value!;
                if (enabled != drawing.autoRedraw)
                {
                    drawing.EnsureSurface();
                    drawing.handles.Retire(drawing.redrawHandle);
                    drawing.autoRedraw = enabled;
                    // Off, a UserControl has a Paint only where a drawing still waits to be shown (measured). With one each time, a Paint that
                    // says AutoRedraw = False painted without end (#9267).
                    if (!enabled && drawing.keptUnshown)
                        (owner as VBUserControl)?.PaintOverKept();
                    drawing.keptUnshown = false;
                    if (enabled)
                    {
                        // What was drawn while it was off stays in the window until its next repaint, and isn't kept (measured).
                        drawing.TakeUpFontTransparent();
                        if (drawing.IsBox) drawing.RememberSize();
                        drawing.redrawHandle = drawing.handles.Issue(drawing);
                    }
                }
                return true;
            case "BACKCOLOR" when drawing.isForm || owner is VBPictureBox:
                drawing.ChangeBackColor(value, () => AvaloniaInteroperability.TrySet(owner, VBProperties.BackColorProperty, value));
                return true;
            case "FONTTRANSPARENT" when !drawing.drawnOn:
                drawing.state.TrySet(name, value);
                drawing.TakeUpFontTransparent();
                return true;
            default: return drawing.state.TrySet(name, value);
        }
    }

    /// <summary>A new BackColor wipes what's drawn, with AutoRedraw on or off, and the kept picture with it. It leaves CurrentX, and a
    /// Picture shows again. A PictureBox's drawing goes at every assignment. A form's stays when it's given the number it has. One that VB6
    /// refuses is error 380, and the drawing stays (#7862, measured).</summary>
    internal void ChangeBackColor(Vb6Value value, Action assign)
    {
        var number = unchecked((int)AvaloniaInteroperability.OleColor(value));
        if (owner is not VBPictureBox && unchecked((int)AvaloniaInteroperability.OleColor(Read(VBProperties.BackColorProperty))) == number)
            return;
        Wipe(assign);
    }

    internal void Wipe(Action assign)
    {
        LetGoOfImage(cleared: true);
        assign();
        TakeUpFontTransparent();
        if (pixels.Data.Length == 0) return;
        EnsureSurface();
        pixels.Clear();
        keptPixels.Clear();
        Changed();
    }

    internal static bool IsMethod(string name) => name.Equals("Cls", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Point", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Refresh", StringComparison.OrdinalIgnoreCase)
        || name.Equals("PaintPicture", StringComparison.OrdinalIgnoreCase)
        || IsMeasure(name);

    internal static Vb6Value Call(Control owner, string name, IReadOnlyList<Vb6Value> args)
    {
        var drawing = Of(owner) ?? throw Refused(name + " on this object");
        if (IsMeasure(name))
            return drawing.MeasureText(name, args);
        if (name.Equals("Refresh", StringComparison.OrdinalIgnoreCase) && args.Count == 0)
        {
            drawing.EnsureSurface();
            drawing.ShowKept();
            drawing.Changed();
            RuntimePaint.Raise(owner);
            return Vb6Value.Nothing;
        }
        if (name.Equals("Cls", StringComparison.OrdinalIgnoreCase) && args.Count == 0)
        {
            drawing.EnsureSurface();
            drawing.RenewRedrawHandle();
            drawing.TakeUpFontTransparent();
            // Without AutoRedraw the window shows what's kept again, and the Image stays (measured).
            if (drawing.autoRedraw)
            {
                drawing.LetGoOfImage(cleared: true);
                drawing.keptPixels.Clear();
            }
            drawing.ShowKept();
            drawing.state.GoToStart();
            drawing.Changed();
            return Vb6Value.Nothing;
        }
        if (name.Equals("PaintPicture", StringComparison.OrdinalIgnoreCase))
        {
            // Late-bound, too few or too many are this (measured). Early-bound, VB6 doesn't build it.
            if (args.Count is < 3 or > 10)
                throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
            drawing.PaintPicture(args);
            return Vb6Value.Nothing;
        }
        if (name.Equals("Point", StringComparison.OrdinalIgnoreCase) && args.Count == 2)
        {
            var x = drawing.PointPixel(args[0], false);
            var y = drawing.PointPixel(args[1], true);
            drawing.EnsureSurface();
            return new Vb6Value((long)(x < 0 || y < 0 || x >= drawing.width || y >= drawing.height
                ? -1 : ToOle(drawing.ReadPixel(x, y))));
        }
        throw Refused(name + " with this argument count");
    }

    private int PointPixel(Vb6Value value, bool vertical)
    {
        var number = Convert.ToSingle(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Single, null).Value);
        var twips = (number - Scale.Origin(vertical)) * Scale.TwipsPerUnit(vertical);
        DrawingState.Whole(twips); // The measured overflow applies to Point too, without rounding it before conversion.
        return DrawingState.Whole(twips / VBScaleModeExtensions.PixelToTwips);
    }

    internal static NotImplementedException Refused(string what) => new(what + " is not implemented (#988)");

    private int Background() => PropertyColor(VBProperties.BackColorProperty);
    private int Foreground() => PropertyColor(VBProperties.ForeColorProperty);
    private int PropertyColor(PropertyClass property) => MethodColor(Read(property));
    private Vb6Value Read(PropertyClass property) => owner is VBUserControl control ? control.ReadOwn(property.Name)
        : AvaloniaInteroperability.TryGet(owner, property, out var value) ? value : throw Refused(property.Name);

    private static int MethodColor(Vb6Value value)
    {
        var number = Convert.ToInt64(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Long, null).Value);
        var bits = unchecked((uint)number);
        if ((bits >> 24) == 0x80)
        {
            var colour = VBColor.FromOle(number);
            if (colour.ToBrush() is ISolidColorBrush brush)
                return unchecked((int)0xFF000000) | brush.Color.R << 16 | brush.Color.G << 8 | brush.Color.B;
            throw Refused("Drawing with this system colour");
        }
        return unchecked((int)0xFF000000) | (int)((bits & 255) << 16 | bits & 0xFF00 | (bits >> 16 & 255));
    }

    private static int ToOle(int argb) => (argb >> 16 & 255) | (argb & 0xFF00) | (argb & 255) << 16;

    // A letter's edge covers a part of its pixel, and what's beneath shows through the rest: the Picture, or the background.
    private int ReadPixel(int x, int y) => PixelNow(x, y, GroundNow());

    private void Put(int x, int y, int colour)
    {
        if (x < 0 || y < 0 || x >= width || y >= height) return;
        drawnOn = true;
        if (x < pixels.Width && y < pixels.Height) pixels[x, y] = colour;
        if (!autoRedraw) return;
        GrowKept(x, y);
        keptPixels[x, y] = colour;
    }

    private void GrowKept(int x, int y)
    {
        if (x < keptPixels.Width && y < keptPixels.Height) return;
        var w = x < keptPixels.Width ? keptPixels.Width : Math.Min(width, Math.Max(x + 1, keptPixels.Width * 2));
        var h = y < keptPixels.Height ? keptPixels.Height : Math.Min(height, Math.Max(y + 1, keptPixels.Height * 2));
        keptPixels.Resize(w, h);
    }

    private static (int Width, int Height) PictureClient(VBPictureBox box) =>
        ((int)Math.Max(0, RuntimeScale.PictureClientPixels(box, false)),
            (int)Math.Max(0, RuntimeScale.PictureClientPixels(box, true)));

    // A UserControl draws and keeps as a PictureBox does (measured).
    private bool IsBox => owner is VBPictureBox or VBUserControl;

    private (int Width, int Height) BoxClient() => owner is VBUserControl control
        ? ((int)Math.Max(0, control.OwnSize.Width - 2 * control.ClientInset), (int)Math.Max(0, control.OwnSize.Height - 2 * control.ClientInset))
        : PictureClient((VBPictureBox)owner);

    /// <summary>A UserControl has taken another size, perhaps one of several before anything is laid out.</summary>
    internal void Resized()
    {
        if (autoRedraw) RememberSize();
    }

    private void RememberSize()
    {
        var (w, h) = BoxClient();
        pictureWidth = Math.Max(pictureWidth, w);
        pictureHeight = Math.Max(pictureHeight, h);
    }

    // What AutoRedraw keeps has the screen's size on a form, and on a PictureBox or a UserControl the largest it has been.
    private (int Width, int Height) KeptSize(int clientWidth, int clientHeight)
    {
        if (IsBox)
        {
            RememberSize();
            return (pictureWidth, pictureHeight);
        }
        if (!isForm || TopLevel.GetTopLevel(owner) is not Window window)
            return (clientWidth, clientHeight);
        var screen = FormScreenSize(window);
        return (Math.Max(clientWidth, (int)Math.Floor(screen.Width)), Math.Max(clientHeight, (int)Math.Floor(screen.Height)));
    }

    private Size FormScreenSize(Window window)
    {
        try
        {
            if (standardLibrary?.Display is { } display) return display.Size;
        }
        catch (NotImplementedException)
        {
            // A host without Screen can still draw against its runtime window.
        }
        return AvaloniaDisplay.PrimarySize(((TopLevel)window).Screens) ?? default;
    }

    private void EnsureSurface()
    {
        var (clientWidth, clientHeight) = owner switch
        {
            VBPictureBox box => (box.Width - box.ClientInset.Left - box.ClientInset.Right,
                box.Height - box.ClientInset.Top - box.ClientInset.Bottom),
            VBUserControl control => (Math.Max(0, control.OwnSize.Width - 2 * control.ClientInset), Math.Max(0, control.OwnSize.Height - 2 * control.ClientInset)),
            Window window => (ControlPositions.ClientPixels(window, false), ControlPositions.ClientPixels(window, true)),
            MdiChildFrame { DrawingClientSize: var client } => (Math.Floor(client.Width), Math.Floor(client.Height)),
            _ => throw new InvalidOperationException($"Unsupported owner type {owner.GetType().FullName} for a drawing surface."),
        };
        var w = Math.Max(1, (int)Math.Ceiling(clientWidth) + 1);
        var h = Math.Max(1, (int)Math.Ceiling(clientHeight) + 1);
        (bitmapWidth, bitmapHeight) = (width, height) = (w, h);
        if (autoRedraw)
        {
            // The kept picture has its own bounds. Publish only the part the client can show.
            (bitmapWidth, bitmapHeight) = IsBox ? BoxClient() : (w - 1, h - 1);
            (width, height) = KeptSize(bitmapWidth, bitmapHeight);
            keptPixels.Resize(Math.Max(keptPixels.Width, bitmapWidth), Math.Max(keptPixels.Height, bitmapHeight));
        }
        // Before the first mark on a larger one: the picture a program already has as its Image keeps the size it had.
        if (image is not null && image.Size != ImageSize())
            LetGoOfImage(cleared: false);
        if (pixels.Width == w && pixels.Height == h) return;
        pixels.Resize(w, h, keptPixels); // What wasn't in the window shows what's kept (measured).
        dirty = true;
        RenewRedrawHandle();
    }

    /// <summary>A form that has unloaded, or a control that's taken out, gives back what it and everything in it was drawn with: its old
    /// window can outlive it. An Image that a program still has keeps its own.</summary>
    internal static void Release(Control gone)
    {
        foreach (var control in gone.GetSelfAndLogicalDescendants().OfType<Control>().ToList())
            if (Of(control) is { } drawing && ReferenceEquals(drawing.owner, control))
                drawing.Release();
    }

    private void Release()
    {
        LetGoOfImage(cleared: true);
        handles.Retire(windowHandle);
        handles.Retire(redrawHandle);
        pixels.Drop();
        keptPixels.Drop();
        (formPicture, formPixels, pictureShown, backdrop) = (null, null, null, null);
        (bitmapWidth, bitmapHeight, dirty) = (0, 0, false);
    }

    // Zero is a pixel with nothing drawn on it. The background shows there, and so does a Picture, which Cls keeps (measured).
    private void ShowKept()
    {
        pixels.Clear();
        pixels.CopyFrom(keptPixels, pixels.Width, pixels.Height);
    }

    private sealed class PixelBuffer
    {
        internal int Width { get; private set; }
        internal int Height { get; private set; }
        internal int[] Data { get; private set; } = [];

        /// <summary>The same picture at the screen's own scale, for what's shown: from the first text on it until it's cleared, on a display
        /// at another scale than 100%. A program reads the one above, whose pixels are VB6's.</summary>
        internal int[]? Sharp { get; private set; }
        internal double SharpScale { get; private set; } = 1;
        internal int SharpWidth => Edge(Width);
        internal int SharpHeight => Edge(Height);

        internal int this[int x, int y]
        {
            get => Data[y * Width + x];
            set
            {
                Data[y * Width + x] = value;
                if (Sharp is not null) Enlarge(x, y, value);
            }
        }

        // The first of the sharp picture's pixels that show pixel n, as enlarging without smoothing picks them.
        internal int Edge(int n) => (int)Math.Ceiling(n * SharpScale - 0.5);

        private void Enlarge(int x, int y, int value)
        {
            var (left, across) = (Edge(x), Edge(x + 1) - Edge(x));
            for (var row = Edge(y); row < Edge(y + 1); row++)
                Array.Fill(Sharp!, value, row * SharpWidth + left, across);
        }

        /// <summary>Lays a colour over a pixel: in this picture alone where the sharp one gets the letter in its own way.</summary>
        internal void Blend(int x, int y, int colour, int coverage, bool alone)
        {
            var value = Over(this[x, y], colour, coverage);
            if (alone) Data[y * Width + x] = value;
            else this[x, y] = value;
        }

        internal void BlendSharp(TextMask mask, int left, int top, int colour)
        {
            for (var row = Math.Max(0, -top); row < mask.Height && top + row < SharpHeight; row++)
            for (var column = Math.Max(0, -left); column < mask.Width && left + column < SharpWidth; column++)
            {
                ref var pixel = ref Sharp![(top + row) * SharpWidth + left + column];
                pixel = Over(pixel, colour, mask.Coverage[row * mask.Width + column]);
            }
        }

        internal void Sharpen(double scale)
        {
            if (Sharp is not null) return;
            SharpScale = scale;
            Sharp = new int[checked(SharpWidth * SharpHeight)];
            EnlargeAll(Width, Height);
        }

        private void EnlargeAll(int width, int height)
        {
            for (var y = 0; y < Math.Min(height, Height); y++)
            for (var x = 0; x < Math.Min(width, Width); x++)
                Enlarge(x, y, Data[y * Width + x]);
        }

        internal void Clear()
        {
            Array.Clear(Data);
            Sharp = null;
        }

        /// <summary>Hands its pixels over to somebody who keeps them, and goes on with others: the same, or none drawn on yet.</summary>
        internal int[] LetGo(bool cleared)
        {
            var data = Data;
            Data = cleared ? new int[data.Length] : (int[])data.Clone();
            if (cleared) Sharp = null;
            return data;
        }

        internal void Drop() => (Data, Width, Height, Sharp) = ([], 0, 0, null);

        /// <param name="behind">What the part that's new shows, or null for nothing.</param>
        internal void Resize(int width, int height, PixelBuffer? behind = null)
        {
            if (width == Width && height == Height) return;
            var (data, sharp, oldWidth, oldHeight, sharpWidth, sharpHeight) = (Data, Sharp, Width, Height, SharpWidth, SharpHeight);
            (Data, Width, Height) = (new int[checked(width * height)], width, height);
            if (sharp is not null) Sharp = new int[checked(SharpWidth * SharpHeight)];
            if (behind is not null) CopyFrom(behind, width, height);
            CopyRows(data, oldWidth, oldHeight, Data, width, height, width, height);
            if (sharp is not null) CopyRows(sharp, sharpWidth, sharpHeight, Sharp!, SharpWidth, SharpHeight, SharpWidth, SharpHeight);
            else if (Sharp is not null) EnlargeAll(Math.Min(width, oldWidth), Math.Min(height, oldHeight));
        }

        internal void CopyFrom(PixelBuffer source, int width, int height)
        {
            CopyRows(source.Data, source.Width, source.Height, Data, Width, Height, width, height);
            if (source.Sharp is not null && Sharp is null)
                Sharpen(source.SharpScale);
            if (source.Sharp is not null && source.SharpScale == SharpScale)
                CopyRows(source.Sharp, source.SharpWidth, source.SharpHeight, Sharp!, SharpWidth, SharpHeight, Edge(width), Edge(height));
            else if (Sharp is not null)
                EnlargeAll(Math.Min(width, source.Width), Math.Min(height, source.Height));
        }

        private static void CopyRows(int[] source, int sourceWidth, int sourceHeight, int[] destination,
            int destinationWidth, int destinationHeight, int width, int height)
        {
            var columns = Math.Min(width, Math.Min(sourceWidth, destinationWidth));
            var rows = Math.Min(height, Math.Min(sourceHeight, destinationHeight));
            for (var y = 0; y < rows; y++)
                Array.Copy(source, y * sourceWidth, destination, y * destinationWidth, columns);
        }
    }

    private void RenewRedrawHandle()
    {
        if (!autoRedraw) return;
        handles.Retire(redrawHandle);
        redrawHandle = handles.Issue(this);
    }

    internal bool HasHandle(int handle)
    {
        EnsureSurface();
        return handle == (autoRedraw ? redrawHandle : windowHandle);
    }

    internal void DrawImage(ImageListPictureObject picture, VBImageList list, int xTwips, int yTwips, int style, int backColor)
    {
        EnsureSurface();
        var left = DrawingState.Whole((double)xTwips / VBScaleModeExtensions.PixelToTwips);
        var top = DrawingState.Whole((double)yTwips / VBScaleModeExtensions.PixelToTwips);
        using var image = ToolbarImage.Decode(picture, list, VBProps.GetPictureLimit(owner))
            ?? throw new NotImplementedException("ListImage.Draw of a picture this large is not implemented (#5461)");
        using var buffer = image.Lock();
        if (buffer.Format != PixelFormat.Bgra8888 && buffer.Format != PixelFormat.Rgba8888)
            throw new NotImplementedException("ListImage.Draw with this pixel format is not implemented (#4915)");
        var bytes = new byte[buffer.RowBytes * buffer.Size.Height];
        Marshal.Copy(buffer.Address, bytes, 0, bytes.Length);
        var red = buffer.Format == PixelFormat.Bgra8888 ? 2 : 0;
        var background = MethodColor(new Vb6Value((long)backColor));
        var highlight = MethodColor(new Vb6Value(unchecked((long)(int)0x8000000D)));
        for (var y = 0; y < list.ImageHeight; y++)
        for (var x = 0; x < list.ImageWidth; x++)
        {
            var sourceX = x * buffer.Size.Width / list.ImageWidth;
            var sourceY = y * buffer.Size.Height / list.ImageHeight;
            var offset = sourceY * buffer.RowBytes + sourceX * 4;
            var masked = bytes[offset + 3] == 0;
            if (masked && style == 1) continue;
            var colour = masked ? background : style >= 2 && (x + y) % 2 == 0 ? highlight
                : unchecked((int)0xFF000000) | bytes[offset + red] << 16 | bytes[offset + 1] << 8 | bytes[offset + 2 - red];
            Put(left + x, top + y, colour);
        }
        Changed();
    }

    internal bool AutoRedraw => autoRedraw;

    // Many statements can draw before the window is drawn again, and showing the picture copies all of it. So it's copied once, when the
    // thread is free: a program that runs gives it up now and then, and this comes before the program's own next statement (#8268).
    private bool publishing;

    private void Changed()
    {
        dirty = true;
        keptUnshown |= autoRedraw;
        if (publishing) return;
        publishing = true;
        Dispatcher.UIThread.Post(() =>
        {
            publishing = keptUnshown = false;
            if (dirty && host.IsAttachedToVisualTree()) Publish();
        }, DispatcherPriority.Render);
    }

    private void Republish()
    {
        if (pixels.Data.Length == 0 && formPixels is null) return;
        EnsureSurface();
        Publish();
    }

    private void Publish()
    {
        if (bitmapWidth == 0 || bitmapHeight == 0) return;
        var (shown, across, down, stride) = pixels.Sharp is { } sharp
            ? (sharp, pixels.Edge(bitmapWidth), pixels.Edge(bitmapHeight), pixels.SharpWidth)
            : (pixels.Data, bitmapWidth, bitmapHeight, pixels.Width);
        var scale = pixels.Sharp is null ? 1 : pixels.SharpScale;
        if (bitmap is not null && bitmap.PixelSize != new PixelSize(across, down))
        {
            bitmap.Dispose();
            bitmap = null;
        }
        if (bitmap is null)
        {
            bitmap = new WriteableBitmap(new PixelSize(across, down), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            dirty = true;
        }
        if (dirty)
        {
            using var buffer = bitmap.Lock();
            var picture = formPixels is null ? null : PictureShown(bitmap.PixelSize, scale);
            var laid = picture is null ? null : new int[across];
            for (var y = 0; y < down; y++)
            {
                if (laid is not null)
                    LayOver(shown.AsSpan(y * stride, across), picture.AsSpan(y * across, across), laid);
                Marshal.Copy(laid ?? shown, laid is null ? y * stride : 0, IntPtr.Add(buffer.Address, y * buffer.RowBytes), across);
            }
            dirty = false;
        }
        host.Background = new ImageBrush(bitmap)
        {
            // One bitmap pixel covers one DIP, and one of a sharp picture's the screen's own pixel.
            DestinationRect = new RelativeRect(0, 0, across / scale, down / scale, RelativeUnit.Absolute),
            Stretch = Stretch.Fill,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
        };
        // A sharp picture made on a display with another scale is smoothed on this one.
        RenderOptions.SetBitmapInterpolationMode(host,
            scale == 1 || scale == ScreenScale() ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality);
        host.InvalidateVisual();
    }
}
