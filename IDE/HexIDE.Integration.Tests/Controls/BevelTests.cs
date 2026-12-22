using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Classic.Avalonia.Theme;
using HexIDE.Automation;
using HexIDE.Chrome;
using HexIDE.Integration.Tests.Automation;

namespace HexIDE.Integration.Tests.Controls;

/// <summary><see cref="Bevel"/>, the frame the IDE's windows and an add-in's look draw with (#7491).</summary>
public class BevelTests : WindowTestFixture
{
    // Colours no two of which blend into a third, so one pixel says which edge drew it.
    private static readonly Color Face = Color.Parse("#808080"), Highlight = Color.Parse("#FF0000"), Light = Color.Parse("#00FF00"),
        Shadow = Color.Parse("#0000FF"), DarkShadow = Color.Parse("#FFFF00"), Frame = Color.Parse("#00FFFF"), Behind = Color.Parse("#FF00FF");

    private static Bevel Bevel(BevelShape shape, double thickness = 2, Control? child = null) => new()
    {
        Shape = shape, BorderThickness = new Thickness(thickness), Width = 40, Height = 24, Child = child,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        Background = new SolidColorBrush(Face), Highlight = new SolidColorBrush(Highlight), Light = new SolidColorBrush(Light),
        Shadow = new SolidColorBrush(Shadow), DarkShadow = new SolidColorBrush(DarkShadow), Frame = new SolidColorBrush(Frame),
    };

