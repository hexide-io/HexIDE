using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

// PSet, Line and Circle in every pen, dash, fill and mode (#988):
// docs/vb6-fidelity-oracle/pens-dashes-hatches-and-arcs-pixel-by-pixel.md.
internal sealed partial class RuntimeDrawing
{
    private const int Invisible = 5, Inside = 6, NoFill = 1, SolidFill = 0, CopyPen = 13, Nop = 11;

    // The gaps of a dash or a hatch show what's beneath, or BackColor. They go by the FontTransparent that Cls, BackColor or turning
    // AutoRedraw on last took up, and not by one assigned since (measured).
    private bool gapsShowThrough;

    private void TakeUpFontTransparent() => gapsShowThrough = state.FontTransparent;

    // What lies under the drawing, looked up once for each statement whose DrawMode mixes with it.
    private Ground beneath;

    private void ReadyToDraw()
    {
        EnsureSurface();
        beneath = state.DrawMode == CopyPen ? default : GroundNow();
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
        var state = drawing.state;
        var x1 = shortLine ? state.CurrentX : state.Twips(args[0], false, firstStep, state.CurrentX);
        var y1 = shortLine ? state.CurrentY : state.Twips(args[1], true, firstStep, state.CurrentY);
        var end = shortLine ? 0 : 2;
        var x2 = method == "PSet" ? x1 : state.Twips(args[end], false, secondStep, x1);
        var y2 = method == "PSet" ? y1 : state.Twips(args[end + 1], true, secondStep, y1);
        var colourIndex = method == "PSet" || shortLine ? 2 : 4;
        var colour = args.Count > colourIndex && !args[colourIndex].IsBlank
            ? MethodColor(args[colourIndex]) : drawing.Foreground();
        drawing.ReadyToDraw();
        if (method == "PSet") drawing.Dot(Pixel(x1), Pixel(y1), colour);
        else if (box is not null)
            drawing.Box(Pixel(x1), Pixel(y1), Pixel(x2), Pixel(y2), colour, box.Equals("BF", StringComparison.OrdinalIgnoreCase));
        else drawing.Segment(Pixel(x1), Pixel(y1), Pixel(x2), Pixel(y2), colour);
        state.CurrentX = x2;
        state.CurrentY = y2;
        drawing.Changed();
    }

    private static int Pixel(double twips) => DrawingState.Whole(twips / VBScaleModeExtensions.PixelToTwips);

    // A point is drawn as a line to the pixel below it, whose last pixel isn't lit. So a thick one is a pixel taller than it's wide.
    private void Dot(int x, int y, int colour) => Segment(x, y, x, (long)y + 1, colour);

    private void Segment(long x1, long y1, long x2, long y2, int colour) =>
        Outline(new([PenShapes.Place.Pixel(x1, y1), PenShapes.Place.Pixel(x2, y2)]), closed: false, colour);

