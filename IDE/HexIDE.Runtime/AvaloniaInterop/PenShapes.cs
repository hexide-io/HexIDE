using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// The pixels a pen and a brush light for a line or a curve, worked out in whole sixteenths of a pixel, as Windows works them out for VB6.
/// The rules are in docs/vb6-fidelity-oracle/pens-dashes-hatches-and-arcs-pixel-by-pixel.md, measured from what VB6 and Windows draw.
/// </summary>
internal static class PenShapes
{
    /// <summary>A place in sixteenths of a pixel.</summary>
    internal readonly record struct Place(long X, long Y)
    {
        internal static Place Pixel(long x, long y) => new(x * 16, y * 16);
        public static Place operator +(Place a, Place b) => new(a.X + b.X, a.Y + b.Y);
        public static Place operator -(Place a, Place b) => new(a.X - b.X, a.Y - b.Y);
        public static Place operator -(Place a) => new(-a.X, -a.Y);
    }

    /// <summary>A run of straight pieces, and the way each of them goes where that isn't from its one end to the other.</summary>
    internal sealed record Run(List<Place> Points, List<Place>? Ways = null);

    /// <summary>Pixels side by side in a row, the last one left out.</summary>
    internal readonly record struct Row(int Y, int Left, int Right);

    private static long Half(double value) => (long)Math.Floor(value + 0.5);

    // ---- curves

    // Four control points as straight pieces. A piece is halved while the curve bends more than half a pixel away from it, and a longer one
    // is tried again where the curve is flatter.
    private static void Flatten(Place a, Place b, Place c, Place d, List<Place> points, List<Place> ways)
    {
        double BendAt(double t, bool x) => x
            ? 6 * (a.X - 2 * b.X + c.X + (b.X - 2 * c.X + d.X - (a.X - 2 * b.X + c.X)) * t)
            : 6 * (a.Y - 2 * b.Y + c.Y + (b.Y - 2 * c.Y + d.Y - (a.Y - 2 * b.Y + c.Y)) * t);
        bool Bends(double from, double step)
        {
            var most = Math.Max(Math.Max(Math.Abs(BendAt(from, true)), Math.Abs(BendAt(from + step, true))),
                Math.Max(Math.Abs(BendAt(from, false)), Math.Abs(BendAt(from + step, false))));
            return most * step * step > 64;
        }
        Place At(double t)
        {
            var u = 1 - t;
            double p = u * u * u, q = 3 * u * u * t, r = 3 * u * t * t, s = t * t * t;
            return new(Half(p * a.X + q * b.X + r * c.X + s * d.X), Half(p * a.Y + q * b.Y + r * c.Y + s * d.Y));
        }

        if (points.Count == 0) points.Add(a);
        var first = ways.Count;
        double at = 0, step = 1;
        while (Bends(0, step)) step /= 2;
        while (true)
        {
            at += step;
            var next = at >= 1 ? d : At(at);
            ways.Add(next - points[^1]);
            points.Add(next);
            if (at >= 1) break;
            if (Bends(at, step))
                while (Bends(at, step)) step /= 2;
            else
                while ((1 - at) / step % 2 == 0 && !Bends(at, 2 * step)) step *= 2;
        }
        // Its first piece goes the way the curve sets out, and its last the way the curve arrives.
        if (b != a) ways[first] = b - a;
        if (ways.Count - first > 1 && d != c) ways[^1] = d - c;
    }

    private const double Roundness = 4d / 3 * 0.41421356237309503;

    private static Place[][] Quarters(Place from, Place to)
    {
        double x = (from.X + to.X) / 2d, y = (from.Y + to.Y) / 2d, across = (to.X - from.X) / 2d, down = (to.Y - from.Y) / 2d;
        double a = Math.Ceiling(Roundness * across - 1e-6), b = Math.Floor(Roundness * down + 1e-6);
        Place P(double px, double py) => new(Half(px), Half(py));
        return
        [
            [P(x + across, y), P(x + across, y - b), P(x + a, y - down), P(x, y - down)],
            [P(x, y - down), P(x - a, y - down), P(x - across, y - b), P(x - across, y)],
            [P(x - across, y), P(x - across, y + b), P(x - a, y + down), P(x, y + down)],
            [P(x, y + down), P(x + a, y + down), P(x + across, y + b), P(x + across, y)],
        ];
    }

