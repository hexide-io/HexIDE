using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Controls;

// A picture on a button with Style 1 (#8896). The places are VB6 SP6's, from the oracle's page on pictures and long captions on buttons.
public partial class CaptionAndFrameLookTests
{
    private const uint Red = 0xFF0000, Blue = 0x0000FF, Magenta = 0xFF00FF, Black = 0x000000, White = 0xFFFFFF;

    // A 24-bit bitmap file, and the VB6 code that loads it.
    private static string Bitmap(int width, int height, Func<int, int, uint> colour)
    {
        var stride = (width * 3 + 3) / 4 * 4;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0x4D42);
        writer.Write(54 + stride * height);
        writer.Write(0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(width);
        writer.Write(height);
        writer.Write((ushort)1);
        writer.Write((ushort)24);
        for (var i = 0; i < 6; i++)
            writer.Write(0);
        for (var y = height - 1; y >= 0; y--)
        {
            var row = new byte[stride];
            for (var x = 0; x < width; x++)
            {
                var rgb = colour(x, y);
                (row[x * 3], row[x * 3 + 1], row[x * 3 + 2]) = ((byte)rgb, (byte)(rgb >> 8), (byte)(rgb >> 16));
            }
            writer.Write(row);
        }
        var path = Path.Combine(Path.GetTempPath(), "HexIDE-button-" + Guid.NewGuid().ToString("N") + ".bmp");
        File.WriteAllBytes(path, stream.ToArray());
        return path;
    }

    private static string Load(string path) => $"LoadPicture(\"{path}\")";

    private static void WithPicture(int size, Func<int, int, uint> colour, Action<string> test)
    {
        var path = Bitmap(size, size, colour);
        try { test(path); }
        finally { File.Delete(path); }
    }

    // Within the two lines of the edge, one of which is grey as well.
    private static (int Left, int Top, int Right, int Bottom) Extent(Look look, uint colour, int width, int height)
    {
        var found = (from y in Enumerable.Range(2, height - 4) from x in Enumerable.Range(2, width - 4) where look.At(x, y) == colour select (x, y)).ToArray();
        found.Should().NotBeEmpty();
        return (found.Min(p => p.x), found.Min(p => p.y), found.Max(p => p.x), found.Max(p => p.y));
    }

    [AvaloniaTheory]
    [InlineData(40, 40, "", 16, 12, 11, 27, 26)]
    [InlineData(41, 41, "", 16, 12, 11, 27, 26)]
    [InlineData(80, 60, "OK", 16, 32, 14, 47, 29)]
    [InlineData(80, 61, "OK", 16, 32, 15, 47, 30)]
    [InlineData(80, 60, "OK", 17, 31, 14, 47, 30)]
    [InlineData(80, 40, "OK", 16, 32, 4, 47, 19)]
    [InlineData(80, 33, "OK", 16, 32, 2, 47, 16)]
    [InlineData(80, 25, "OK", 16, 32, 2, 47, 12)]
    [InlineData(80, 80, "OK", 32, 24, 16, 55, 47)]
    [InlineData(80, 40, "OK", 32, 24, 2, 55, 28)]
    [InlineData(60, 80, "Save the file now", 16, 22, 18, 37, 33)]
    [InlineData(80, 60, "OK", 64, 8, 2, 71, 54)]
    [InlineData(40, 40, "", 64, 2, 2, 37, 37)]
    public void A_picture_stands_where_VB6_puts_it(int width, int height, string caption, int size, int left, int top, int right, int bottom) =>
        WithPicture(size, (_, _) => Red, path => Show("CommandButton", width, height, $"Style = 1: Caption = \"{caption}\"", look =>
        {
            Extent(look, Red, width, height).Should().Be((left, top, right, bottom));
            if (caption.Length == 0)
                return;
            // The caption stands at the bottom, 4 pixels up, whatever the picture's size.
            var text = look.Find<VBCommandButton>().GetVisualDescendants().OfType<TextBlock>().Single();
            var lines = text.TextLayout.TextLines.Count;
            text.TranslatePoint(new Point(0, text.TextLayout.Baseline), look.Find<VBCommandButton>())!.Value.Y
                .Should().BeApproximately(height - 4 - 13 * lines + 11, 0.5);
        }, $"Set c.Picture = {Load(path)}"));