    private void Circle(IReadOnlyList<Vb6Value> args, bool step)
    {
        static float Number(Vb6Value value) =>
            Convert.ToSingle(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Single, null).Value);
        bool Given(int index) => args.Count > index && !args[index].IsBlank;
        var radius = Number(args[2]);
        var start = Given(4) ? Number(args[4]) : 0;
        var end = Given(5) ? Number(args[5]) : 0;
        // The angles are Singles, and 2 * Pi as a Single is a little more than itself (measured with 6.2831853).
        if (radius < 0 || Math.Abs(start) > 2 * MathF.PI || Math.Abs(end) > 2 * MathF.PI)
            throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
        // The radius counts in the units across, so that a circle is round in any scale (measured).
        var unit = Math.Abs(Scale.TwipsPerUnit(false));
        var x = state.Twips(args[0], false, step, state.CurrentX);
        var y = state.Twips(args[1], true, step, state.CurrentY);
        var aspect = Given(6) ? Math.Abs(Number(args[6])) : 1;
        // The longer half-axis is the radius, and each is kept in whole twips, rounded as a Single.
        var r = DrawingState.Whole((float)(radius * unit));
        var across = aspect > 1 ? DrawingState.Whole((float)(r / aspect)) : r;
        var down = aspect > 1 ? r : DrawingState.Whole((float)(r * aspect));
        var colour = Given(3) ? MethodColor(args[3]) : Foreground();
        var bounds = (Left: Pixel((double)x - across), Top: Pixel((double)y - down), Right: Pixel((double)x + across), Bottom: Pixel((double)y + down));
        ReadyToDraw();
        Curve(bounds, (Pixel(x), Pixel(y)), Given(4) || Given(5) ? (start, end) : null, colour);
        state.CurrentX = x;
        state.CurrentY = y;
        Changed();
    }

    private void Curve((int Left, int Top, int Right, int Bottom) bounds, (int X, int Y) centre, (double Start, double End)? arc, int colour)
    {
        var (left, top, right, bottom) = bounds;
        if (left == right && top == bottom && (arc is not null || state.DrawStyle == Inside))
        {
            if (arc is not null) Dot(left, top, colour);
            return;
        }
        if (arc is { } one && one.Start < 0 != one.End < 0)
        {
            // An arc with one radius goes evenly round the middle pixel, and the radius starts there.
            centre = (Middle(left, right), Middle(top, bottom));
            (right, bottom) = (2 * centre.X - left, 2 * centre.Y - top);
        }
        static int Middle(int low, int high) => (int)(((long)low + high) >> 1);
        // The rays to an arc's ends go to whole pixels, from the middle of the box in whole pixels.
        (int X, int Y) Ray(double angle)
        {
            double middleX = Math.Floor(((double)left + right) / 2), middleY = Math.Floor(((double)top + bottom) / 2);
            double wide = Math.Floor(((double)right - left + 1) / 2), high = Math.Floor(((double)bottom - top + 1) / 2);
            var (sin, cos) = Math.SinCos(Math.Abs(angle));
            return ((int)Math.Round(middleX + wide * cos), (int)Math.Round(middleY - high * sin));
        }
        var (from, to) = arc is { } a ? (Ray(a.Start), Ray(a.End)) : default;
        var sector = arc is { Start: < 0, End: < 0 };
        if (arc is { } angle && from == to && Math.Abs(angle.Start) < Math.Abs(angle.End))
        {
            // Its two ends are one pixel. A sector is then its radius alone, and an arc that pixel, as from 0 to 2 pi.
            if (angle.Start < 0 || angle.End < 0) Segment(centre.X, centre.Y, from.X, from.Y, colour);
            if (!sector) Dot(from.X, from.Y, colour);
            return;
        }

        // Half a pen narrower with DrawStyle 6, so that it stays inside, and without an edge what Windows leaves of it.
        var first = PenShapes.Place.Pixel(left, top);
        var last = PenShapes.Place.Pixel(right, bottom);
        if (state.DrawStyle == Inside && state.DrawWidth > 1)
        {
            if (state.DrawWidth > Math.Min((long)right - left, (long)bottom - top) + 1)
            {
                // A pen wider than the shape fills it, and draws nothing of an arc.
                if (arc is null || sector)
                    foreach (var row in PenShapes.Fill([PenShapes.Ellipse(first, last + new PenShapes.Place(16, 16)).Points], width, height))
                        Mark(row, colour);
                else Radius();
                return;
            }
            var half = state.DrawWidth * 8L;
            first += new PenShapes.Place(half, half);
            last += new PenShapes.Place(16 - half, 16 - half);
        }
        else if (state.DrawStyle == Invisible)
        {
            first -= new PenShapes.Place(4, 4);
            last -= new PenShapes.Place(12, 12);
        }
        if (arc is null)
        {
            Outline(PenShapes.Ellipse(first, last), closed: true, colour);
            return;
        }
        var run = PenShapes.Arc((left, top, right, bottom), first, last, from, to);
        if (sector)
        {
            var middle = new PenShapes.Place((first.X + last.X) >> 1, (first.Y + last.Y) >> 1);
            run.Ways!.Add(middle - run.Points[^1]);
            run.Ways.Add(run.Points[0] - middle);
            run.Points.Add(middle);
            run.Points.Add(run.Points[0]);
        }
        Outline(run, closed: sector, colour);
        Radius();

        // With one angle negative, a line from the centre to that end.
        void Radius()
        {
            if (arc is not { } angles || angles.Start < 0 == angles.End < 0) return;
            var ray = angles.Start < 0 ? from : to;
            Segment(centre.X, centre.Y, ray.X, ray.Y, colour);
        }
    }

    // The pen along a run, and before it the brush inside a closed one. The brush leaves out what a thick edge covers.
    private void Outline(PenShapes.Run run, bool closed, int colour)
    {
        var (style, wide) = (state.DrawStyle, state.DrawWidth);
        var fills = closed && state.FillStyle != NoFill;
        // Windows widens the straight pieces of a shape it fills as well, and the curve itself of one it doesn't.
        var edge = style == Invisible || wide == 1 ? null
            : PenShapes.Fill(PenShapes.Thick(fills ? run with { Ways = null } : run, wide, closed), width, height);
        if (fills)
        {
            var inside = PenShapes.Fill([run.Points], width, height);
            Brush(edge is null ? inside : PenShapes.Without(inside, edge));
        }
        if (style == Invisible) return;
        if (edge is not null)
            foreach (var row in edge) Mark(row, colour);
        else
            Stroke(run.Points, colour);
    }

    // A dash is drawn only by a pen one pixel wide.
    private void Stroke(IReadOnlyList<PenShapes.Place> points, int colour)
    {
        var gap = gapsShowThrough || !PenShapes.IsDashed(state.DrawStyle) ? 0 : Background();
        foreach (var (x, y, index) in PenShapes.Thin(points, width, height))
            if (PenShapes.IsDash(state.DrawStyle, index)) Mark(x, y, colour);
            else if (!gapsShowThrough) Mark(x, y, gap);
    }

    private void Brush(IEnumerable<PenShapes.Row> rows, int? solid = null)
    {
        var style = solid is null ? state.FillStyle : SolidFill;
        if (style == NoFill) return;
        var colour = solid ?? MethodColor(new Vb6Value((long)state.FillColor.ToOle()));
        var gap = gapsShowThrough || style == SolidFill ? 0 : Background();
        foreach (var row in rows)
            if (style == SolidFill) Mark(row, colour);
            else
                for (var x = row.Left; x < row.Right; x++)
                    if (PenShapes.IsHatch(style, x, row.Y)) Mark(x, row.Y, colour);
                    else if (!gapsShowThrough) Mark(x, row.Y, gap);
    }

    private void Box(int x1, int y1, int x2, int y2, int colour, bool filled)
    {
        long left = Math.Min(x1, x2), right = Math.Max(x1, x2), top = Math.Min(y1, y2), bottom = Math.Max(y1, y2);
        var (style, wide) = (state.DrawStyle, state.DrawWidth);
        var fills = filled || state.FillStyle != NoFill;
        var solid = filled || state.FillStyle == SolidFill;
        var brush = filled ? colour : (int?)null;
        if (style == Invisible)
        {
            if (!fills) return;
            // BF without a pen fills with black, not with the colour named. Its fill goes up to the edge it doesn't draw (measured).
            if (filled) brush = unchecked((int)0xFF000000);
            if (solid && state.DrawMode == CopyPen)
                Brush(Rows(left == right ? left : left + 1, top == bottom ? top : top + 1, left == right ? right : right - 1,
                    top == bottom ? bottom : bottom - 1), brush);
            else
                Brush(Rows(left, top, right - 1, bottom - 1), brush);
            return;
        }
        if (left == right && top == bottom)
        {
            if (wide == 1)
            {
                if (solid) Brush(Rows(left, top, right, bottom), brush);
            }
            else if (style == Inside) Mark((int)left, (int)top, colour);
            else Segment(left, top, left, top, colour);
            return;
        }
        if (wide == 1)
        {
            if (fills) Brush(Rows(left + 1, top + 1, right - 1, bottom - 1), brush);
            // From the top right, round by the left.
            Stroke([PenShapes.Place.Pixel(right, top), PenShapes.Place.Pixel(left, top), PenShapes.Place.Pixel(left, bottom),
                PenShapes.Place.Pixel(right, bottom), PenShapes.Place.Pixel(right, top)], colour);
            return;
        }
        // A thick edge has square corners, and reaches out half the pen, unless DrawStyle 6 keeps it in.
        long before = wide / 2, after = (wide - 1) / 2;
        var (outerLeft, outerTop, outerRight, outerBottom) = style == Inside ? (left, top, right, bottom)
            : top == bottom ? (left, top - before, right - 1, bottom + after)
            : left == right ? (left - before, top, right + after, bottom - 1)
            : (left - before, top - before, right + after, bottom + after);
        var outer = Rows(outerLeft, outerTop, outerRight, outerBottom);
        var inner = left == right || top == bottom ? []
            : Rows(outerLeft + wide, outerTop + wide, outerRight - wide, outerBottom - wide).ToList();
        if (fills) Brush(inner, brush);
        foreach (var row in PenShapes.Without(outer, inner)) Mark(row, colour);
    }

    // The rows of a rectangle of pixels, its last ones included, as far as they show.
    private IEnumerable<PenShapes.Row> Rows(long left, long top, long right, long bottom)
    {
        int from = (int)Math.Clamp(left, 0, width), to = (int)Math.Clamp(right + 1, 0, width);
        if (from >= to) yield break;
        for (var y = Math.Max(0, top); y <= Math.Min(height - 1, bottom); y++) yield return new((int)y, from, to);
    }

    private void Mark(PenShapes.Row row, int colour)
    {
        for (var x = row.Left; x < row.Right; x++) Mark(x, row.Y, colour);
    }

    private void Mark(int x, int y, int colour)
    {
        if (x < 0 || y < 0 || x >= width || y >= height || state.DrawMode == Nop) return;
        if (state.DrawMode != CopyPen)
            colour = unchecked((int)0xFF000000) | Mixed(state.DrawMode, PixelNow(x, y, beneath), colour) & 0xFFFFFF;
        Put(x, y, colour);
    }

    // DrawMode is Windows' raster operation on what's there and the pen or the brush (measured).
    private static int Mixed(int mode, int there, int pen) => mode switch
    {
        1 => 0,
        2 => ~(there | pen),
        3 => there & ~pen,
        4 => ~pen,
        5 => pen & ~there,
        6 => ~there,
        7 => there ^ pen,
        8 => ~(there & pen),
        9 => there & pen,
        10 => ~(there ^ pen),
        12 => there | ~pen,
        14 => pen | ~there,
        15 => there | pen,
        16 => ~0,
        _ => pen,
    };
}