    /// <summary>The ellipse whose outline touches the sides of a box, from its right counterclockwise.</summary>
    internal static Run Ellipse(Place from, Place to)
    {
        List<Place> points = [], ways = [];
        foreach (var q in Quarters(from, to)) Flatten(q[0], q[1], q[2], q[3], points, ways);
        return new(points, ways);
    }

    /// <summary>The part of an ellipse that goes counterclockwise from the ray to one pixel to the ray to another. The rays start in the
    /// middle of the box of whole pixels, whose last ones are counted in.</summary>
    internal static Run Arc((int Left, int Top, int Right, int Bottom) pixels, Place from, Place to, (int X, int Y) start, (int X, int Y) end)
    {
        double middleX = ((double)pixels.Left + pixels.Right + 1) / 2, middleY = ((double)pixels.Top + pixels.Bottom + 1) / 2;
        double wide = ((double)pixels.Right + 1 - pixels.Left) / 2, high = ((double)pixels.Bottom + 1 - pixels.Top) / 2;
        double Angle((int X, int Y) p)
        {
            var angle = Math.Atan2(-(p.Y - middleY) * wide, (p.X - middleX) * high);
            return angle < 0 ? angle + 2 * Math.PI : angle;
        }
        double at = Angle(start), last = Angle(end);
        if (last <= at + 1e-12) last += 2 * Math.PI;

        double x = (from.X + to.X) / 2d, y = (from.Y + to.Y) / 2d, across = (to.X - from.X) / 2d, down = (to.Y - from.Y) / 2d;
        Place P(double px, double py) => new(Half(x + across * px), Half(y - down * py));
        var quarters = Quarters(from, to);
        List<Place> points = [], ways = [];
        while (at < last - 1e-9)
        {
            var quarter = (int)Math.Floor(at / (Math.PI / 2) + 1e-9);
            var next = Math.Min((quarter + 1) * (Math.PI / 2), last);
            if (Math.Abs(next - at - Math.PI / 2) < 1e-9)
            {
                var q = quarters[quarter % 4];
                Flatten(q[0], q[1], q[2], q[3], points, ways);
            }
            else
            {
                var c = 4d / 3 * Math.Tan((next - at) / 4);
                var (sin0, cos0) = Math.SinCos(at);
                var (sin1, cos1) = Math.SinCos(next);
                Flatten(P(cos0, sin0), P(cos0 - c * sin0, sin0 + c * cos0), P(cos1 + c * sin1, sin1 - c * cos1), P(cos1, sin1), points, ways);
            }
            at = next;
        }
        return new(points, ways);
    }

    /// <summary>A box with rounded corners, from the end of its lower right one counterclockwise. A corner is a quarter of an ellipse this wide and high.</summary>
    internal static Run Rounded(Place from, Place to, Place corner)
    {
        List<Place> points = [], ways = [];
        Place across = new(to.X - from.X - corner.X, 0), down = new(0, to.Y - from.Y - corner.Y);
        var quarters = Quarters(from, from + corner);
        Place[] shifts = [across, default, down, across + down];
        for (var i = 0; i < 4; i++)
        {
            var q = quarters[i];
            var shift = shifts[i];
            if (points.Count > 0)
            {
                ways.Add(q[0] + shift - points[^1]);
                points.Add(q[0] + shift);
            }
            Flatten(q[0] + shift, q[1] + shift, q[2] + shift, q[3] + shift, points, ways);
        }
        ways.Add(points[0] - points[^1]);
        points.Add(points[0]);
        return new(points, ways);
    }

    // ---- dashes and hatches

    // Pixels drawn, then left out, over and over, by DrawStyle and by BorderStyle less one.
    private static readonly int[][] Dashes = [[], [18, 6], [3, 3], [9, 6, 3, 6], [9, 3, 3, 3, 3, 3], [], []];

    internal static bool IsDashed(int style) => Dashes[style].Length != 0;

    /// <summary>Whether the pixel at this place of a run is in a dash, and not in a gap.</summary>
    internal static bool IsDash(int style, long index)
    {
        var dashes = Dashes[style];
        if (dashes.Length == 0) return true;
        var part = 0;
        for (var left = index % dashes.Sum(); left >= dashes[part]; part++) left -= dashes[part];
        return part % 2 == 0;
    }