    [AvaloniaFact]
    public void The_black_frame_and_a_press_move_it() => WithPicture(16, (_, _) => Red, path => WithPicture(16, (_, _) => Blue, other =>
        Show("CommandButton", 80, 60, "Style = 1: Caption = \"OK\"", look =>
        {
            look.Find<VBCommandButton>().Focus();
            Extent(look.Picture(), Red, 80, 60).Should().Be((32, 15, 47, 30));

            look.Window.MouseDown(new Point(20, 20), MouseButton.Left);
            Extent(look.Picture(), Blue, 80, 60).Should().Be((33, 16, 48, 31));
            look.Window.MouseUp(new Point(20, 20), MouseButton.Left);
            Extent(look.Picture(), Red, 80, 60).Should().Be((32, 15, 47, 30));
        }, $"Set c.Picture = {Load(path)}\r\nSet c.DownPicture = {Load(other)}")));

    // The mouse holds it down. VB6 gives the focus, and so the black frame, to the button that's clicked.
    [AvaloniaFact]
    public void Held_down_only_Style_1_looks_sunken()
    {
        Show("CommandButton", 40, 33, "Caption = \"\"", look => Held(look).Should().Equal(
            "ffffff|ffff", "fsssss|sssf", "fs    |  sf", "fs    |  sf", "fs    |  sf", "fsssss|sssf", "ffffff|ffff"));
        Show("CommandButton", 40, 33, "Caption = \"\": Style = 1", look => Held(look).Should().Equal(
            "ffffff|ffff", "fddddd|dd.f", "fdssss|sl.f", "fds   | l.f", "fdllll|ll.f", "f.....|...f", "ffffff|ffff"));

        // Four of its rows at the top and three at the bottom, each at both ends.
        static string[] Held(Look look)
        {
            look.Find<VBCommandButton>().Focus();
            look.Window.MouseDown(new Point(20, 20), MouseButton.Left);
            var held = look.Picture().Map(0, 0, 40, 33);
            return [.. held[..4].Concat(held[^3..]).Select(row => row[..6] + "|" + row[^4..])];
        }
    }

    [AvaloniaTheory]
    [InlineData("", 47)]
    [InlineData("c.MaskColor = &HFF00FF", 47)]
    [InlineData("c.MaskColor = &HFF00FF: c.UseMaskColor = True", 39)]
    public void The_mask_colour_is_left_out_when_its_used(string load, int right) =>
        WithPicture(16, (x, _) => x < 8 ? Red : Magenta, path => Show("CommandButton", 80, 60, "Style = 1: Caption = \"\"", look =>
        {
            Extent(look, Red, 80, 60).Right.Should().Be(39);
            look.At(right, 30).Should().Be(right == 47 ? Magenta : Red);
            look.At(44, 30).Should().Be(right == 47 ? Magenta : 0xF0F0F0u, "the button's face shows through");
        }, $"Set c.Picture = {Load(path)}\r\n{load}"));

    // A dark square of 4 pixels in a light picture of 8, with a yellow button behind it.
    [AvaloniaFact]
    public void Disabled_it_has_two_colours_and_an_edge() => WithPicture(8, (x, y) => x is >= 2 and < 6 && y is >= 2 and < 6 ? Black : White, path =>
        Show("CommandButton", 40, 40, "Style = 1: Caption = \"\": BackColor = &H0000FFFF&: Enabled = 0", look =>
            look.Map(16, 15, 8, 8).Should().Equal(
                "        ",
                "        ",
                "  ssss  ",
                "  ssss. ",
                "  ssss. ",
                "  ssss. ",
                "   .... ",
                "        "),
            $"Set c.Picture = {Load(path)}"));

