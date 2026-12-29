using System.Linq;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Controls;

// An HScrollBar and a VScrollBar (#8906). VB6 SP6's pixels are in the oracle's page on them.
public partial class CaptionAndFrameLookTests
{
    // A map of a VScrollBar is turned, so its top is at the left.
    private static string[] Bar(Look look, bool upright, int length, int thickness) => upright
        ? [.. Enumerable.Range(0, thickness).Select(x => string.Concat(look.Map(x, 0, 1, length)))] : look.Map(0, 0, length, thickness);

    [AvaloniaTheory]
    [InlineData(161, 0, 32767, 1, 0, 17, 17)]
    [InlineData(161, 0, 32767, 2, 0, 17, 8)]
    [InlineData(161, 0, 32766, 1, 0, 17, 8)]
    [InlineData(161, 0, 32767, 3000, 0, 17, 11)]
    [InlineData(161, 0, 32767, 32767, 0, 17, 63)]
    [InlineData(161, -32768, 32767, 20000, -32768, 17, 30)]
    [InlineData(161, 0, 100, 1, 0, 17, 8)]
    [InlineData(161, 0, 100, 1, 50, 76, 8)]
    [InlineData(161, 0, 100, 1, 100, 136, 8)]
    [InlineData(161, 0, 10, 1, 5, 74, 12)]
    [InlineData(161, 0, 10, 10, 3, 36, 63)]
    [InlineData(161, 0, 3, 1, 1, 49, 32)]
    [InlineData(161, 0, 100, 200, 50, 38, 85)]
    [InlineData(161, 0, 1000, 100, 333, 55, 12)]
    [InlineData(161, 100, 0, 10, 25, 103, 12)]
    [InlineData(161, -50, 50, 10, 0, 74, 12)]
    [InlineData(161, 5, 5, 1, 5, 17, 127)]
    [InlineData(161, 0, 100, 30000, 50, 17, 127)]
    [InlineData(60, 0, 100, 10, 50, 26, 8)]
    [InlineData(48, 0, 100, 10, 50, 20, 8)]
    [InlineData(43, 0, 100, 10, 50, 17, 8)]
    [InlineData(42, 0, 100, 10, 0, 17, 8)]
    [InlineData(41, 0, 100, 10, 0, 0, 0)]
    [InlineData(51, 0, 32767, 1, 0, 17, 17)]
    [InlineData(50, 0, 32767, 1, 0, 0, 0)]
    public void The_thumb_is_where_VB6_has_it(int length, int min, int max, int page, int value, int start, int size)
    {
        foreach (var upright in new[] { false, true })
            Show(upright ? "VScrollBar" : "HScrollBar", upright ? 17 : length, upright ? length : 17,
                $"Min = {min}: Max = {max}: LargeChange = {page}: Value = {value}", look =>
                {
                    // Between the buttons, the track is white here. The thumb begins with a light pixel and ends with a dark one.
                    var row = Bar(look, upright, length, 17)[3][17..^17];
                    var (from, to) = (row.IndexOf('l'), row.LastIndexOf('d'));
                    (from < 0 ? (0, 0) : (from + 17, to - from + 1)).Should().Be((start, size));
                    // What takes the mouse is at most a pixel off.
                    var thumb = look.Find<Avalonia.Controls.Primitives.Thumb>();
                    if (size > 0 && min != max)
                    {
                        var bar = look.Find<VBScrollBar>();
                        var (origin, extent) = (thumb.TranslatePoint(default, bar)!.Value, thumb.Bounds.Size);
                        (upright ? origin.Y : origin.X).Should().BeApproximately(start, 1);
                        (upright ? extent.Height : extent.Width).Should().BeApproximately(size, 1);
                    }
                });
    }

    [AvaloniaFact]
    public void The_whole_bar_is_drawn_as_in_VB6()
    {
        Show("HScrollBar", 60, 17, "Max = 100: LargeChange = 10: Value = 50", look => Bar(look, false, 60, 17).Should().Equal(
            "lllllllllllllllldsssssssssllllllldssssssssslllllllllllllllld",
            "l..............sd         l.....sd         l..............sd",
            "l.             sd.........l.    sd.........l.             sd",
            "l.             sd.........l.    sd.........l.             sd",
            "l.             sd.........l.    sd.........l.             sd",
            "l.      #      sd.........l.    sd.........l.     #       sd",
            "l.     ##      sd.........l.    sd.........l.     ##      sd",
            "l.    ###      sd.........l.    sd.........l.     ###     sd",
            "l.   ####      sd.........l.    sd.........l.     ####    sd",
            "l.    ###      sd.........l.    sd.........l.     ###     sd",
            "l.     ##      sd.........l.    sd.........l.     ##      sd",
            "l.      #      sd.........l.    sd.........l.     #       sd",
            "l.             sd.........l.    sd.........l.             sd",
            "l.             sd.........l.    sd.........l.             sd",
            "l.             sd.........l.    sd.........l.             sd",
            "lsssssssssssssssd         lssssssd         lsssssssssssssssd",
            "dddddddddddddddddsssssssssddddddddsssssssssddddddddddddddddd"));
        Show("VScrollBar", 17, 60, "Max = 100: LargeChange = 10: Value = 50", look => Bar(look, true, 60, 17).Should().Equal(
            "lllllllllllllllldsssssssssllllllldssssssssslllllllllllllllld",
            "l..............sd         l.....sd         l..............sd",
            "l.             sd.........l.    sd.........l.             sd",
            "l.             sd.........l.    sd.........l.             sd",
            "l.             sd.........l.    sd.........l.             sd",
            "l.       #     sd.........l.    sd.........l.     #       sd",
            "l.      ##     sd.........l.    sd.........l.     ##      sd",
            "l.     ###     sd.........l.    sd.........l.     ###     sd",
            "l.    ####     sd.........l.    sd.........l.     ####    sd",
            "l.     ###     sd.........l.    sd.........l.     ###     sd",
            "l.      ##     sd.........l.    sd.........l.     ##      sd",
            "l.       #     sd.........l.    sd.........l.     #       sd",
            "l.             sd.........l.    sd.........l.             sd",
            "l.             sd.........l.    sd.........l.             sd",
            "l.             sd.........l.    sd.........l.             sd",
            "lsssssssssssssssd         lssssssd         lsssssssssssssssd",
            "dddddddddddddddddsssssssssddddddddsssssssssddddddddddddddddd"));
    }