    /// <summary>Whether a FillStyle from 2 has a line there. The hatches lie on an 8-pixel grid of the surface, not of the shape.</summary>
    internal static bool IsHatch(int style, int x, int y)
    {
        (x, y) = (x & 7, y & 7);
        return style switch
        {
            2 => y == 3,
            3 => x == 4,
            4 => x == y,
            5 => x + y == 7,
            6 => y == 3 || x == 4,
            _ => x == y || x + y == 7,
        };
    }

    // ---- a pen one pixel wide

    /// <summary>The pixels of a run for a pen one pixel wide, in the order they're drawn, with the place each has in a dash. A piece leaves
    /// out its last pixel, which the next one starts with. Only what shows is walked.</summary>
    internal static IEnumerable<(int X, int Y, long Index)> Thin(IReadOnlyList<Place> points, int width, int height)
    {
        long index = 0;
        for (var i = 1; i < points.Count; i++)
        {
            Place a = points[i - 1], b = points[i];
            long dx = b.X - a.X, dy = b.Y - a.Y;
            if (dx == 0 && dy == 0) continue;
            var flat = Math.Abs(dx) >= Math.Abs(dy);
            var (from, to) = flat ? (a.X, b.X) : (a.Y, b.Y);
            var direction = to > from ? 1 : -1;

            long Minor(long major)
            {
                var (start, rise, length) = flat ? (a.Y, dy, dx) : (a.X, dx, dy);
                return RoundDown(start, (Int128)(major * 16 - from) * rise, length);
            }
            // A pixel at an end belongs to the piece when the end lies inside the pixel's diamond, and the piece's own end never does.
            bool Lit(long major)
            {
                var minor = Minor(major);
                var (x, y) = flat ? (major, minor) : (minor, major);
                if (Inside(b, x, y)) return false;
                var place = major * 16;
                return place >= Math.Min(from, to) && place <= Math.Max(from, to)
                    || Math.Abs(place - from) < Math.Abs(place - to) && Inside(a, x, y);
            }
            long low = FloorDiv(Math.Min(from, to), 16) - 1, high = FloorDiv(Math.Max(from, to), 16) + 2;
            while (low <= high && !Lit(low)) low++;
            while (high >= low && !Lit(high)) high--;
            if (low > high) continue;
            var (first, final) = direction > 0 ? (low, high) : (high, low);
            var extent = flat ? width : height;
            var begin = direction > 0 ? Math.Max(first, 0) : Math.Min(first, extent - 1);
            for (var major = begin; direction > 0 ? major <= Math.Min(final, extent - 1) : major >= Math.Max(final, 0); major += direction)
            {
                var minor = Minor(major);
                if (minor < 0 || minor >= (flat ? height : width)) continue;
                yield return flat ? ((int)major, (int)minor, index + Math.Abs(major - first)) : ((int)minor, (int)major, index + Math.Abs(major - first));
            }
            index += high - low + 1;
        }
    }

    // The diamond has its right and its bottom corner, so a place halfway between two pixels is the upper's or the left one's.
    private static bool Inside(Place place, long x, long y)
    {
        long right = place.X - x * 16, down = place.Y - y * 16;
        return Math.Abs(right) + Math.Abs(down) < 8 || (right, down) is (8, 0) or (0, 8);
    }

    private static long FloorDiv(long value, long by) => value >= 0 ? value / by : -((by - 1 - value) / by);

    // (start + part / whole) sixteenths as the nearest pixel, a half going down.
    private static long RoundDown(long start, Int128 part, long whole)
    {
        if (whole < 0) (part, whole) = (-part, -whole);
        // ceil(v / 16 - 1 / 2), where v = (start * whole + part) / whole
        var top = (Int128)start * whole + part - (Int128)8 * whole;
        return (long)CeilDiv(top, (Int128)16 * whole);
    }

    private static Int128 CeilDiv(Int128 value, Int128 by) => value > 0 ? (value + by - 1) / by : -(-value / by);

    // ---- a wider pen

