using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class AnimationDrawingTests : WindowTestFixture
{
    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight = 3015
           ClientWidth = 4560
           Begin MSComCtl2.Animation Animation1
              Left = 120
              Top = 120
              Width = 2400
              Height = 1200
           End
           Begin MSComCtl2.Animation Animation2
              Left = 1800
              Top = 120
              Width = 2400
              Height = 1200
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private static string Clip(int width = 260)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".avi");
        // Bottom-up 24-bit rows: magenta background, red foreground at x=1.
        int stride = (width * 3 + 3) & ~3;
        var frame = new byte[stride * 2];
        for (int y = 0; y < 2; y++)
            for (int x = 0; x < width; x++)
            {
                frame[y * stride + x * 3] = (byte)(x == 1 ? 0 : 255);
                frame[y * stride + x * 3 + 2] = 255;
            }
        File.WriteAllBytes(path, AnimationRuntimeTests.Avi(24, 0, [frame], width));
        return path;
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Open_changes_only_the_window_size_and_Close_collapses_it(bool center)
    {
        var (canvas, _, _, _) = ContainerRuntimeHarness.Laid(Form);
        var animation = (VBAnimation)ContainerRuntimeHarness.Child(canvas, "Animation1");
        animation.LoadProperties([("Center", new Vb6Value(center))]);
        var path = Clip();
        try
        {
            animation.Call("Open", [new Vb6Value(path)]);
            canvas.UpdateLayout();
            animation.Bounds.Should().Be(new Rect(8, 8, center ? 160 : 260, center ? 80 : 2));
            animation.Width.Should().Be(160);
            animation.Height.Should().Be(80);
            Draw(animation, 160, 80).Should().Contain(color => color.A != 0);
            animation.Call("Close", []);
            canvas.UpdateLayout();
            animation.Bounds.Size.Should().Be(new Size(0, 0));
            animation.Width.Should().Be(0);
            animation.Height.Should().Be(0);
        }
        finally { animation.Call("Close", []); File.Delete(path); }
    }

    [AvaloniaTheory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public async Task Draws_background_foreground_and_centered_bands(bool center, int backStyle)
    {
        var animation = new VBAnimation { Width = 6, Height = 4 };
        animation.LoadProperties([("Center", new Vb6Value(center)), ("BackStyle", new Vb6Value((long)backStyle)),
            ("BackColor", new Vb6Value(65280L))]);
        var path = Clip(4);
        try
        {
            animation.Call("Open", [new Vb6Value(path)]);
            animation.Call("Play", [new Vb6Value(1L), new Vb6Value(0L), new Vb6Value(0L)]);
            await animation.Seeking;
            animation.Measure(new Size(6, 4));
            animation.Arrange(new Rect(0, 0, 6, 4));
            var pixels = Draw(animation, 6, 4);
            Color Pixel(int x, int y) => pixels[y * 6 + x];
            int left = center ? 1 : 0, top = center ? 1 : 0;
            Pixel(left, top).Should().Be(backStyle == 0 ? Colors.Lime : Colors.Magenta);
            Pixel(left + 1, top).Should().Be(Colors.Red);
            if (center) Pixel(0, 0).Should().Be(Colors.Lime);
        }
        finally { animation.Call("Close", []); File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task Center_clips_a_larger_frame_without_scaling_it()
    {
        var animation = new VBAnimation { Width = 2, Height = 2 };
        animation.LoadProperties([("Center", new Vb6Value(true)), ("BackStyle", new Vb6Value(1L))]);
        var path = Clip(4);
        try
        {
            animation.Call("Open", [new Vb6Value(path)]);
            animation.Call("Play", [new Vb6Value(1L), new Vb6Value(0L), new Vb6Value(0L)]);
            await animation.Seeking;
            animation.Measure(new Size(2, 2));
            animation.Arrange(new Rect(0, 0, 2, 2));
            Draw(animation, 4, 2).Take(4).Should().Equal(Colors.Red, Colors.Magenta,
                Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
        }
        finally { animation.Call("Close", []); File.Delete(path); }
    }

    // See "Which frame is left showing" in docs/vb6-fidelity-oracle/in-box-controls-the-animation.md.
    [AvaloniaFact]
    public async Task Rendered_frame_follows_Play_ranges_ticks_and_Stop()
    {
        var animation = new VBAnimation { Width = 1, Height = 2 };
        animation.LoadProperties([("BackStyle", new Vb6Value(1L))]);
        var path = NumberedClip();
        try
        {
            animation.Call("Open", [new Vb6Value(path)]);
            animation.Measure(new Size(1, 2));
            animation.Arrange(new Rect(0, 0, 1, 2));
            async Task PlayRange(long count, long start, long end)
            {
                Play(animation, count, start, end);
                await animation.Seeking;
            }
            void Frame(int index) => Draw(animation, 1, 2)[0].Should().Be(FrameColor(index));
            await PlayRange(1, 3, 3); Frame(3);
            await PlayRange(1, 9, 9); Frame(9);
            await PlayRange(1, 20, 20); Frame(9);
            await PlayRange(1, 5, 2); animation.AdvanceFrame(); Frame(5);
            await PlayRange(1, 0, -1);
            for (int i = 0; i < 10; i++) animation.AdvanceFrame();
            Frame(9);
            await PlayRange(2, 7, 9);
            for (int i = 0; i < 6; i++) animation.AdvanceFrame();
            Frame(9);
            await PlayRange(-1, 0, -1); animation.AdvanceFrame(); Frame(1);
            animation.Call("Stop", []); animation.AdvanceFrame(); Frame(1);
        }
        finally { animation.Call("Close", []); File.Delete(path); }
    }

    // #6476 keeps the previously drawn frame until the seek lands. What VB6 shows meanwhile is unmeasured.
    [AvaloniaFact]
    public Task Play_returns_before_showing_its_start_frame() => WithNumberedClip(async animation =>
    {
        Play(animation, 1, 3, 3);
        await animation.Seeking;

        Play(animation, -1, 5, 9);
        Draw(animation, 1, 2)[0].Should().Be(FrameColor(3));
        animation.IsPlaying.Should().BeFalse();

        await animation.Seeking;
        Draw(animation, 1, 2)[0].Should().Be(FrameColor(5));
        animation.IsPlaying.Should().BeTrue();
    });

    [AvaloniaFact]
    public Task Stop_before_the_seek_lands_keeps_the_start_frame() => WithNumberedClip(async animation =>
    {
        Play(animation, -1, 5, 9);
        animation.Call("Stop", []);
        await animation.Seeking;

        Draw(animation, 1, 2)[0].Should().Be(FrameColor(5));
        animation.IsPlaying.Should().BeFalse();
    });

    [AvaloniaFact]
    public Task Open_before_the_seek_lands_keeps_the_replacement_blank() => WithNumberedClip(async animation =>
    {
        var replacement = Clip(1);
        try
        {
            Play(animation, -1, 5, 9);
            animation.Call("Open", [new Vb6Value(replacement)]);
            await animation.Seeking;

            Draw(animation, 1, 2)[0].Should().Be(Colors.Lime);
            animation.IsPlaying.Should().BeFalse();
        }
        finally { File.Delete(replacement); }
    });

    [AvaloniaFact]
    public Task A_second_Play_leaves_its_own_start_frame() => WithNumberedClip(async animation =>
    {
        Play(animation, -1, 7, 9);
        Play(animation, 1, 3, 3);
        await animation.Seeking;

        Draw(animation, 1, 2)[0].Should().Be(FrameColor(3));
        animation.IsPlaying.Should().BeFalse();
    });

    [AvaloniaFact]
    public Task Close_before_the_seek_lands_keeps_playback_stopped() => WithNumberedClip(async animation =>
    {
        Play(animation, -1, 5, 9);
        animation.Call("Close", []);
        await animation.Seeking;

        animation.LoadedClip.Should().BeNull();
        animation.IsPlaying.Should().BeFalse();
    });

    // A decode's exception lands in a posted callback with no VB code on the stack, where escaping would end the IDE
    // (#6502). The landing logs it and shows no frame.
    [AvaloniaFact]
    public Task A_seek_that_throws_shows_no_frame_and_keeps_the_exception_in() => WithNumberedClip(async animation =>
    {
        Play(animation, 1, 3, 3);
        await animation.Seeking;
        Draw(animation, 1, 2)[0].Should().Be(FrameColor(3));
        animation.SeekDecode = (_, _, _, _) => throw new InvalidOperationException("a decode that fails");
        Exception? escaped = null;
        void OnUnhandled(object? sender, DispatcherUnhandledExceptionEventArgs args)
        {
            escaped = args.Exception;
            args.Handled = true;
        }
        Dispatcher.UIThread.UnhandledException += OnUnhandled;
        try
        {
            Play(animation, -1, 5, 9);
            await animation.Seeking;
        }
        finally { Dispatcher.UIThread.UnhandledException -= OnUnhandled; }

        escaped.Should().BeNull();
        Draw(animation, 1, 2)[0].Should().Be(Colors.Lime);
        animation.IsPlaying.Should().BeFalse();
    });

    [AvaloniaFact]
    public async Task Detaching_before_the_seek_lands_keeps_the_start_frame()
    {
        var (canvas, _, _, _) = ContainerRuntimeHarness.Laid(Form);
        var animation = (VBAnimation)ContainerRuntimeHarness.Child(canvas, "Animation1");
        animation.LoadProperties([("BackStyle", new Vb6Value(1L)), ("BackColor", new Vb6Value(65280L))]);
        var path = NumberedClip();
        try
        {
            animation.Call("Open", [new Vb6Value(path)]);
            canvas.UpdateLayout();
            Play(animation, -1, 5, 9);
            canvas.Children.Remove(animation).Should().BeTrue();
            await animation.Seeking;

            Draw(animation, 1, 2)[0].Should().Be(FrameColor(5));
            animation.IsPlaying.Should().BeFalse();
        }
        finally { animation.Call("Close", []); File.Delete(path); }
    }

    private static async Task WithNumberedClip(Func<VBAnimation, Task> check)
    {
        var animation = new VBAnimation { Width = 1, Height = 2 };
        animation.LoadProperties([("BackStyle", new Vb6Value(1L)), ("BackColor", new Vb6Value(65280L))]);
        var path = NumberedClip();
        try
        {
            animation.Call("Open", [new Vb6Value(path)]);
            animation.Measure(new Size(1, 2));
            animation.Arrange(new Rect(0, 0, 1, 2));
            await check(animation);
        }
        finally { animation.Call("Close", []); File.Delete(path); }
    }

    private static string NumberedClip()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".avi");
        File.WriteAllBytes(path, AnimationRuntimeTests.Avi(24, 0,
            Enumerable.Range(0, 10).Select(n => new byte[] { (byte)(n * 20), 0, 255, 0, (byte)(n * 20), 0, 255, 0 }).ToArray()));
        return path;
    }

    private static void Play(VBAnimation animation, long count, long start, long end) =>
        animation.Call("Play", [new Vb6Value(count), new Vb6Value(start), new Vb6Value(end)]);

    private static Color FrameColor(int index) => Color.FromRgb(255, 0, (byte)(index * 20));

    private static Color[] Draw(VBAnimation animation, int width, int height)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
        bitmap.Render(animation);
        return ReadColors(bitmap);
    }

    private static Color[] ReadColors(Bitmap bitmap)
    {
        int width = bitmap.PixelSize.Width, height = bitmap.PixelSize.Height;
        using var converted = new WriteableBitmap(bitmap.PixelSize, new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        var pixels = new byte[width * height * 4];
        using (var buffer = converted.Lock())
        {
            // This overload transcodes the native renderer's pixel and alpha formats.
            bitmap.CopyPixels(buffer);
            for (int row = 0; row < height; row++)
                Marshal.Copy(buffer.Address + row * buffer.RowBytes, pixels, row * width * 4, width * 4);
        }
        return Enumerable.Range(0, width * height)
            .Select(i => Color.FromArgb(pixels[i * 4 + 3], pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4]))
            .ToArray();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Readback_compares_colours_in_either_channel_order(bool rgba)
    {
        using var bitmap = new WriteableBitmap(new PixelSize(1, 2), new Vector(96, 96),
            rgba ? PixelFormat.Rgba8888 : PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        byte[] pixel = rgba ? [255, 0, 40, 255] : [40, 0, 255, 255];
        using (var buffer = bitmap.Lock())
            for (int row = 0; row < 2; row++)
                Marshal.Copy(pixel, 0, buffer.Address + row * buffer.RowBytes, pixel.Length);
        ReadColors(bitmap).Should().Equal(Color.FromRgb(255, 0, 40), Color.FromRgb(255, 0, 40));
    }

    [AvaloniaTheory]
    [InlineData("MSComCtl2.Animation")]
    [InlineData("VB.TextBox")]
    public void Earlier_control_covers_neighbour_and_hits_only_its_resized_window(string type)
    {
        var (canvas, recorder, _, _) = ContainerRuntimeHarness.Recorded(Form.Replace("Begin MSComCtl2.Animation Animation2", $"Begin {type} Animation2"));
        var animation = (VBAnimation)ContainerRuntimeHarness.Child(canvas, "Animation1");
        var neighbour = ContainerRuntimeHarness.Child(canvas, "Animation2");
        var window = (Window)TopLevel.GetTopLevel(animation)!;
        var path = Clip();
        try
        {
            animation.Call("Open", [new Vb6Value(path)]);
            canvas.UpdateLayout();
            animation.ZIndex.Should().BeGreaterThan(neighbour.ZIndex);
            recorder.Calls.Clear();
            var point = animation.TranslatePoint(new Point(122, 1), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            recorder.Calls.Should().Contain(c => c.Name == "Animation1_Click");
            recorder.Calls.Should().NotContain(c => c.Name == "Animation2_Click");
            recorder.Calls.Clear();
            point = animation.TranslatePoint(new Point(122, 20), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            recorder.Calls.Should().Contain(c => c.Name == "Animation2_Click");
            animation.Call("Close", []);
            canvas.UpdateLayout();
            recorder.Calls.Clear();
            point = animation.TranslatePoint(new Point(122, 1), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            recorder.Calls.Should().Contain(c => c.Name == "Animation2_Click");
            recorder.Calls.Should().NotContain(c => c.Name == "Animation1_Click");
        }
        finally { animation.Call("Close", []); File.Delete(path); }
    }
}
