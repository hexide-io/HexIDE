using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Printing;

namespace HexIDE.Runtime.AvaloniaInterop;

// #988: docs/vb6-fidelity-oracle/the-drawing-methods-line-pset-circle-cls-and-point.md and the coordinate-system page.
// State belongs to the running object, not the designer. #991 separates the kept picture from the window.
internal sealed partial class RuntimeDrawing
{
    private static readonly ConditionalWeakTable<Control, RuntimeDrawing> drawings = new();
    private readonly DrawingHandles handles;
    private readonly int windowHandle;
    private int redrawHandle;
    private readonly Control owner;
    private readonly Canvas host;
    private readonly DrawingState state;
    private readonly bool ordinaryForm;
    private readonly IBasicStandardLibrary? standardLibrary;
    private bool autoRedraw;
    private readonly PixelBuffer pixels = new();
    private readonly PixelBuffer keptPixels = new();
    private int pictureWidth, pictureHeight;
    private int width, height;
    private int bitmapWidth, bitmapHeight;
    private WriteableBitmap? bitmap;
    private bool dirty;

    private RuntimeDrawing(Control owner, Canvas host, ComponentInstance component, DrawingHandles handles)
    {
        this.owner = owner;
        this.handles = handles;
        windowHandle = handles.Issue(this);
        this.host = host;
        ordinaryForm = owner is Window && component.BaseClass is FormComponentClass and not MDIFormRootClass;
        if (ordinaryForm && FormRoot.View(owner)?.Context is { } context)
            standardLibrary = context.Program?.StandardLibrary ?? context.StandardLibrary;
        state = new DrawingState(owner,
            VBLoader.RawNumber(component, "DrawWidth") ?? 1,
            VBLoader.RawNumber(component, "DrawStyle") ?? 0,
            VBLoader.RawNumber(component, "DrawMode") ?? 13,
            VBLoader.RawNumber(component, "FillStyle") ?? (int)component.GetPropertyOrDefault(VBProperties.FillStyleProperty),
            SavedFillColor(component), (VBLoader.RawDouble(component, "FontTransparent") ?? -1) != 0);
        autoRedraw = VBLoader.RawDouble(component, "AutoRedraw") is { } savedAuto
            ? savedAuto != 0 : component.GetPropertyOrDefault(VBProperties.AutoRedrawProperty);
        if (autoRedraw) redrawHandle = handles.Issue(this);
        drawings.Add(owner, this);
        drawings.Add(host, this);
        if (owner is VBPictureBox picture)
        {
            if (autoRedraw) RememberPictureSize(picture);
            picture.PropertyChanged += (_, e) =>
            {
                if (autoRedraw && (e.Property == Layoutable.WidthProperty || e.Property == Layoutable.HeightProperty
                    || e.Property == VBPictureBox.ClientInsetProperty))
                    RememberPictureSize(picture);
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
            case "HDC":
                drawing.EnsureSurface();
                value = new Vb6Value((long)(drawing.autoRedraw ? drawing.redrawHandle : drawing.windowHandle));
                return true;
            case "AUTOREDRAW": value = new Vb6Value(drawing.autoRedraw); return true;
            default: return drawing.state.TryGet(name, out value);
        }
    }

    internal static bool TrySet(Control owner, string name, Vb6Value value)
    {
        if (Of(owner) is not { } drawing) return false;
        switch (name.ToUpperInvariant())
        {
            case "HDC" when owner is VBUserControl: return false;
            case "HDC": throw new NotImplementedException("Assigning PictureBox.hDC is unmeasured and not implemented (#4915)");
            case "AUTOREDRAW":
                var enabled = (bool)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Boolean, null).Value!;
                if (enabled != drawing.autoRedraw)
                {
                    drawing.EnsureSurface();
                    drawing.handles.Retire(drawing.redrawHandle);
                    drawing.autoRedraw = enabled;
                    if (enabled)
                    {
                        // Enabling without a preceding Refresh is unmeasured; retain today's visible drawing.
                        if (owner is VBPictureBox picture) drawing.RememberPictureSize(picture);
                        var (copyWidth, copyHeight) = owner is VBPictureBox box
                            ? PictureClient(box) : (drawing.pixels.Width, drawing.pixels.Height);
                        drawing.keptPixels.CopyFrom(drawing.pixels, copyWidth, copyHeight);
                        drawing.redrawHandle = drawing.handles.Issue(drawing);
                    }
                }
                return true;
            case "BACKCOLOR" when drawing.ordinaryForm || owner is VBPictureBox:
                var before = drawing.Background();
                if (!AvaloniaInteroperability.TrySet(owner, VBProperties.BackColorProperty, value)) return false;
                // It wipes what's drawn, with AutoRedraw on or off, and the kept picture with it. It leaves CurrentX, and a Picture shows
                // again. A PictureBox's marks go at every assignment, the colour it has already included, and a form's when the colour
                // changes (#7862, measured).
                if (owner is not VBPictureBox && drawing.Background() == before || drawing.pixels.Data.Length == 0)
                    return true;
                drawing.EnsureSurface();
                drawing.pixels.Clear();
                drawing.keptPixels.Clear();
                drawing.Changed();
                return true;
            default: return drawing.state.TrySet(name, value);
        }
    }