    [AvaloniaFact]
    public void A_small_one_has_two_smaller_buttons()
    {
        Show("VScrollBar", 17, 25, "Max = 100: LargeChange = 10", look => Bar(look, true, 25, 17).Should().Equal(
            "llllllllllldsllllllllllld",
            "l.........sd l.........sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "l.    #   sd.l.  #     sd",
            "l.   ##   sd.l.  ##    sd",
            "l.  ###   sd.l.  ###   sd",
            "l.   ##   sd.l.  ##    sd",
            "l.    #   sd.l.  #     sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "lssssssssssd lssssssssssd",
            "ddddddddddddsdddddddddddd"));
        Show("HScrollBar", 25, 17, "Max = 100: LargeChange = 10", look => Bar(look, false, 25, 17).Should().Equal(
            "llllllllllldsllllllllllld",
            "l.........sd l.........sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "l.    #   sd.l.   #    sd",
            "l.   ##   sd.l.   ##   sd",
            "l.  ###   sd.l.   ###  sd",
            "l.   ##   sd.l.   ##   sd",
            "l.    #   sd.l.   #    sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "l.        sd.l.        sd",
            "lssssssssssd lssssssssssd",
            "ddddddddddddsdddddddddddd"));
        Show("VScrollBar", 9, 60, "Max = 100: LargeChange = 10: Value = 50", look => Bar(look, true, 60, 9).Should().Equal(
            "lllllllllllllllldsssssssssllllllldssssssssslllllllllllllllld",
            "l..............sd         l.....sd         l..............sd",
            "l.             sd.........l.    sd.........l.             sd",
            "l.       #     sd.........l.    sd.........l.     #       sd",
            "l.      ##     sd.........l.    sd.........l.     ##      sd",
            "l.       #     sd.........l.    sd.........l.     #       sd",
            "l.             sd.........l.    sd.........l.             sd",
            "lsssssssssssssssd         lssssssd         lsssssssssssssssd",
            "dddddddddddddddddsssssssssddddddddsssssssssddddddddddddddddd"));
        Show("HScrollBar", 50, 12, "Max = 100: LargeChange = 10", look => Bar(look, false, 50, 12).Should().Equal(
            "lllllllllllllllldllllllldsssssssslllllllllllllllld",
            "l..............sdl.....sd        l..............sd",
            "l.             sdl.    sd........l.             sd",
            "l.      #      sdl.    sd........l.     #       sd",
            "l.     ##      sdl.    sd........l.     ##      sd",
            "l.    ###      sdl.    sd........l.     ###     sd",
            "l.     ##      sdl.    sd........l.     ##      sd",
            "l.      #      sdl.    sd........l.     #       sd",
            "l.             sdl.    sd........l.             sd",
            "l.             sdl.    sd........l.             sd",
            "lsssssssssssssssdlssssssd        lsssssssssssssssd",
            "dddddddddddddddddddddddddssssssssddddddddddddddddd"));
    }

    [AvaloniaFact]
    public void Disabled_it_has_no_thumb_and_grey_arrows() =>
        Show("VScrollBar", 17, 61, "Enabled = 0", look => Bar(look, true, 61, 17).Should().Equal(
            "lllllllllllllllldssssssssssssssssssssssssssslllllllllllllllld",
            "l..............sd                           l..............sd",
            "l.             sd...........................l.             sd",
            "l.             sd...........................l.             sd",
            "l.             sd...........................l.             sd",
            "l.       s     sd...........................l.     s       sd",
            "l.      ss.    sd...........................l.     ss      sd",
            "l.     sss.    sd...........................l.     sss     sd",
            "l.    ssss.    sd...........................l.     ssss    sd",
            "l.     sss.    sd...........................l.     sss..   sd",
            "l.      ss.    sd...........................l.     ss..    sd",
            "l.       s.    sd...........................l.     s..     sd",
            "l.        .    sd...........................l.      .      sd",
            "l.             sd...........................l.             sd",
            "l.             sd...........................l.             sd",
            "lsssssssssssssssd                           lsssssssssssssssd",
            "dddddddddddddddddsssssssssssssssssssssssssssddddddddddddddddd"));