    // With changes, each is made once the window has been drawn as it was, so what isn't drawn again shows the old picture.
    private static async Task<Color[,]> Drawn(Control content, double scaling, params Action[] changes)
    {
        var window = new Window { Width = 60, Height = 40, Background = new SolidColorBrush(Behind), Content = content, ShowActivated = false };
        try
        {
            window.Show();
            window.SetRenderScaling(scaling);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var size = new PixelSize((int)(60 * scaling), (int)(40 * scaling));
            foreach (var change in changes)
            {
                (await SnapshotComposerTests.Drawn(SnapshotComposer.ComposeAsync(window, new PixelRect(size), [], scaling))).Dispose();
                change();
                Dispatcher.UIThread.RunJobs();
            }
            using var snapshot = await SnapshotComposerTests.Drawn(SnapshotComposer.ComposeAsync(window, new PixelRect(size), [], scaling));
            using var readable = SnapshotComposerTests.Readable(snapshot.Image);
            var bytes = new byte[size.Width * size.Height * 4];
            var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { readable.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), bytes.Length, size.Width * 4); }
            finally { handle.Free(); }
            var colours = new Color[size.Width, size.Height];
            for (var x = 0; x < size.Width; x++)
            for (var y = 0; y < size.Height; y++)
            {
                var at = (y * size.Width + x) * 4;
                colours[x, y] = Color.FromRgb(bytes[at + 2], bytes[at + 1], bytes[at]);
            }
            return colours;
        }
        finally { window.Close(); }
    }

    // The colours met from the left edge to the right one along a row, each with how many device pixels it takes.
    private static (Color Colour, int Width)[] Across(Color[,] pixels, int y) =>
        Runs(Enumerable.Range(0, pixels.GetLength(0)).Select(x => pixels[x, y]));

    // The same from the top edge to the bottom one, down a column.
    private static (Color Colour, int Width)[] Down(Color[,] pixels, int x) =>
        Runs(Enumerable.Range(0, pixels.GetLength(1)).Select(y => pixels[x, y]));

    private static (Color Colour, int Width)[] Runs(IEnumerable<Color> line)
    {
        var runs = new List<(Color, int)>();
        foreach (var colour in line.TakeWhile(colour => colour != Behind))
            if (runs.Count > 0 && runs[^1].Item1 == colour) runs[^1] = (colour, runs[^1].Item2 + 1);
            else runs.Add((colour, 1));
        return [.. runs];
    }

    [AvaloniaTheory]
    [InlineData(1.0, 1, 1)]
    [InlineData(1.25, 1, 1)]
    [InlineData(1.5, 2, 1)]
    [InlineData(1.75, 2, 2)]
    [InlineData(2.0, 2, 2)]
    public async Task EdgesTakeWholeDevicePixelsAtEveryScale(double scaling, int outer, int inner)
    {
        foreach (var (shape, expected) in new[]
                 {
                     (BevelShape.Raised, new[] { Highlight, Light, Face, Shadow, DarkShadow }),
                     (BevelShape.Window, [Light, Highlight, Face, Shadow, DarkShadow]),
                     (BevelShape.Sunken, [Shadow, DarkShadow, Face, Light, Highlight]),
                     (BevelShape.Held, [DarkShadow, Shadow, Face, Light, Highlight]),
                 })
        {
            var pixels = await Drawn(Bevel(shape), scaling);
            foreach (var (runs, length) in new[] { (Across(pixels, (int)(12 * scaling)), 40), (Down(pixels, (int)(20 * scaling)), 24) })
            {
                runs.Select(run => run.Colour).Should().Equal(expected, $"{shape} at {scaling}");
                runs.Select(run => run.Width).Should().Equal([outer, inner, (int)(length * scaling) - 2 * (outer + inner), inner, outer], $"{shape} at {scaling}");
            }
        }
    }

    [AvaloniaTheory]
    [InlineData(1.0, 1, 1)]
    [InlineData(1.25, 1, 1)]
    [InlineData(1.5, 2, 1)]
    [InlineData(1.75, 2, 2)]
    [InlineData(2.0, 2, 2)]
    public async Task AButtonsFramedShapesTakeWholeDevicePixels(double scaling, int line, int inner)
    {
        var width = (int)(40 * scaling);
        var middle = (int)(12 * scaling);
        Across(await Drawn(Bevel(BevelShape.RaisedDefault), scaling), middle).Should().Equal((Frame, line), (Highlight, line), (Light, inner),
            (Face, width - 4 * line - 2 * inner), (Shadow, inner), (DarkShadow, line), (Frame, line));
        Across(await Drawn(Bevel(BevelShape.Pressed), scaling), middle).Should().Equal((Frame, line), (Shadow, inner),
            (Face, width - 2 * (line + inner)), (Shadow, inner), (Frame, line));
    }

    [AvaloniaTheory]
    [InlineData(1.0, 1, 2)]
    [InlineData(1.25, 1, 2)]
    [InlineData(1.5, 2, 3)]
    [InlineData(2.0, 2, 4)]
    public async Task ATabIsOpenBelowAndStandsLowerBehindTheSelectedOne(double scaling, int line, int lower)
    {
        var (width, height) = ((int)(40 * scaling), (int)(24 * scaling));
        var selected = await Drawn(Bevel(BevelShape.TabSelected), scaling);
        var behind = await Drawn(Bevel(BevelShape.Tab), scaling);

        var edges = new[] { (Highlight, line), (Light, line), (Face, width - 4 * line), (Shadow, line), (DarkShadow, line) };
        Across(selected, height / 2).Should().Equal(edges);
        Across(behind, height / 2).Should().Equal(edges);
        Down(selected, width / 2).Should().Equal((Highlight, line), (Light, line), (Face, height - 2 * line));
        behind[width / 2, lower - 1].Should().Be(Behind);
        behind[width / 2, lower].Should().Be(Highlight);
        behind[width / 2, height - lower].Should().Be(Behind, "it stops where the page's own edge starts");
        // One line of each top corner is cut.
        (selected[0, 0], selected[2 * line - 1, 0], selected[line, line]).Should().Be((Behind, Behind, Highlight));
        (selected[width - 1, 0], selected[width - line - 1, line]).Should().Be((Behind, DarkShadow));
    }

    [AvaloniaTheory]
    [InlineData(1.0, 1)]
    [InlineData(1.25, 1)]
    [InlineData(1.5, 2)]
    [InlineData(1.75, 2)]
    [InlineData(2.0, 2)]
    public async Task AThinEdgeAndTheGroovesTakeWholeDevicePixels(double scaling, int line)
    {
        var width = (int)(40 * scaling);
        var middle = (int)(12 * scaling);
        Across(await Drawn(Bevel(BevelShape.ThinRaised, 1), scaling), middle).Should().Equal((Highlight, line), (Face, width - 2 * line), (Shadow, line));
        Across(await Drawn(Bevel(BevelShape.ThinSunken, 1), scaling), middle).Should().Equal((Shadow, line), (Face, width - 2 * line), (Highlight, line));
        Across(await Drawn(Bevel(BevelShape.Etched), scaling), middle)
            .Should().Equal((Shadow, line), (Highlight, line), (Face, width - 4 * line), (Shadow, line), (Highlight, line));

        var upright = Bevel(BevelShape.Line);
        upright.Width = double.NaN;
        Across(await Drawn(upright, scaling), middle).Should().Equal((Shadow, line), (Highlight, line));
    }

    [AvaloniaFact]
    public async Task TheLowerRightEdgeTakesTheCornersItShares()
    {
        var pixels = await Drawn(Bevel(BevelShape.Raised), 1);

        pixels[0, 0].Should().Be(Highlight);
        pixels[39, 0].Should().Be(DarkShadow);
        pixels[0, 23].Should().Be(DarkShadow);
        pixels[38, 1].Should().Be(Shadow);
        pixels[1, 22].Should().Be(Shadow);
    }

    [AvaloniaFact]
    public async Task WithNoColoursItDrawsOnlyItsBackground()
    {
        var bevel = new Bevel
        {
            Shape = BevelShape.Sunken, BorderThickness = new Thickness(2), Width = 40, Height = 24, Background = new SolidColorBrush(Face),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };

        var pixels = await Drawn(bevel, 1);

        // Its edges' room is left clear.
        pixels[1, 12].Should().Be(Behind);
        pixels[2, 12].Should().Be(Face);
        pixels[37, 12].Should().Be(Face);
        pixels[38, 12].Should().Be(Behind);
    }

    [AvaloniaFact]
    public async Task WithNoThicknessItDrawsNoEdge() =>
        Across(await Drawn(Bevel(BevelShape.Raised, 0), 1), 12).Should().Equal((Face, 40));

    // Rounding the inset as an edge is rounded would end or start a child with its own background on one of them.
    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2.0)]
    public async Task AChildWithItsOwnBackgroundCoversNoEdgeAndLeavesNoGap(double scaling)
    {
        foreach (var (shape, thickness, edges) in new[] { (BevelShape.ThinSunken, 1, 1), (BevelShape.Sunken, 2, 2), (BevelShape.Window, 2, 2) })
        {
            Border Child() => new() { Background = new SolidColorBrush(Color.Parse("#FFFFFF")) };
            var empty = await Drawn(Bevel(shape, thickness), scaling);
            var filled = await Drawn(Bevel(shape, thickness, Child()), scaling);

            foreach (var (without, with) in new[]
                     {
                         (Across(empty, (int)(12 * scaling)), Across(filled, (int)(12 * scaling))),
                         (Down(empty, (int)(20 * scaling)), Down(filled, (int)(20 * scaling))),
                     })
            {
                without.Should().HaveCount(2 * edges + 1);
                with.Should().Equal(without.Select(run => run.Colour == Face ? (Colors.White, run.Width) : run), $"{shape} at {scaling}");
            }
        }
    }

    // The frames that were Classic.Avalonia's: with no colours set, a view that changed to this control kept its layout.
    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2.0)]
    public void WithNoColoursItLaysItsChildOutAsTheDecoratorItReplacedDid(double scaling)
    {
        (Size Wanted, Rect Child) Laid(Decorator frame)
        {
            var child = new Border { MinWidth = 13.3, MinHeight = 7.7 };
            frame.Child = child;
            frame.HorizontalAlignment = HorizontalAlignment.Left;
            frame.VerticalAlignment = VerticalAlignment.Top;
            var window = new Window { Width = 60, Height = 40, Content = frame, ShowActivated = false };
            try
            {
                window.Show();
                window.SetRenderScaling(scaling);
                window.UpdateLayout();
                return (frame.DesiredSize, child.Bounds);
            }
            finally { window.Close(); }
        }

        foreach (var (shape, style) in new[]
                 {
                     (BevelShape.Sunken, ClassicBorderStyle.Sunken), (BevelShape.Window, ClassicBorderStyle.Raised),
                     (BevelShape.ThinRaised, ClassicBorderStyle.ThinRaised), (BevelShape.ThinSunken, ClassicBorderStyle.Sunken),
                 })
        foreach (var thickness in new[] { new Thickness(0), new Thickness(1), new Thickness(2), new Thickness(3), new Thickness(2, 2, 1, 1) })
        foreach (var padding in new[] { new Thickness(0), new Thickness(10, 6), new Thickness(1.5) })
            Laid(new Bevel { Shape = shape, BorderThickness = thickness, Padding = padding })
                .Should().Be(Laid(new ClassicBorderDecorator { BorderStyle = style, BorderThickness = thickness, Padding = padding }),
                    $"{shape}, thickness {thickness}, padding {padding}, at {scaling}");
    }

    [AvaloniaFact]
    public async Task AChangeWhileItIsShownIsDrawn()
    {
        async Task<(Color, int)[]> After(Action<Bevel> change, Action<Bevel>? first = null)
        {
            var bevel = Bevel(BevelShape.Raised);
            bevel.Child = new Border { Background = new SolidColorBrush(Color.Parse("#FFFFFF")) };
            first?.Invoke(bevel);
            return Across(await Drawn(bevel, 1, () => change(bevel)), 12);
        }
        (Color, int)[] Framed(Color a, Color b, Color c, Color d) => [(a, 1), (b, 1), (Colors.White, 36), (c, 1), (d, 1)];

        (await After(_ => { })).Should().Equal(Framed(Highlight, Light, Shadow, DarkShadow));
        (await After(bevel => bevel.Shape = BevelShape.Sunken)).Should().Equal(Framed(Shadow, DarkShadow, Light, Highlight));
        (await After(bevel => bevel.BorderThickness = new Thickness(3)))
            .Should().Equal((Highlight, 1), (Light, 1), (Face, 1), (Colors.White, 34), (Face, 1), (Shadow, 1), (DarkShadow, 1));
        (await After(bevel => bevel.Highlight = new SolidColorBrush(Frame))).Should().Equal(Framed(Frame, Light, Shadow, DarkShadow));
        (await After(bevel => bevel.Light = new SolidColorBrush(Frame))).Should().Equal(Framed(Highlight, Frame, Shadow, DarkShadow));
        (await After(bevel => bevel.Shadow = new SolidColorBrush(Frame))).Should().Equal(Framed(Highlight, Light, Frame, DarkShadow));
        (await After(bevel => bevel.DarkShadow = new SolidColorBrush(Frame))).Should().Equal(Framed(Highlight, Light, Shadow, Frame));
        (await After(bevel => bevel.Background = new SolidColorBrush(Frame), bevel => bevel.Child = null))
            .Should().Equal((Highlight, 1), (Light, 1), (Frame, 36), (Shadow, 1), (DarkShadow, 1));
        (await After(bevel => bevel.Frame = new SolidColorBrush(Light), bevel => bevel.Shape = BevelShape.Pressed))
            .Should().StartWith([(Light, 1), (Shadow, 1)]);
    }

    [AvaloniaFact]
    public async Task ThePointerComingOverAToolbarsButtonIsDrawn()
    {
        var bevel = Bevel(BevelShape.Raised, 1);
        bevel.FlatOnToolbars = true;
        var toolbar = new Panel { Classes = { "toolbar" }, Children = { bevel } };

        Across(await Drawn(toolbar, 1, () => bevel.IsHot = true), 12).Should().Equal((Highlight, 1), (Face, 38), (Shadow, 1));
    }

    [AvaloniaFact]
    public void PressedMovesItsChildDownAndRight()
    {
        Point At(BevelShape shape)
        {
            var child = new Border();
            var bevel = Bevel(shape, 1, child);
            var window = new Window { Width = 60, Height = 40, Content = bevel, ShowActivated = false };
            try
            {
                window.Show();
                window.UpdateLayout();
                return child.Bounds.Position;
            }
            finally { window.Close(); }
        }

        At(BevelShape.Raised).Should().Be(new Point(1, 1));
        At(BevelShape.RaisedDefault).Should().Be(new Point(1, 1));
        At(BevelShape.Pressed).Should().Be(new Point(2, 2));
        At(BevelShape.Held).Should().Be(new Point(2, 2));
    }

    [AvaloniaFact]
    public async Task OnAToolbarItIsFlatUntilThePointerIsOverIt()
    {
        async Task<(Color, int)[]> On(string? toolbar, BevelShape shape, bool hot)
        {
            var bevel = Bevel(shape, 1);
            (bevel.FlatOnToolbars, bevel.IsHot) = (true, hot);
            var host = new Panel { Children = { bevel } };
            if (toolbar is not null) host.Classes.Add(toolbar);
            return Across(await Drawn(host, 1), 12);
        }

        (await On("toolbar", BevelShape.Raised, false)).Should().Equal((Face, 40));
        (await On("toolbar", BevelShape.Raised, true)).Should().Equal((Highlight, 1), (Face, 38), (Shadow, 1));
        (await On("toolbar", BevelShape.Held, false)).Should().Equal((Shadow, 1), (Face, 38), (Highlight, 1));
        (await On(null, BevelShape.Raised, false)).Should().HaveCount(5);
    }
}
