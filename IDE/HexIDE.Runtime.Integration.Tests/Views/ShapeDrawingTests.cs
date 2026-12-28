using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;
using static HexIDE.Runtime.Integration.Tests.Views.ShapeControlTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

// The 40-by-40 Shape and GetPixel steps in https://github.com/hexide-io/HexIDE/issues/8351.
public class ShapeDrawingTests : WindowTestFixture
{
    private const string BlackBorder = "   BorderColor = &H00000000&";
    private const uint Backdrop = 0xF0F0F0;

    public static TheoryData<string, string, uint, uint> EdgeSteps => new()
    {
        { "", "", 0, Backdrop },
        { "Shape1.FillStyle = 0\nShape1.FillColor = vbRed", "FillStyle = 0\nFillColor = &H000000FF&", 0, 0xFF0000 },
        { "Shape1.FillColor = vbBlue", "FillStyle = 0\nFillColor = &H00FF0000&", 0, 0x0000FF },
        { "Shape1.BackStyle = 1\nShape1.BackColor = vbGreen", "FillStyle = 0\nFillColor = &H00FF0000&\nBackStyle = 1\nBackColor = &H0000FF00&", 0, 0x0000FF },
        { "Shape1.FillStyle = 1", "BackStyle = 1\nBackColor = &H0000FF00&", 0, 0x00FF00 },
        { "Shape1.BackStyle = 0", "", 0, Backdrop },
        { "Shape1.BorderColor = vbRed\nShape1.BorderWidth = 3", "BorderColor = &H000000FF&\nBorderWidth = 3", 0xFF0000, Backdrop },
        { "Shape1.BorderStyle = 0", "BorderStyle = 0", Backdrop, Backdrop },
        { "Shape1.FillStyle = 0", "BorderStyle = 0\nFillStyle = 0\nFillColor = &H00FF0000&", 0x0000FF, 0x0000FF },
        { "Shape1.BorderStyle = 1\nShape1.Shape = 3", "BorderColor = &H000000FF&\nBorderWidth = 3\nFillStyle = 0\nFillColor = &H00FF0000&\nShape = 3", 0xFF0000, 0x0000FF },
    };

    [AvaloniaTheory]
    [MemberData(nameof(EdgeSteps))]
    public void The_saved_shape_draws_the_measured_edge_and_inside(string step, string saved, uint edge, uint inside)
    {
        var properties = saved.Contains("BorderColor", StringComparison.Ordinal) ? saved : BlackBorder + "\n" + saved;
        var (canvas, window, _, _) = ContainerRuntimeHarness.Laid(Form(Shape(properties)));
        canvas.Background = new SolidColorBrush(Color.FromUInt32(0xFF000000 | Backdrop));

        CheckPixels(window, canvas, step, edge, inside);
    }

    [AvaloniaFact]
    public async Task Runtime_changes_redraw_the_Shape_through_the_measured_steps()
    {
        var (canvas, window, ctx, env) = ContainerRuntimeHarness.Laid(Form(Shape(BlackBorder)));
        canvas.Background = new SolidColorBrush(Color.FromUInt32(0xFF000000 | Backdrop));

        foreach (var row in EdgeSteps)
        {
            var (step, _, edge, inside) = row.Data;
            if (step.Length > 0)
                await ContainerRuntimeHarness.Run(ctx, env, step + "\n");
            CheckPixels(window, canvas, step, edge, inside);
        }

        // HexIDE draws with Copy Pen even when the stored mode is changed (#8351).
        await ContainerRuntimeHarness.Run(ctx, env, "Shape1.DrawMode = 7\n");
        CheckPixels(window, canvas, "Shape1.DrawMode = 7", 0xFF0000, 0x0000FF);
    }

    private static void CheckPixels(Window window, Canvas canvas, string step, uint edge, uint inside)
    {
        Pixel(window, canvas, 60, 40).Should().Be(inside, step);
        Pixel(window, canvas, 40, 40).Should().Be(edge, step);
        if (step.EndsWith("BorderWidth = 3", StringComparison.Ordinal))
            Pixel(window, canvas, 41, 40).Should().Be(0xFF0000);
        if (step.EndsWith("Shape = 3", StringComparison.Ordinal))
            Pixel(window, canvas, 41, 21).Should().Be(Backdrop);
    }

    private static uint Pixel(Window window, Canvas canvas, int x, int y)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame was rendered");
        using var buffer = frame.Lock();
        var origin = canvas.TranslatePoint(new Point(0, 0), window) ?? throw new InvalidOperationException("not in the window");
        var offset = ((int)origin.Y + y) * buffer.RowBytes + ((int)origin.X + x) * 4;
        uint At(int i) => Marshal.ReadByte(buffer.Address, offset + i);
        return buffer.Format == PixelFormat.Bgra8888
            ? (At(2) << 16) | (At(1) << 8) | At(0)
            : (At(0) << 16) | (At(1) << 8) | At(2);
    }
}