    internal static bool IsMethod(string name) => name.Equals("Cls", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Point", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Refresh", StringComparison.OrdinalIgnoreCase)
        || IsMeasure(name);

    internal static Vb6Value Call(Control owner, string name, IReadOnlyList<Vb6Value> args)
    {
        var drawing = Of(owner) ?? throw Refused(name + " on this object");
        if (IsMeasure(name))
            return drawing.MeasureText(name, args);
        if (name.Equals("Refresh", StringComparison.OrdinalIgnoreCase) && args.Count == 0)
        {
            drawing.EnsureSurface();
            drawing.pixels.Clear();
            drawing.pixels.CopyFrom(drawing.keptPixels, drawing.pixels.Width, drawing.pixels.Height);
            drawing.dirty = true;
            drawing.Publish();
            RuntimePaint.Raise(owner);
            return Vb6Value.Nothing;
        }
        if (name.Equals("Cls", StringComparison.OrdinalIgnoreCase) && args.Count == 0)
        {
            drawing.EnsureSurface();
            drawing.RenewRedrawHandle();
            drawing.ClearPixels();
            drawing.state.CurrentX = drawing.state.CurrentY = 0;
            drawing.Changed();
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

    /// <summary>Takes away what was drawn, as a new BackColor does on a UserControl (measured, #7123).</summary>
    internal void Clear()
    {
        if (pixels.Data.Length == 0) return;
        ClearPixels();
        Changed();
    }

    private int PointPixel(Vb6Value value, bool vertical)
    {
        var number = Convert.ToSingle(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Single, null).Value);
        var twips = (number - Scale.Origin(vertical)) * Scale.TwipsPerUnit(vertical);
        DrawingState.Whole(twips); // The measured overflow applies to Point too, without rounding it before conversion.
        return DrawingState.Whole(twips / VBScaleModeExtensions.PixelToTwips);
    }

    internal static NotImplementedException Refused(string what) => new(what + " is not implemented (#988)");

    private void CheckPen()
    {
        if (state.DrawStyle != 0) throw Refused("Drawing with DrawStyle other than 0");
        if (state.DrawMode != 13) throw Refused("Drawing with DrawMode other than 13");
        if (state.FillStyle is not (0 or 1)) throw Refused("Drawing with FillStyle other than 0 or 1");
    }

    internal static void Statement(Control owner, string method, IReadOnlyList<Vb6Value> args,
        bool firstStep, bool secondStep = false, bool shortLine = false, string? box = null)
    {
        var drawing = Of(owner) ?? throw Refused(method + " on this object");
        if (method == "Circle")
        {
            drawing.Circle(args, firstStep);
            return;
        }
        drawing.CheckPen();
        var state = drawing.state;
        if (state.DrawWidth != 1 && (method != "PSet" || state.DrawWidth is not (>= 2 and <= 12)))
            throw Refused("Drawing with DrawWidth above 1");
        var x1 = shortLine ? state.CurrentX : state.Twips(args[0], false, firstStep, state.CurrentX);
        var y1 = shortLine ? state.CurrentY : state.Twips(args[1], true, firstStep, state.CurrentY);
        var end = shortLine ? 0 : 2;
        var x2 = method == "PSet" ? x1 : state.Twips(args[end], false, secondStep, x1);
        var y2 = method == "PSet" ? y1 : state.Twips(args[end + 1], true, secondStep, y1);
        var colourIndex = method == "PSet" || shortLine ? 2 : 4;
        var colour = args.Count > colourIndex && !args[colourIndex].IsMissing
            ? MethodColor(args[colourIndex]) : drawing.Foreground();
        drawing.EnsureSurface();
        var px1 = DrawingState.Whole((double)x1 / VBScaleModeExtensions.PixelToTwips);
        var py1 = DrawingState.Whole((double)y1 / VBScaleModeExtensions.PixelToTwips);
        var px2 = DrawingState.Whole((double)x2 / VBScaleModeExtensions.PixelToTwips);
        var py2 = DrawingState.Whole((double)y2 / VBScaleModeExtensions.PixelToTwips);
        if (method == "PSet")
        {
            if (state.DrawWidth == 1) drawing.Put(px1, py1, colour);
            else drawing.Stamp(px1, py1, colour, PointPens[state.DrawWidth]);
        }
        else if (box is not null) drawing.Box(px1, py1, px2, py2, colour, box.Equals("BF", StringComparison.OrdinalIgnoreCase));
        else drawing.Line(px1, py1, px2, py2, colour);
        state.CurrentX = x2;
        state.CurrentY = y2;
        drawing.Changed();
    }

    private void Circle(IReadOnlyList<Vb6Value> args, bool step)
    {
        static float Number(Vb6Value value) =>
            Convert.ToSingle(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Single, null).Value);
        var radius = Number(args[2]);
        var start = args.Count > 4 && !args[4].IsMissing ? Number(args[4]) : 0;
        var end = args.Count > 5 && !args[5].IsMissing ? Number(args[5]) : 2 * Math.PI;
        if (radius < 0 || Math.Abs(start) > 2 * Math.PI || Math.Abs(end) > 2 * Math.PI)
            throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
        CheckPen();
        if (args.Count > 4 && !args[4].IsMissing || args.Count > 5 && !args[5].IsMissing)
            throw Refused("Circle arcs and sectors");
        var unit = Math.Abs(Scale.TwipsPerUnit(false));
        if (unit != Math.Abs(Scale.TwipsPerUnit(true)))
            throw Refused("Circle with unequal scale units");
        if (state.DrawWidth != 1 && (state.DrawWidth is not (2 or 3) || state.FillStyle != 1
            || radius * unit != 10 * VBScaleModeExtensions.PixelToTwips))
            throw Refused("Circle with this thick pen shape or fill");
        var x = state.Twips(args[0], false, step, state.CurrentX);
        var y = state.Twips(args[1], true, step, state.CurrentY);
        var aspect = args.Count > 6 && !args[6].IsMissing ? Math.Abs(Number(args[6])) : 1;
        if (state.DrawWidth != 1 && (aspect != 1
            || (args.Count > 6 && !args[6].IsMissing && Number(args[6]) != 1)
            || x % VBScaleModeExtensions.PixelToTwips != 0 || y % VBScaleModeExtensions.PixelToTwips != 0))
            throw Refused("Circle with this thick pen shape or fill");
        var r = DrawingState.Whole(radius * unit);
        var rx = DrawingState.Whole((aspect > 1 ? r / aspect : r) / VBScaleModeExtensions.PixelToTwips);
        var ry = DrawingState.Whole((aspect > 1 ? r : r * aspect) / VBScaleModeExtensions.PixelToTwips);
        var colour = args.Count > 3 && !args[3].IsMissing ? MethodColor(args[3]) : Foreground();
        EnsureSurface();
        if (state.DrawWidth != 1)
            Stamp(x / VBScaleModeExtensions.PixelToTwips, y / VBScaleModeExtensions.PixelToTwips, colour, CirclePens[state.DrawWidth - 2]);
        else if (r != 0)
            Ellipse(DrawingState.Whole((double)x / VBScaleModeExtensions.PixelToTwips),
                DrawingState.Whole((double)y / VBScaleModeExtensions.PixelToTwips), rx, ry, colour);
        state.CurrentX = x;
        state.CurrentY = y;
        Changed();
    }