    // VB6 draws a control in a disabled container as if it were enabled (measured, #7788).
    [AvaloniaFact]
    public void In_a_disabled_Frame_it_keeps_its_thumb_and_black_arrows() => Show("Frame", 121, 60, "Caption = \"\": Enabled = 0", look =>
    {
        look.Find<VBScrollBar>().IsEffectivelyEnabled.Should().BeFalse();
        look.Map(10, 28, 25, 1).Should().Equal("l.   ####      sdl.      ");
        look.Map(10, 28, 100, 1)[0].Should().EndWith("sd");
    }, inner: "Begin VB.HScrollBar k\n Height = 255\n Left = 150\n Top = 300\n Width = 1500\n End");

    [AvaloniaFact]
    public void The_held_part_shows_it()
    {
        Show("VScrollBar", 17, 61, "Max = 100: LargeChange = 10: Value = 50", look =>
        {
            look.Window.MouseDown(new Point(16, 16), MouseButton.Left);
            Bar(look.Picture(), true, 61, 17).Select(row => row[..17]).Should().Equal(
            "sssssssssssssssss",
            "s               s",
            "s               s",
            "s               s",
            "s               s",
            "s               s",
            "s         #     s",
            "s        ##     s",
            "s       ###     s",
            "s      ####     s",
            "s       ###     s",
            "s        ##     s",
            "s         #     s",
            "s               s",
            "s               s",
            "s               s",
            "sssssssssssssssss");
            look.Window.MouseUp(new Point(16, 16), MouseButton.Left);
            Bar(look.Picture(), true, 61, 17)[3][..17].Should().Be("l.             sd");
        });
        // The track, as far as the thumb, is inverted.
        Show("HScrollBar", 161, 17, "Max = 100: LargeChange = 10: Value = 50", look =>
        {
            look.Window.MouseDown(new Point(8 + 30, 16), MouseButton.Left);
            var held = look.Picture();
            var end = Enumerable.Range(17, 60).First(x => held.At(x, 8) != 0);
            Enumerable.Range(17, end - 17).Should().OnlyContain(x => held.At(x, 0) == 0x5F5F5F && held.At(x, 1) == 0x0F0F0F
                && held.At(x, 2) == 0 && held.At(x, 14) == 0 && held.At(x, 15) == 0x0F0F0F && held.At(x, 16) == 0x5F5F5F);
            held.Map(end, 8, 2, 1).Should().Equal("l.");
            look.Window.MouseUp(new Point(8 + 30, 16), MouseButton.Left);
            look.Picture().Map(17, 0, 1, 17).Should().Equal("s", " ", ".", ".", ".", ".", ".", ".", ".", ".", ".", ".", ".", ".", ".", " ", "s");
        });
    }

    // Windows blinks a caret on it, every other pixel of the thumb's face inverted.
    [AvaloniaFact]
    public void The_one_with_the_focus_marks_its_thumb() =>
        Show("HScrollBar", 161, 17, "Max = 100: LargeChange = 20: Value = 50", look =>
        {
            look.Map(72, 2, 17, 13).Should().OnlyContain(row => row == new string(' ', 17));
            look.Find<VBScrollBar>().Focus();
            var marked = look.Picture();
            var dots = (from y in Enumerable.Range(2, 13) from x in Enumerable.Range(72, 17) select (x + y, marked.At(x, y))).ToArray();
            dots.Select(d => d.Item2).Distinct().Should().BeEquivalentTo([0xF0F0F0u, 0x0F0F0Fu]);
            dots.GroupBy(d => d.Item1 % 2).Should().OnlyContain(g => g.Select(d => d.Item2).Distinct().Count() == 1);
        });

    // Between two values the thumb goes with the mouse, and then to the place of the value it was left at.
    [AvaloniaFact]
    public void Let_go_the_thumb_goes_to_its_values_place() =>
        Show("HScrollBar", 161, 17, "Max = 3: LargeChange = 1: Value = 1", look =>
        {
            look.Window.MouseDown(new Point(8 + 60, 16), MouseButton.Left);
            look.Window.MouseMove(new Point(8 + 70, 16));
            Bar(look.Picture(), false, 161, 17)[3].IndexOf('l', 17).Should().BeInRange(58, 60);
            look.Window.MouseUp(new Point(8 + 70, 16), MouseButton.Left);
            var value = look.Find<VBScrollBar>().VbValue;
            Bar(look.Picture(), false, 161, 17)[3].IndexOf('l', 17).Should().Be(value == 1 ? 49 : 80);
        });

    [AvaloniaFact]
    public void Its_drawn_again_when_code_changes_it() =>
        Show("HScrollBar", 161, 17, "Max = 100: LargeChange = 10", look =>
            Bar(look, false, 161, 17)[3].LastIndexOf("l.  ", 140).Should().Be(74), "c.Value = 50");
}