    // The pens up to six wide, a half of each: Windows gives these their own shapes, and the wider ones are circles.
    private static readonly Place[][] SmallPens =
    [
        [new(8, -16), new(-8, -16), new(-16, 0)],
        [new(8, -24), new(-8, -24), new(-24, -8), new(-24, 8)],
        [new(8, -32), new(-8, -32), new(-24, -24), new(-32, -8), new(-32, 8), new(-24, 24)],
        [new(8, -40), new(-8, -40), new(-24, -32), new(-32, -24), new(-40, -8), new(-40, 8), new(-32, 24), new(-24, 32)],
        [new(8, -48), new(-8, -48), new(-24, -40), new(-40, -24), new(-48, -8), new(-48, 8), new(-40, 24), new(-24, 40)],
    ];

    private static readonly ConcurrentDictionary<int, Place[]> Pens = [];

    private static Place[] Pen(int width) => Pens.GetOrAdd(width, static w =>
    {
        List<Place> half;
        if (w <= 6)
            half = [.. SmallPens[w - 2]];
        else
        {
            long r = w * 8L, a = (long)Math.Ceiling(Roundness * r - 1e-6), b = (long)Math.Floor(Roundness * r + 1e-6);
            half = [];
            Flatten(new(0, -r), new(-a, -r), new(-r, -b), new(-r, 0), half, []);
            // The other quarter is the opposite one turned round, which rounds a half the other way.
            List<Place> other = [];
            Flatten(new(r, 0), new(r, -b), new(a, -r), new(0, -r), other, []);
            half.AddRange(other.Skip(1).Select(p => -p));
            half.RemoveAt(half.Count - 1);
        }
        return [.. half, .. half.Select(p => -p)];
    });

    private static long Side(long value) => value >= 0 ? (value + 4) / 8 * 8 : -((4 - value) / 8 * 8);
    private static long Short(long value) => value - Math.Sign(value);

    /// <summary>The outlines of a run drawn with a wider pen, to be filled as one.</summary>
    internal static List<List<Place>> Thick(Run run, int width, bool closed)
    {
        var pen = Pen(width);
        var n = pen.Length;
        List<Place> points = [run.Points[0]], ways = [];
        for (var i = 1; i < run.Points.Count; i++)
        {
            if (run.Points[i] == points[^1]) continue;
            points.Add(run.Points[i]);
            ways.Add(run.Ways is null ? points[^1] - points[^2] : run.Ways[i - 1]);
        }
        if (points.Count == 1) return [Dot(points[0])];
        if (closed && points[0] == points[^1]) points.RemoveAt(points.Count - 1);
        else if (closed) ways.Add(points[0] - points[^1]);
        var m = points.Count;
        var sides = ways.ConvertAll(way => FarthestLeft(pen, way, width));

        Place Wide(Place at, int corner) => new(at.X + Side(pen[corner].X), at.Y + Side(pen[corner].Y));
        Place Cap(Place at, int corner) => new(at.X + Short(pen[corner].X), at.Y + Short(pen[corner].Y));

        // One side of the run: the pen's corners round the outside of a bend, and through the point itself on the inside.
        List<Place> Along(int half)
        {
            List<Place> outline = [];
            for (var k = 0; k < ways.Count; k++)
            {
                Place a = points[k], b = points[(k + 1) % m];
                var side = (sides[k] + half) % n;
                outline.Add(Wide(a, side));
                outline.Add(Wide(b, side));
                if (k == ways.Count - 1 && !closed) break;
                var following = (k + 1) % ways.Count;
                var next = (sides[following] + half) % n;
                if (side == next) continue;
                var turn = ((Int128)ways[k].X * ways[following].Y).CompareTo((Int128)ways[k].Y * ways[following].X);
                if (turn != 0 && turn > 0 != (half == 0))
                {
                    outline.Add(b);
                    continue;
                }
                var step = turn > 0 || turn == 0 && half == 0 ? n - 1 : 1;
                for (var corner = (side + step) % n; corner != next; corner = (corner + step) % n)
                    outline.Add(run.Ways is null ? Cap(b, corner) : b + pen[corner]);
            }
            return outline;
        }

        var left = Along(0);
        var right = Along(n / 2);
        right.Reverse();
        if (closed) return [left, right];
        for (var corner = (sides[^1] + n - 1) % n; corner != (sides[^1] + n / 2) % n; corner = (corner + n - 1) % n)
            left.Add(Cap(points[^1], corner));
        left.AddRange(right);
        for (var corner = (sides[0] + n / 2 + n - 1) % n; corner != sides[0]; corner = (corner + n - 1) % n)
            left.Add(Cap(points[0], corner));
        return [left];

        // A run without length shows the pen itself, as a line to the right would start and end.
        List<Place> Dot(Place at)
        {
            var side = FarthestLeft(pen, new(1, 0), width);
            return [.. Enumerable.Range(0, n).Select(k => (Corner: (side + k) % n, k))
                .Select(c => c.k == 0 || c.k == n / 2 ? Wide(at, c.Corner) : Cap(at, c.Corner))];
        }
    }