    private void Ellipse(int cx, int cy, int rx, int ry, int colour)
    {
        // #4720 / oracle PR #4719: flatten before rasterising, keeping the fractional vertices.
        // Rounding each vertex first, or rasterising an ideal ellipse, changes the measured grids.
        var count = 1;
        while (Math.Max(rx, ry) * (1 - Math.Cos(Math.PI / (4 * count))) > 0.5) count *= 2;
        var points = new Point[count + 1];
        var k = 4d / 3 * Math.Tan(Math.PI / 8);
        for (var i = 0; i <= count; i++)
        {
            var t = (double)i / count;
            var u = 1 - t;
            points[i] = new Point(rx * (3 * u * u * t * k + 3 * u * t * t + t * t * t),
                ry * (u * u * u + 3 * u * u * t + 3 * u * t * t * k));
        }
        if (state.FillStyle == 0 && ry != 0)
        {
            var fill = MethodColor(new Vb6Value((long)state.FillColor.ToOle()));
            for (var y = Math.Max(0, cy - ry); y <= Math.Min(height - 1, cy + ry); y++)
            {
                var offset = Math.Abs(y - cy);
                for (var i = 1; i <= count; i++)
                {
                    var a = points[i - 1];
                    var b = points[i];
                    if (offset > a.Y || offset < b.Y || a.Y == b.Y) continue;
                    var edge = DrawingState.Whole(a.X + (offset - a.Y) * (b.X - a.X) / (b.Y - a.Y));
                    for (var x = Math.Max(0, cx - edge + 1); x < Math.Min(width, cx + edge); x++) Put(x, y, fill);
                    break;
                }
            }
        }
        void Plot(int x, int y)
        {
            Put(cx + x, cy + y, colour);
            Put(cx - x, cy + y, colour);
            Put(cx + x, cy - y, colour);
            Put(cx - x, cy - y, colour);
        }
        bool? previousHorizontal = null;
        for (var i = 1; i <= count; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            if (dx == 0 && dy == 0) { Plot(DrawingState.Whole(a.X), DrawingState.Whole(a.Y)); continue; }
            var horizontal = Math.Abs(dx) >= Math.Abs(dy);
            var first = horizontal ? a.X : b.Y;
            var last = horizontal ? b.X : a.Y;
            var centre = horizontal ? cx : cy;
            var extent = horizontal ? width : height;
            // Each reflected half has its own visible interval, even when the centre is offscreen.
            foreach (var sign in new[] { -1, 1 })
            {
                var low = Math.Max((int)Math.Ceiling(first), sign > 0 ? -centre : centre - extent + 1);
                var high = Math.Min((int)Math.Floor(last), sign > 0 ? extent - 1 - centre : centre);
                for (var major = low; major <= high; major++)
                {
                    var minor = horizontal ? DrawingState.Whole(a.Y + (major - a.X) * dy / dx)
                        : DrawingState.Whole(a.X + (major - a.Y) * dx / dy);
                    Plot(horizontal ? major : minor, horizontal ? minor : major);
                }
            }
            if (previousHorizontal is { } previous && previous != horizontal)
                Plot(DrawingState.Whole(a.X), DrawingState.Whole(a.Y));
            previousHorizontal = horizontal;
        }
    }

