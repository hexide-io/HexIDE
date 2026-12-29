using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Controls;

/// <summary>
/// Frames, captions and disabled controls beside VB6 SP6's own pixels at 96 DPI (#8892, #8905, #7848). The maps are read from pictures of
/// the same forms, run as VB6's EXE.
/// </summary>
public partial class CaptionAndFrameLookTests
{
    private static readonly Dictionary<uint, char> Names = new()
    {
        [0xFFFFFF] = '.', [0xF0F0F0] = ' ', [0xA0A0A0] = 's', [0x646464] = 'f', [0x696969] = 'd', [0xE3E3E3] = 'l', [0x000000] = '#', [0x0078D7] = 'm', [0xFF8728] = 'o',
    };

    private sealed class Look(Window window, uint[] pixels, int width)
    {
        internal Window Window => window;
        internal Look Picture()
        {
            Dispatcher.UIThread.RunJobs();
            return Taken(window);
        }

        internal Look Focused()
        {
            Button(this).Focus().Should().BeTrue();
            return Picture();
        }

        internal T Find<T>() where T : Control => window.GetVisualDescendants().OfType<T>().First();

        internal uint At(int x, int y) => pixels[(y + 8) * width + x + 8] & 0xFFFFFF;

        // One control stands 8 pixels in and down.
        internal string[] Map(int x, int y, int columns, int rows) => [.. Enumerable.Range(y, rows).Select(r =>
            string.Concat(Enumerable.Range(x, columns).Select(c => Names.GetValueOrDefault(pixels[(r + 8) * width + c + 8] & 0xFFFFFF, '?'))))];
    }