    // The pen's corner farthest to the left of the way a piece goes, and of two as far, the one farther on or farther back.
    private static int FarthestLeft(Place[] pen, Place way, int width)
    {
        var on = (width == 2 ? way.Y > 0 || way.Y == 0 && way.X > 0 : way.X > 0 || way.X == 0 && way.Y > 0) ? 1 : -1;
        var best = 0;
        (Int128 Left, Int128 On) most = default;
        for (var i = 0; i < pen.Length; i++)
        {
            var here = (Left: (Int128)way.Y * pen[i].X - (Int128)way.X * pen[i].Y, On: on * ((Int128)way.X * pen[i].X + (Int128)way.Y * pen[i].Y));
            if (i > 0 && (here.Left < most.Left || here.Left == most.Left && here.On <= most.On)) continue;
            (best, most) = (i, here);
        }
        return best;
    }

    // ---- filling

    /// <summary>The pixels whose middle lies inside the outlines, on their left or on their top edge included, in rows from the top.</summary>
    internal static List<Row> Fill(IReadOnlyList<IReadOnlyList<Place>> outlines, int width, int height)
    {
        long top = long.MaxValue, bottom = long.MinValue;
        // Only the edges that reach a row of the picture. Of a very large circle, that's a few in a great many.
        List<(Place From, Place To, int Turn)> edges = [];
        foreach (var outline in outlines)
            for (var i = 0; i < outline.Count; i++)
            {
                Place a = outline[i], b = outline[i + 1 == outline.Count ? 0 : i + 1];
                (top, bottom) = (Math.Min(top, a.Y), Math.Max(bottom, a.Y));
                if (a.Y == b.Y) continue;
                var turn = 1;
                if (a.Y > b.Y) (a, b, turn) = (b, a, -1);
                if (b.Y > 0 && a.Y < height * 16L) edges.Add((a, b, turn));
            }
        var rows = new List<Row>();
        List<(long X, int Turn)> crossings = [];
        for (var y = Math.Max(0, FloorDiv(top + 15, 16)); y < height && y * 16 < bottom; y++)
        {
            crossings.Clear();
            var level = y * 16;
            foreach (var (a, b, turn) in edges)
            {
                if (level < a.Y || level >= b.Y) continue;
                var whole = (Int128)(b.Y - a.Y);
                crossings.Add(((long)CeilDiv(a.X * whole + (Int128)(b.X - a.X) * (level - a.Y), 16 * whole), turn));
            }
            crossings.Sort(static (p, q) => p.X.CompareTo(q.X));
            var inside = 0;
            for (var i = 0; i < crossings.Count; i++)
            {
                if (inside != 0)
                {
                    int left = (int)Math.Clamp(crossings[i - 1].X, 0, width), right = (int)Math.Clamp(crossings[i].X, 0, width);
                    if (right > left)
                    {
                        if (rows.Count > 0 && rows[^1] is var last && last.Y == y && last.Right == left) rows[^1] = last with { Right = right };
                        else rows.Add(new((int)y, left, right));
                    }
                }
                inside += crossings[i].Turn;
            }
        }
        return rows;
    }

    /// <summary>What's left of some rows without the pixels of others. Those are in order.</summary>
    internal static IEnumerable<Row> Without(IEnumerable<Row> rows, IReadOnlyList<Row> cut)
    {
        var cuts = cut.ToLookup(row => row.Y);
        foreach (var row in rows)
        {
            var left = row.Left;
            foreach (var gone in cuts[row.Y])
            {
                if (gone.Right <= left || gone.Left >= row.Right) continue;
                if (gone.Left > left) yield return row with { Left = left, Right = gone.Left };
                left = gone.Right;
            }
            if (left < row.Right) yield return row with { Left = left };
        }
    }
}