    // #4813/#4841: measured finite pen footprints from the two drawing oracle pages. No symmetry or
    // ideal-circle rule is imposed on these asymmetric pixels. PSet widths above 12 remain unmeasured.
    private sealed record PenPixels(int X, int Y, string[] Rows);

    private static readonly PenPixels?[] PointPens =
    [
        null,
        null,
        new(-1, 0, ["##", "##"]),
        new(-1, -1, [".#.", "###", "###", ".#."]),
        new(-2, -1, [".###", "####", ".###", ".###"]),
        new(-2, -2, [".###.", "#####", "#####", "#####", "#####", ".###."]),
        new(-3, -2, ["..###.", ".#####", "######", ".#####", ".#####", "..###."]),
        new(-3, -3, ["..###..", ".#####.", "#######", "#######", "#######", "#######", ".#####.", "..###.."]),
        new(-4, -3, ["..#####.", ".#######", ".#######", "########", "########", ".#######", ".#######", "..#####."]),
        new(-4, -4, ["...###...", ".#######.", ".#######.", "#########", "#########", "#########", "#########", ".#######.", ".#######.", "...###..."]),
        new(-5, -4, ["...#####..", "..#######.", ".#########", ".#########", "##########", "##########", ".#########", ".#########", "..#######.", "...#####.."]),
        new(-5, -5, ["....###....", "..#######..", ".#########.", ".#########.", "###########", "###########", "###########", "###########", ".#########.", ".#########.", "..#######..", "....###...."]),
        new(-6, -5, ["....#####...", "..#########.", "..#########.", ".###########", ".###########", "############", "############", ".###########", ".###########", "..#########.", "..#########.", "....#####..."]),
    ];