    [AvaloniaFact]
    public void Disabled_it_shows_its_DisabledPicture_as_it_is() => WithPicture(16, (_, _) => Red, path => WithPicture(16, (_, _) => Blue, other =>
        Show("CommandButton", 80, 60, "Style = 1: Caption = \"OK\": Enabled = 0", look => Extent(look, Blue, 80, 60).Should().Be((32, 14, 47, 29)),
            $"Set c.Picture = {Load(path)}\r\nSet c.DisabledPicture = {Load(other)}")));

    // VB6 draws a control in a disabled container as if it were enabled (measured, #7788).
    [AvaloniaTheory]
    [InlineData("CommandButton")]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    public void In_a_disabled_Frame_it_keeps_its_Picture(string kind) => WithPicture(16, (_, _) => Red, path => WithPicture(16, (_, _) => Blue, other =>
        Show("Frame", 121, 80, "Caption = \"\": Enabled = 0", look =>
        {
            var colours = Enumerable.Range(0, 121 * 80).Select(at => look.At(at % 121, at / 121)).ToArray();
            colours.Count(colour => colour == Red).Should().Be(256);
            colours.Should().NotContain(Blue);
        }, $"Set k.Picture = {Load(path)}\r\nSet k.DisabledPicture = {Load(other)}",
        $"Begin VB.{kind} k\n Caption = \"\"\n Height = 750\n Left = 150\n Style = 1\n Top = 300\n Width = 1200\n End")));

    [AvaloniaTheory]
    [InlineData("CommandButton")]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    public void With_Style_0_its_kept_and_not_drawn(string kind) => WithPicture(16, (_, _) => Red, path =>
        Show(kind, 80, 60, "Caption = \"\"", look =>
        {
            Enumerable.Range(0, 80 * 60).Should().NotContain(at => look.At(at % 80, at / 80) == Red);
            Button(look).Content.Should().Be("0 1 Picture");
        }, $"Dim s: s = c.Picture.Type\r\nSet c.Picture = {Load(path)}\r\nc.Caption = s & \" \" & c.Picture.Type & \" \" & TypeName(c.Picture)"));

    // The two that stay down take DownPicture while they are, and never show it disabled.
    [AvaloniaTheory]
    [InlineData("CheckBox", "Value = 0", Red, 32, 14)]
    [InlineData("CheckBox", "Value = 1", Blue, 33, 15)]
    [InlineData("CheckBox", "Value = 2", Red, 32, 14)]
    [InlineData("OptionButton", "Value = 0", Red, 32, 14)]
    [InlineData("OptionButton", "Value = -1", Blue, 33, 15)]
    [InlineData("CheckBox", "Value = 0: Enabled = 0", 0xA0A0A0u, 32, 14)]
    [InlineData("CheckBox", "Value = 1: Enabled = 0", 0xA0A0A0u, 33, 15)]
    public void The_marks_show_theirs_by_their_value(string kind, string properties, uint colour, int left, int top) =>
        WithPicture(16, (_, _) => Red, path => WithPicture(16, (x, _) => x < 8 ? Blue : White, other =>
            Show(kind, 80, 60, $"Style = 1: Caption = \"OK\": {properties}", look =>
            {
                var (l, t, r, b) = Extent(look, colour, 70, 50);
                (l, t, r, b).Should().Be((left, top, left + (colour == Blue ? 7 : 15), top + 15));
            }, $"Set c.Picture = {Load(path)}\r\nSet c.DownPicture = {Load(other)}")));

    [AvaloniaTheory]
    [InlineData("CheckBox", "Value = 0", "")]
    [InlineData("CheckBox", "Value = 1: Enabled = 0", "")]
    [InlineData("CommandButton", "", "")]
    public void A_DownPicture_alone_isnt_shown_while_its_up_or_disabled(string kind, string properties, string load) =>
        WithPicture(16, (_, _) => Blue, path => Show(kind, 80, 60, $"Style = 1: Caption = \"\": {properties}", look =>
            Enumerable.Range(0, 80 * 60).Should().NotContain(at => look.At(at % 80, at / 80) == Blue || look.At(at % 80, at / 80) == Black),
            $"Set c.DownPicture = {Load(path)}{load}"));

