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

    private static async Task<Color[,]> Drawn(Control content, double scaling, Action<Window>? then = null)
    {
        var window = new Window { Width = 60, Height = 40, Background = new SolidColorBrush(Behind), Content = content, ShowActivated = false };
        try
        {
            window.Show();
            window.SetRenderScaling(scaling);
            window.UpdateLayout();
            then?.Invoke(window);
            Dispatcher.UIThread.RunJobs();
            var size = new PixelSize((int)(60 * scaling), (int)(40 * scaling));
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

    // The colours met from the left edge to the right one across the middle, each with how many device pixels it takes.
    private static (Color Colour, int Width)[] Across(Color[,] pixels, int y)
    {
        var runs = new List<(Color, int)>();
        for (var x = 0; x < pixels.GetLength(0) && pixels[x, y] != Behind; x++)
            if (runs.Count > 0 && runs[^1].Item1 == pixels[x, y]) runs[^1] = (runs[^1].Item1, runs[^1].Item2 + 1);
            else runs.Add((pixels[x, y], 1));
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
            var across = Across(pixels, (int)(12 * scaling));
            across.Select(run => run.Colour).Should().Equal(expected, $"{shape} at {scaling}");
            across.Select(run => run.Width).Should().Equal([outer, inner, (int)(40 * scaling) - 2 * (outer + inner), inner, outer], $"{shape} at {scaling}");
        }
    }

    [AvaloniaTheory]
    [InlineData(1.0, 1)]
    [InlineData(1.25, 1)]
    [InlineData(1.5, 2)]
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

        // Its edges' room is left clear, as the core look has always had it.
        pixels[1, 12].Should().Be(Behind);
        pixels[2, 12].Should().Be(Face);
        pixels[37, 12].Should().Be(Face);
        pixels[38, 12].Should().Be(Behind);
    }

    [AvaloniaFact]
    public async Task WithNoThicknessItDrawsNoEdge() =>
        Across(await Drawn(Bevel(BevelShape.Raised, 0), 1), 12).Should().Equal((Face, 40));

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