    private static readonly PenPixels[] CirclePens =
    [
        new(-11, -10,
        [
            ".......#########......",
            ".....#############....",
            "....####.......####...",
            "...###...........###..",
            "...##.............##..",
            "..##...............##.",
            ".###...............###",
            ".##.................##",
            ".##.................##",
            ".##.................##",
            "##..................##",
            ".##.................##",
            ".##.................##",
            ".##.................##",
            ".###...............###",
            "..##...............##.",
            "...##.............##..",
            "...###...........###..",
            "....####.......####...",
            ".....#############....",
            ".......#########......",
        ]),
        new(-11, -11,
        [
            ".........####..........",
            "......###########......",
            ".....#############.....",
            "...#######....######...",
            "...####.........####...",
            "..####...........####..",
            ".####.............####.",
            ".###...............###.",
            "####...............####",
            "###.................###",
            "###.................###",
            "###.................###",
            "###.................###",
            "###.................###",
            ".##.................##.",
            ".###...............###.",
            ".####.............####.",
            "..####...........####..",
            "...####.........####...",
            "...#######....######...",
            ".....#############.....",
            "......###########......",
            ".........####..........",
        ]),
    ];

    private void Stamp(int x, int y, int colour, PenPixels? pen)
    {
        if (pen is null) throw Refused("Drawing with DrawWidth above 1");
        for (var row = 0; row < pen.Rows.Length; row++)
        for (var column = 0; column < pen.Rows[row].Length; column++)
            if (pen.Rows[row][column] == '#') Put(x + pen.X + column, y + pen.Y + row, colour);
    }

    private int Background() => PropertyColor(VBProperties.BackColorProperty);
    private int Foreground() => PropertyColor(VBProperties.ForeColorProperty);
    private int PropertyColor(PropertyClass property)
    {
        if (owner is VBUserControl control) return MethodColor(control.ReadOwn(property.Name));
        if (!AvaloniaInteroperability.TryGet(owner, property, out var value)) throw Refused(property.Name);
        return MethodColor(value);
    }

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

    private int ReadPixel(int x, int y)
    {
        var layer = autoRedraw ? keptPixels : pixels;
        var colour = x < layer.Width && y < layer.Height ? layer[x, y] : 0;
        // A letter's edge covers a part of its pixel, and the background shows through the rest.
        return colour >>> 24 == 255 ? colour : Beneath(colour, Background());
    }