    // What code may do is the same for all three, with Style 0 and 1.
    [AvaloniaTheory]
    [InlineData("c.Picture = P", "c.Picture.Type", "0 1")]
    [InlineData("c.DownPicture = P", "c.DownPicture.Type", "0 1")]
    [InlineData("Set c.DisabledPicture = P", "c.DisabledPicture.Type", "0 1")]
    [InlineData("Set c.Picture = P: Set c.Picture = Nothing", "c.Picture.Type", "0 0")]
    [InlineData("c.Picture = P: c.Picture = Nothing", "c.Picture.Type", "0 0")]
    [InlineData("c.Picture = P: c.Picture = LoadPicture()", "c.Picture.Type", "0 0")]
    [InlineData("c.Picture = 5", "c.Picture.Type", "13 0")]
    [InlineData("c.Picture = \"x\"", "c.Picture.Type", "13 0")]
    [InlineData("Dim o As Object: Set o = c: Set o.Picture = Me", "c.Picture.Type", "481 0")]
    [InlineData("Set c.Picture = Me.Icon", "(c.Picture Is Me.Icon) & (c.Picture Is c.Picture)", "0 TrueTrue")]
    [InlineData("With c: .DownPicture = P: End With", "c.DownPicture.Type", "0 1")]
    [InlineData("CallByName c, \"DownPicture\", VbSet, P", "c.DownPicture.Type", "0 1")]
    [InlineData("c.MaskColor = &H8000000F", "Hex(c.MaskColor)", "0 8000000F")]
    [InlineData("c.MaskColor = \"x\"", "Hex(c.MaskColor)", "13 C0C0C0")]
    [InlineData("c.MaskColor = -1", "Hex(c.MaskColor)", "380 C0C0C0")]
    [InlineData("c.UseMaskColor = \"x\"", "c.UseMaskColor", "13 False")]
    public void In_code(string code, string read, string expected) => WithPicture(16, (_, _) => Red, path =>
    {
        foreach (var kind in new[] { "CommandButton", "CheckBox", "OptionButton" })
            Show(kind, 80, 60, "Caption = \"\"", look => Button(look).Content.Should().Be(expected, kind),
                $"Dim P As Object, n\r\nSet P = {Load(path)}\r\nOn Error Resume Next\r\n{code.Replace(": ", "\r\n")}\r\nn = Err.Number\r\nOn Error GoTo 0\r\nc.Caption = n & \" \" & {read}");
    });

    [AvaloniaFact]
    public void Taken_away_the_caption_goes_back_to_the_middle() => WithPicture(16, (_, _) => Red, path =>
        Show("CommandButton", 80, 60, "Style = 1: Caption = \"OK\"", look =>
        {
            var text = look.Find<VBCommandButton>().GetVisualDescendants().OfType<TextBlock>().Single();
            text.TranslatePoint(new Point(0, text.TextLayout.Baseline), look.Find<VBCommandButton>())!.Value.Y.Should().BeApproximately(23 + 11, 0.5);
        }, $"Set c.Picture = {Load(path)}\r\nSet c.Picture = LoadPicture()"));

    [AvaloniaTheory]
    [InlineData("CommandButton")]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    public void The_mask_in_code(string kind) => Show(kind, 80, 60, "Style = 1: Caption = \"\"",
        look => Button(look).Content.Should().Be("C0C0C0 False FF True"),
        "Dim s: s = Hex(c.MaskColor) & \" \" & c.UseMaskColor\r\nc.MaskColor = vbRed: c.UseMaskColor = 1\r\nc.Caption = s & \" \" & Hex(c.MaskColor) & \" \" & c.UseMaskColor");
}