    private static void Show(string kind, int width, int height, string properties, Action<Look> check, string load = "", string inner = "")
    {
        var frm = $"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 3000
               ClientWidth = 3000
               Begin VB.{kind} c
                  Height = {height * 15}
                  Left = 120
                  TabIndex = 1
                  Top = 120
                  Width = {width * 15}
                  {properties.Replace(": ", "\n      ")}
                  {inner}
               End
               Begin VB.TextBox other
                  Height = 300
                  Left = 120
                  TabIndex = 0
                  Top = 2500
                  Width = 900
               End
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
            {load}
            End Sub

            """.ReplaceLineEndings("\r\n");
        var errors = new List<string>();
        void Faulted(VBWindowContext _, Exception e) => errors.Add(e.Message);
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, frm, new NullSink())!;
        project.AddForm(form);
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += Faulted;
        try
        {
            _ = VBLoader.RunForm(form, CancellationToken.None, out var window);
            try
            {
                Dispatcher.UIThread.RunJobs();
                errors.Should().BeEmpty();
                check(Taken(window));
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
        }
    }

    private static Look Taken(Window window)
    {
        using var frame = window.CaptureRenderedFrame()!;
        var pixels = new uint[frame.PixelSize.Width * frame.PixelSize.Height];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            frame.CopyPixels(new PixelRect(frame.PixelSize), handle.AddrOfPinnedObject(), pixels.Length * 4, frame.PixelSize.Width * 4);
        }
        finally
        {
            handle.Free();
        }
        if (frame.Format == Avalonia.Platform.PixelFormat.Rgba8888)
            for (var i = 0; i < pixels.Length; i++)
                pixels[i] = pixels[i] & 0xFF00FF00 | (pixels[i] & 0xFF) << 16 | pixels[i] >> 16 & 0xFF;
        return new Look(window, pixels, frame.PixelSize.Width);
    }

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }

    private static readonly string[] Etched = ["         ", "sssssssss", "s........", "s.       "];
    private static readonly string[] EtchedCorner = ["  s.", "  s.", "sss.", "...."];
    private static readonly string[] Flat = ["         ", "fffffffff", "f........", "f.       "];
    private static readonly string[] FlatCorner = ["  .f", "  .f", "...f", "ffff"];
    private static readonly string[] Nothing = ["         ", "         ", "         ", "         "];

    // The upper line runs at half the font's height: 6 pixels down in the default font, 12 in one of 24 pixels.
    [AvaloniaTheory]
    [InlineData("Caption = \"\"", "", 5, "etched")]
    [InlineData("Caption = \"\": Appearance = 0", "", 5, "flat")]
    [InlineData("Caption = \"No border\": BorderStyle = 0", "", 5, "none")]
    [InlineData("Caption = \"\"", "c.BorderStyle = 0", 5, "none")]
    [InlineData("Caption = \"\"", "c.Appearance = 0", 5, "flat and white")]
    [InlineData("BorderStyle = 0", "c.BorderStyle = 1: c.Caption = \"\"", 5, "etched")]
    [InlineData("Caption = \"\"", "c.FontSize = 13.5", 11, "etched")]
    public void A_Frames_lines(string properties, string load, int above, string look) => Show("Frame", 121, 60, properties, frame =>
    {
        frame.Map(0, above, 9, 4).Should().Equal(look switch
        {
            "etched" => Etched, "flat" => Flat, "flat and white" => Flat.Select(row => row.Replace(' ', '.')), _ => Nothing,
        });
        frame.Map(117, 56, 4, 4).Should().Equal(look switch
        {
            "etched" => EtchedCorner, "flat" => FlatCorner, "flat and white" => FlatCorner.Select(row => row.Replace(' ', '.')),
            _ => ["    ", "    ", "    ", "    "],
        });
        if (look == "none")
            frame.Map(0, 0, 121, 60).Should().OnlyContain(row => row.All(c => c == ' '), "the caption goes with the border");
    }, load);

    // The line stops 2 pixels before the caption, which begins 9 pixels in.
    [AvaloniaFact]
    public void A_Frames_line_breaks_for_its_caption() => Show("Frame", 121, 60, "Caption = \"Frame1\"", frame =>
    {
        var line = frame.Map(0, 6, 121, 1)[0];
        line.Should().StartWith("sssssss ").And.EndWith("sssss.");
        var caption = frame.Find<VBFrame>().GetVisualDescendants().OfType<TextBlock>().First();
        frame.Map(0, 58, 9, 2).Should().Equal("sssssssss", ".........");
        caption.TranslatePoint(default, frame.Find<VBFrame>())!.Value.X.Should().Be(9);
    });

    [AvaloniaFact]
    public void A_Frames_two_properties_read_back_in_code() => Show("Frame", 121, 60, "Caption = \"\"", frame =>
        ((string?)frame.Find<VBFrame>().Header).Should().Be("1 1 0 0"),
        "c.Caption = c.BorderStyle & \" \" & c.Appearance\r\nc.BorderStyle = 0: c.Appearance = 0\r\nc.Caption = c.Caption & \" \" & c.BorderStyle & \" \" & c.Appearance");

    [AvaloniaTheory]
    [InlineData("Frame", "BorderStyle", "2", "380 1")]
    [InlineData("Frame", "BorderStyle", "-1", "380 1")]
    [InlineData("Frame", "BorderStyle", "'0'", "0 0")]
    [InlineData("Frame", "BorderStyle", "'x'", "13 1")]
    [InlineData("Frame", "Appearance", "2", "380 1")]
    [InlineData("Frame", "Alignment", "1", "438 ")]
    public void What_a_Frame_takes_in_code(string kind, string property, string value, string expected) => Show(kind, 121, 60, "Caption = \"\"", frame =>
        ((string?)frame.Find<VBFrame>().Header).Should().Be(expected),
        $"Dim o As Object, v, n: Set o = c: On Error Resume Next\r\no.{property} = {value.Replace('\'', '"')}: n = Err.Number: v = o.{property}\r\nc.Caption = n & \" \" & v");

    // Each assignment to Appearance takes both colours of that look, one of the value it has too.
    [AvaloniaTheory]
    [InlineData("Frame")]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    [InlineData("Label")]
    public void Appearance_in_code_sets_both_colours(string kind) => Show(kind, 121, 60, "Caption = \"\"", look =>
    {
        var control = look.Window.GetLogicalDescendants().OfType<Control>().First(c => c is VBCheckBox or VBOptionButton or VBFrame or VBLabel);
        var caption = control is VBLabel label ? label.Text : control is VBFrame frame ? (string?)frame.Header : (string?)((ContentControl)control).Content;
        caption.Should().Be("1 8000000F 80000012, 0 80000005 80000008, 0 FF00 FF");
    }, """
        Dim s As String
        c.BackColor = vbGreen: c.ForeColor = vbRed: c.Appearance = 1
        s = c.Appearance & " " & Hex$(c.BackColor) & " " & Hex$(c.ForeColor)
        c.BackColor = vbGreen: c.ForeColor = vbRed: c.Appearance = 0
        s = s & ", " & c.Appearance & " " & Hex$(c.BackColor) & " " & Hex$(c.ForeColor)
        c.BackColor = vbGreen: c.ForeColor = vbRed
        c.Caption = s & ", " & c.Appearance & " " & Hex$(c.BackColor) & " " & Hex$(c.ForeColor)
        """);

    // A box 17 pixels high, so the mark begins 2 pixels down.
    [AvaloniaTheory]
    [InlineData("Value = 0", "sddddddddddl.|sd.........l.|sd.........l.|sd.........l.|sd.........l.|sd.........l.|sd.........l.|sd.........l.|sd.........l.")]
    [InlineData("Value = 1", "sddddddddddl.|sd.........l.|sd.......#.l.|sd......##.l.|sd.#...###.l.|sd.##.###..l.|sd.#####...l.|sd..###....l.|sd...#.....l.")]
    [InlineData("Value = 0: Enabled = 0", "sddddddddddl.|sd         l.|sd         l.|sd         l.|sd         l.|sd         l.|sd         l.|sd         l.|sd         l.")]
    [InlineData("Value = 1: Enabled = 0", "sddddddddddl.|sd         l.|sd       s l.|sd      ss l.|sd s   sss l.|sd ss sss  l.|sd sssss   l.|sd  sss    l.|sd   s     l.")]
    [InlineData("Value = 1: Appearance = 0", "fffffffffffff|ff.........ff|ff.......#.ff|ff......##.ff|ff.#...###.ff|ff.##.###..ff|ff.#####...ff|ff..###....ff|ff...#.....ff")]
    public void A_CheckBoxs_box(string properties, string expected) => Show("CheckBox", 97, 17, "Caption = \"Check\": " + properties, box =>
        box.Map(0, 3, 13, 9).Should().Equal(expected.Split('|')));

    // The circle is drawn a pixel or two rounder than VB6's, so only what's inside it is held to the pixel.
    [AvaloniaTheory]
    [InlineData("Value = 0", "......|......|......|......|......")]
    [InlineData("Value = -1", "......|..##..|.####.|.####.|..##..")]
    [InlineData("Value = 0: Enabled = 0", "      |      |      |      |      ")]
    [InlineData("Value = -1: Enabled = 0", "      |  ss  | ssss | ssss |  ss  ")]
    public void An_OptionButtons_circle(string properties, string expected) => Show("OptionButton", 97, 17, "Caption = \"Pick\": " + properties, option =>
        option.Map(4, 5, 6, 5).Should().Equal(expected.Split('|')));

    // VB6's line is 13 pixels high in the default font, with the letters' feet 11 down, and 20 with 16 in 12 points.
    [AvaloniaTheory]
    [InlineData("OptionButton", 12, 0, 13, 11)]
    [InlineData("OptionButton", 17, 0, 13, 11)]
    [InlineData("OptionButton", 40, 0, 13, 11)]
    [InlineData("OptionButton", 80, 0, 13, 11)]
    [InlineData("OptionButton", 33, 12, 20, 16)]
    [InlineData("CheckBox", 17, 0, 13, 11)]
    [InlineData("CheckBox", 40, 0, 13, 11)]
    [InlineData("CheckBox", 33, 12, 20, 16)]
    public void A_caption_stands_beside_its_mark(string kind, int height, int size, int line, int feet) =>
        Show(kind, 97, height, "Caption = \"Save\"", look =>
        {
            var control = (ContentControl)look.Window.GetLogicalDescendants().OfType<Control>().First(c => c is VBOptionButton or VBCheckBox);
            var text = control.GetVisualDescendants().OfType<TextBlock>().Single();
            var place = text.TranslatePoint(new Point(0, text.TextLayout.Baseline), control)!.Value;
            // A larger font moves it a pixel (measured, #9009).
            place.X.Should().Be(size == 12 ? 19 : 18);
            place.Y.Should().BeApproximately(Math.Truncate((height - 1 - line) / 2.0) + feet, 0.5);
            var mark = control.GetVisualDescendants().OfType<Control>().Single(part => part.Name is "Border" or "CheckMark");
            mark.TranslatePoint(default, control).Should().Be(new Point(kind == "CheckBox" ? 0 : 1, Math.Truncate((height - 13) / 2.0)));
        }, size == 0 ? "" : "c.FontSize = " + size);

    private static (Color Text, Color? Copy) Caption(Control control)
    {
        var text = control.GetVisualDescendants().OfType<TextBlock>().First();
        var copy = text.GetVisualAncestors().TakeWhile(a => a != control).OfType<ContentPresenter>().FirstOrDefault()?.Effect as DropShadowEffect;
        copy?.OffsetX.Should().Be(1);
        copy?.OffsetY.Should().Be(1);
        copy?.BlurRadius.Should().Be(0);
        return (((ISolidColorBrush)text.Foreground!).Color, copy?.Color);
    }

    // A set ForeColor has no say while it's disabled, and comes back.
    [AvaloniaTheory]
    [InlineData("CheckBox", 0xFFA0A0A0u, true)]
    [InlineData("OptionButton", 0xFFA0A0A0u, true)]
    [InlineData("Frame", 0xFFA0A0A0u, true)]
    [InlineData("Label", 0xFF6D6D6Du, false)]
    public void A_disabled_caption(string kind, uint colour, bool copy) => Show(kind, 97, 33, "Caption = \"Ab\": Enabled = 0: ForeColor = &H000000FF&", look =>
    {
        var control = look.Window.GetLogicalDescendants().OfType<Control>().First(c => c is VBCheckBox or VBOptionButton or VBFrame or VBLabel);
        Caption(control).Should().Be((Color.FromUInt32(colour), copy ? Colors.White : (Color?)null));

        control.IsEnabled = true;
        Dispatcher.UIThread.RunJobs();
        Caption(control).Should().Be((Colors.Red, (Color?)null));

        control.IsEnabled = false;
        Dispatcher.UIThread.RunJobs();
        Caption(control).Should().Be((Color.FromUInt32(colour), copy ? Colors.White : (Color?)null));
    });

    // VB6 draws a control in a disabled container as if it were enabled (measured, #7788).
    [AvaloniaFact]
    public void A_CheckBox_in_a_disabled_Frame_looks_enabled() => Show("Frame", 121, 60, "Caption = \"Ab\": Enabled = 0", look =>
    {
        Caption(look.Find<VBFrame>()).Copy.Should().Be(Colors.White);
        Caption(look.Find<VBCheckBox>()).Should().Be((Colors.Black, (Color?)null));
        look.Map(10, 23, 13, 3).Should().Equal("sddddddddddl.", "sd.........l.", "sd.......#.l.");
    }, inner: "Begin VB.CheckBox k\n Caption = \"In\"\n Height = 255\n Left = 150\n Top = 300\n Value = 1\n Width = 1200\n End");
}