    private void Put(int x, int y, int colour)
    {
        if (x < 0 || y < 0 || x >= width || y >= height) return;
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

    private void Line(int x1, int y1, int x2, int y2, int colour)
    {
        // An integer pen, with the terminal pixel excluded. Iterate the visible major axis only, even for offscreen ends.
        var dx = Math.Abs((long)x2 - x1);
        var dy = Math.Abs((long)y2 - y1);
        var horizontal = dx >= dy;
        var major = horizontal ? dx : dy;
        if (major == 0) return;
        var minor = horizontal ? dy : dx;
        var sx = Math.Sign(x2 - x1);
        var sy = Math.Sign(y2 - y1);
        var minorDirection = horizontal ? sy : sx;
        var bias = minorDirection < 0 ? major / 2 : (major - 1) / 2;
        var start = horizontal ? x1 : y1;
        var direction = horizontal ? sx : sy;
        var extent = horizontal ? width : height;
        var first = Math.Max(0L, direction > 0 ? -(long)start : (long)start - extent + 1);
        var last = Math.Min(major - 1, direction > 0 ? (long)extent - 1 - start : start);
        for (var i = first; i <= last; i++)
        {
            var offset = (i * minor + bias) / major;
            Put((int)(x1 + (horizontal ? i : offset) * sx), (int)(y1 + (horizontal ? offset : i) * sy), colour);
        }
    }

    private void Box(int x1, int y1, int x2, int y2, int colour, bool filled)
    {
        var left = Math.Min(x1, x2);
        var right = Math.Max(x1, x2);
        var top = Math.Min(y1, y2);
        var bottom = Math.Max(y1, y2);
        var fill = filled ? colour : MethodColor(new Vb6Value((long)state.FillColor.ToOle()));
        for (var y = Math.Max(0, top); y <= Math.Min(height - 1, bottom); y++)
        for (var x = Math.Max(0, left); x <= Math.Min(width - 1, right); x++)
            if (filled || x == left || x == right || y == top || y == bottom)
                Put(x, y, colour);
            else if (state.FillStyle == 0)
                Put(x, y, fill);
    }

    private bool KeepsExtendedSurface => autoRedraw && (ordinaryForm || owner is VBPictureBox);

    private static (int Width, int Height) PictureClient(VBPictureBox box) =>
        ((int)Math.Max(0, RuntimeScale.PictureClientPixels(box, false)),
            (int)Math.Max(0, RuntimeScale.PictureClientPixels(box, true)));

    private void RememberPictureSize(VBPictureBox box)
    {
        var (w, h) = PictureClient(box);
        pictureWidth = Math.Max(pictureWidth, w);
        pictureHeight = Math.Max(pictureHeight, h);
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
        return AvaloniaDisplay.PrimarySize(window) ?? default;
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
        // #7862: the kept picture has its own bounds. Publish only the part the client can show.
        (bitmapWidth, bitmapHeight) = (width, height) = (w, h);
        if (KeepsExtendedSurface)
        {
            if (owner is VBPictureBox picture)
            {
                (bitmapWidth, bitmapHeight) = PictureClient(picture);
                RememberPictureSize(picture);
                (width, height) = (pictureWidth, pictureHeight);
            }
            else
            {
                var screen = FormScreenSize((Window)owner);
                (bitmapWidth, bitmapHeight) = (w - 1, h - 1);
                width = Math.Max(bitmapWidth, (int)Math.Floor(screen.Width));
                height = Math.Max(bitmapHeight, (int)Math.Floor(screen.Height));
            }
        }
        if (pixels.Width == w && pixels.Height == h) return;
        pixels.Resize(w, h);
        if (KeepsExtendedSurface)
        {
            keptPixels.Resize(Math.Max(keptPixels.Width, bitmapWidth), Math.Max(keptPixels.Height, bitmapHeight));
            pixels.CopyFrom(keptPixels, w, h);
        }
        else
            keptPixels.Resize(w, h);
        dirty = true;
        RenewRedrawHandle();
    }

    private void ClearPixels()
    {
        // Zero is a pixel with nothing drawn on it. The background shows there, and so does a Picture, which Cls keeps (measured).
        pixels.Clear();
        if (autoRedraw) keptPixels.Clear();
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

        internal void Resize(int width, int height)
        {
            if (width == Width && height == Height) return;
            var resized = new int[checked(width * height)];
            CopyRows(Data, Width, Height, resized, width, height, width, height);
            if (Sharp is not null)
            {
                var sharp = new int[checked(Edge(width) * Edge(height))];
                CopyRows(Sharp, SharpWidth, SharpHeight, sharp, Edge(width), Edge(height), Edge(width), Edge(height));
                Sharp = sharp;
            }
            Data = resized;
            Width = width;
            Height = height;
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

    private void Changed()
    {
        dirty = true;
        Publish();
    }

    private void Republish()
    {
        if (pixels.Data.Length == 0) return;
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
            for (var y = 0; y < down; y++)
                Marshal.Copy(shown, y * stride, IntPtr.Add(buffer.Address, y * buffer.RowBytes), across);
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
