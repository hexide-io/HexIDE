using System;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class FlatScrollBarInputTests
{
    private static void Set(VBFlatScrollBar bar, string name, int value) => bar.TrySetProperty(name, new Vb6Value(value));
    private static (Window Window, VBFlatScrollBar Bar, ContainerRuntimeHarness.RecordingRoot Root, TextBox Text) Host()
    {
        var bar = new VBFlatScrollBar { Width = 160, Height = 17 };
        RepeatTimerDriver.For(bar);
        VBProps.SetName(bar, "Flat1");
        Set(bar, "Max", 100);
        Set(bar, "LargeChange", 10);
        Set(bar, "Value", 50);
        var text = new TextBox { Width = 80, Height = 24 };
        var canvas = new Canvas();
        canvas.Children.Add(bar);
        canvas.Children.Add(text);
        Canvas.SetTop(text, 30);
        var root = new ContainerRuntimeHarness.RecordingRoot { Child = canvas };
        var window = new Window { Width = 240, Height = 210, Content = root };
        window.Show();
        window.UpdateLayout();
        text.Focus();
        root.Calls.Clear();
        return (window, bar, root, text);
    }
    private static Point At(VBFlatScrollBar bar, Window window, double x, double y = 8) => bar.TranslatePoint(new Point(x, y), window)!.Value;

    [AvaloniaFact]
    public void Arrow_track_and_drag_dispatch_measured_events_without_taking_focus()
    {
        var (window, bar, root, text) = Host();
        try
        {
            void Click(double x) { window.MouseDown(At(bar, window, x), MouseButton.Left); window.MouseUp(At(bar, window, x), MouseButton.Left); }
            Click(152);
            bar.Value.Should().Be(51);
            Click(8);
            bar.Value.Should().Be(50);
            Click(125);
            bar.Value.Should().Be(60);
            Set(bar, "Value", 50);
            Click(30);
            bar.Value.Should().Be(40);
            root.Calls.Select(c => c.Name).Should().OnlyContain(n => n == "Flat1_Change");
            text.IsFocused.Should().BeTrue();
            Set(bar, "Value", 50);
            root.Calls.Clear();
            window.MouseDown(At(bar, window, 80), MouseButton.Left);
            root.Calls.Select(c => c.Name).Should().Equal("Flat1_Scroll");
            bar.Value.Should().Be(50);
            foreach (var x in new[] { 90, 100, 110, 120 })
            {
                window.MouseMove(At(bar, window, x));
                bar.Value.Should().Be(new[] { 59, 68, 77, 86 }[(x - 90) / 10]);
            }
            window.MouseUp(At(bar, window, 120), MouseButton.Left);
            root.Calls.Select(c => c.Name).Should().Equal("Flat1_Scroll", "Flat1_Scroll", "Flat1_Scroll", "Flat1_Scroll", "Flat1_Scroll", "Flat1_Change");
            text.IsFocused.Should().BeTrue();
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(1, 152, 8, 49)]
    [InlineData(2, 8, 152, 51)]
    public void Arrows_disables_one_button(int arrows, int blocked, int allowed, int expected)
    {
        var (window, bar, root, _) = Host();
        try
        {
            Set(bar, "Arrows", arrows);
            window.MouseDown(At(bar, window, blocked), MouseButton.Left);
            window.MouseUp(At(bar, window, blocked), MouseButton.Left);
            bar.Value.Should().Be(50);
            root.Calls.Should().BeEmpty();
            window.MouseDown(At(bar, window, allowed), MouseButton.Left);
            RepeatTimerDriver.Stall(TimeSpan.FromMilliseconds(200));
            window.MouseUp(At(bar, window, allowed), MouseButton.Left);
            bar.Value.Should().Be(expected);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Tab_and_keyboard_leave_the_bar_out_of_the_focus_order()
    {
        var (window, bar, _, text) = Host();
        try
        {
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            bar.IsFocused.Should().BeFalse();
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.PageDown, RawInputModifiers.None);
            bar.Value.Should().Be(50);
            text.Focus();
            window.MouseDown(At(bar, window, 152), MouseButton.Left);
            window.MouseUp(At(bar, window, 152), MouseButton.Left);
            text.IsFocused.Should().BeTrue();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Vertical_arrows_step_and_disabled_input_does_nothing()
    {
        var (window, bar, root, _) = Host();
        try
        {
            Set(bar, "Orientation", 0);
            window.UpdateLayout();
            window.MouseDown(At(bar, window, 8, 152), MouseButton.Left);
            RepeatTimerDriver.Stall(TimeSpan.FromMilliseconds(200));
            window.MouseUp(At(bar, window, 8, 152), MouseButton.Left);
            bar.Value.Should().Be(51);
            bar.IsEnabled = false;
            root.Calls.Clear();
            window.MouseDown(At(bar, window, 8, 8), MouseButton.Left);
            window.MouseUp(At(bar, window, 8, 8), MouseButton.Left);
            bar.Value.Should().Be(51);
            root.Calls.Should().BeEmpty();
        }
        finally { window.Close(); }
    }

    // Measured: a held track pages at the same times as an arrow, until the thumb is under the pointer, and goes on when the pointer does (#8932).
    [AvaloniaTheory]
    [InlineData(130, 10, 140)]
    [InlineData(30, -10, 20)]
    public void A_held_track_pages_until_the_thumb_is_under_the_pointer(int at, int page, int on)
    {
        var (window, bar, _, _) = Host();
        try
        {
            window.MouseDown(At(bar, window, at), MouseButton.Left);
            var repeat = RepeatTimerDriver.For(bar);
            repeat.IsEnabled.Should().BeTrue();
            repeat.Interval.Should().Be(TimeSpan.FromMilliseconds(400));
            bar.Value.Should().Be(50 + page);
            RepeatTimerDriver.Tick(repeat);
            bar.Value.Should().Be(50 + 2 * page);
            for (var tick = 0; tick < 10; tick++) RepeatTimerDriver.Tick(repeat);
            bar.Value.Should().NotBe(0).And.NotBe(100);
            var there = bar.Value;
            RepeatTimerDriver.Tick(repeat);
            bar.Value.Should().Be(there);
            window.MouseMove(At(bar, window, on), RawInputModifiers.LeftMouseButton);
            RepeatTimerDriver.Tick(repeat);
            bar.Value.Should().Be(there + page);
            window.MouseUp(At(bar, window, on), MouseButton.Left);
            repeat.IsEnabled.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    // Measured: it pauses while the pointer is off the bar or over another part, and doesn't turn round (#8932).
    [AvaloniaTheory]
    [InlineData(152, 1)]
    [InlineData(130, 10)]
    public void A_held_bar_steps_only_while_the_pointer_is_over_the_part_that_was_pressed(int at, int step)
    {
        var (window, bar, _, _) = Host();
        try
        {
            void Tick(Point point)
            {
                window.MouseMove(point, RawInputModifiers.LeftMouseButton);
                RepeatTimerDriver.Tick(RepeatTimerDriver.For(bar));
            }
            var there = At(bar, window, at);
            var repeat = RepeatTimerDriver.For(bar);
            window.MouseDown(there, MouseButton.Left);
            bar.Value.Should().Be(50 + step);

            Tick(there + new Point(0, 100));
            bar.Value.Should().Be(50 + step, "the pointer is off the bar");
            Tick(At(bar, window, 20));
            bar.Value.Should().Be(50 + step, "the pointer is behind the thumb");
            Tick(there);
            bar.Value.Should().Be(50 + 2 * step);

            window.MouseUp(there, MouseButton.Left);
            repeat.IsEnabled.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Held_arrow_repeats_and_release_stops_it()
    {
        var (window, bar, root, _) = Host();
        try
        {
            window.MouseDown(At(bar, window, 152), MouseButton.Left);
            var repeat = RepeatTimerDriver.For(bar);
            repeat.IsEnabled.Should().BeTrue();
            repeat.Interval.Should().Be(TimeSpan.FromMilliseconds(400));
            bar.Value.Should().Be(51);
            // Measured: the second step comes 0.4 s after the first, and then one every 63 ms (#8932), so eleven in a second (#1097).
            for (var tick = 0; tick < 10; tick++)
            {
                RepeatTimerDriver.Tick(repeat);
                repeat.Interval.Should().Be(TimeSpan.FromMilliseconds(63));
            }
            RepeatTimerDriver.Stall(TimeSpan.FromMilliseconds(200));
            bar.Value.Should().Be(61);
            root.Calls.Select(c => c.Name).Should().Equal(Enumerable.Repeat("Flat1_Change", 11));
            window.MouseUp(At(bar, window, 152), MouseButton.Left);
            repeat.IsEnabled.Should().BeFalse();
            RepeatTimerDriver.Tick(repeat);
            bar.Value.Should().Be(61);
            root.Calls.Should().HaveCount(11);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Drawing_has_checkerboard_outline_hover_drag_and_disabled_states(int appearance)
    {
        var (window, bar, _, _) = Host();
        try
        {
            Set(bar, "Appearance", appearance);
            int Pixel(int x, int y)
            {
                window.UpdateLayout();
                window.CaptureRenderedFrame()?.Dispose();
                using var bitmap = window.CaptureRenderedFrame();
                bitmap.Should().NotBeNull();
                using var buffer = bitmap!.Lock();
                var point = At(bar, window, x, y);
                return Marshal.ReadInt32(buffer.Address, (int)point.Y * buffer.RowBytes + (int)point.X * 4) & 0xffffff;
            }
            Pixel(25, 5).Should().NotBe(Pixel(26, 5));
            Pixel(0, 5).Should().Be(appearance == 0 ? 0xe3e3e3 : 0xa0a0a0);
            Pixel(8, 8).Should().Be(0x000000);
            Set(bar, "Arrows", 2);
            Pixel(8, 8).Should().Be(0xa0a0a0);
            Set(bar, "Arrows", 1);
            Pixel(152, 8).Should().Be(0xa0a0a0);
            Pixel(8, 8).Should().Be(0x000000);
            Set(bar, "Arrows", 0);
            window.MouseMove(At(bar, window, 8));
            if (appearance == 2) Pixel(0, 5).Should().Be(0xffffff);
            if (appearance == 1)
            {
                var face = ((ISolidColorBrush)VBColor.FromSystemColor(VbSystemColor.Btnface).ToBrush()).Color;
                Pixel(1, 5).Should().Be((face.R << 16) | (face.G << 8) | face.B);
            }
            window.MouseDown(At(bar, window, 80), MouseButton.Left);
            Pixel(80, 5).Should().Be(0xa0a0a0);
            window.MouseUp(At(bar, window, 80), MouseButton.Left);
            bar.IsEnabled = false;
            Pixel(80, 5).Should().NotBe(Pixel(81, 5));
        }
        finally { window.Close(); }
    }
}
