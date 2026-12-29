using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.RichText;
using HexIDE.IDE;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>What a RichTextBox still has from before when something else has taken over: a handler, a new text, another width or another window (#9004, #9047, #9089, #9107).</summary>
public class RichTextBoxTakingOverTests
{
    private static VBRichTextBox Shown(string text, double width, out Window window)
    {
        var box = new VBRichTextBox();
        box.SetText(text);
        window = new Window { Content = box, Width = width, Height = 400 };
        window.Show();
        window.UpdateLayout();
        box.Focus();
        return box;
    }

    private static readonly string Words = string.Concat(Enumerable.Range(0, 300).Select(number => $"word{number} "));

    [AvaloniaTheory]
    [InlineData(Key.Down)]
    [InlineData(Key.Up)]
    [InlineData(Key.End)]
    [InlineData(Key.Home)]
    public void In_a_box_of_another_width_a_key_starts_from_the_line_that_the_caret_is_in(Key key)
    {
        var box = Shown(Words, 200, out var window);
        try
        {
            for (var i = 0; i < 10; i++) window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.None, null);
            window.Width = 600;
            window.UpdateLayout();
            var before = box.Start;
            before.Should().BePositive();
            window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);

            var fresh = Shown(Words, 600, out var other);
            try
            {
                fresh.Select(before, 0);
                other.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
                if (key is Key.Home or Key.End) box.Start.Should().Be(fresh.Start);
                // Up and Down remember how far to the right the first of them started, so only the line is the same.
                else Math.Abs(box.Start - fresh.Start).Should().BeLessThan(40);
            }
            finally { other.Close(); }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_selection_does_not_follow_the_mouse_once_the_button_is_up()
    {
        var box = Shown("one two three four", 300, out var window);
        try
        {
            window.MouseDown(new Point(6, 8), MouseButton.Left);
            window.MouseMove(new Point(60, 8), RawInputModifiers.LeftMouseButton);
            box.Length.Should().BePositive();
            var (start, length) = (box.Start, box.Length);
            // As behind a MsgBox: nobody has told the box that the button is up.
            window.MouseMove(new Point(120, 8));
            (box.Start, box.Length).Should().Be((start, length));
            window.MouseMove(new Point(30, 8), RawInputModifiers.LeftMouseButton);
            (box.Start, box.Length).Should().Be((start, length));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(5, "abcde")]
    [InlineData(6, "aXcde")]
    [InlineData(0, "aXcde")]
    public void At_MaxLength_overtyping_takes_no_letter(int limit, string expected)
    {
        // It would only take the place of another, and VB6 refuses it all the same (measured with four letters, #9047).
        var box = Shown("abcde", 300, out var window);
        try
        {
            box.InputMaxLength = limit;
            box.Select(1, 0);
            window.KeyPress(Key.Insert, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyTextInput("X");
            box.Document.Text.Should().Be(expected);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_long_text_keeps_only_the_last_letters_typed_for_Ctrl_Z()
    {
        var box = new VBRichTextBox();
        box.SetText(new string('x', 3_000_000));
        for (var i = 0; i < 6; i++) box.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "y" });
        box.Document.Text.Length.Should().Be(3_000_006);
        for (var i = 0; i < 6; i++) box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Z, KeyModifiers = RichTextBoxInputTests.CommandModifiers });
        box.Document.Text.Length.Should().BeInRange(3_000_001, 3_000_005, "each of them keeps the text as it was, and that adds up");
    }

    [AvaloniaTheory]
    [InlineData(@"{\rtf1\ansi{\fonttbl{\f0\fnil\fcharset177 Arial;}}\f0 x\'e0y\par}",
        "HexIDE can't write letters that go from right to left as RTF yet, and there are some in the text of Form1.r. Saving the form keeps all of it. Reading TextRTF or SelRTF stops the program.")]
    [InlineData(@"{\rtf1\ansi{\fonttbl{\f0\fnil\fcharset177 Arial;}}\trowd\cellx1000\intbl\f0 x\'e0y\cell\row}",
        "HexIDE can't show the table in the text of Form1.r yet. The letters are there, and saving the form keeps all of it. Reading TextRTF or SelRTF stops the program.")]
    public void A_form_with_Hebrew_letters_says_so_as_it_opens(string rtf, string said)
    {
        RichTextBoxRuntimeTests.Run("", savedProperties: $"TextRTF = \"{rtf}\"").Should().Equal(said);
    }

#if DEBUG
    // On a Russian Windows VB6 reads them by that Windows' code page. HexIDE can't yet, and another letter in their place would be a wrong text without a word (#9072).
    [AvaloniaTheory]
    [InlineData("TextRTF")]
    [InlineData("SelRTF")]
    public void Letters_of_another_code_page_in_an_RTF_string_are_refused(string member)
    {
        Vb6TextEncoding.SimulateHostCodePage(1251);
        try
        {
            var box = new VBRichTextBox();
            box.SetText("ab");
            Action put = () => RichTextBoxMembers.TrySet(box, member, new Vb6Value(@"{\rtf1\ansi \b Жук}"));
            put.Should().Throw<NotImplementedException>().WithMessage("*#9072*");
            box.Document.Text.Should().Be("ab");
            RichTextBoxMembers.TrySet(box, member, new Vb6Value(@"{\rtf1\ansi{\fonttbl{\f0\fnil\fcharset204 Arial;}}\f0 \'c6\'f3\'ea}"));
            box.Document.Text.Should().StartWith("Жук");
        }
        finally { Vb6TextEncoding.ResetHostCodePage(); }
    }
#endif

    [AvaloniaTheory]
    [InlineData("r.SelStart = 0: r.SelLength = 1: r.SelColor = vbRed", "abc 1 r")]
    [InlineData("r.Text = r.Text & \"x\"", "abcx 1 r")]
    [InlineData("DoEvents: r.SelText = \"y\"", "yabc 1 r")]
    public void A_Change_handler_that_changes_the_text_is_not_called_again(string change, string expected)
    {
        // VB6, sitting 120, 72 rows. A second change afterwards raises it again.
        var handler = $"Dim n As Integer\nPrivate Sub r_Change()\nn = n + 1\nIf n > 50 Then Exit Sub\n{change}\nEnd Sub\n";
        RichTextBoxRuntimeTests.Run("r.Text = \"abc\"\nDebug.Print r.Text & \" \" & n & \" r\"\nr.SelBold = True\nr.Text = \"\"\nDebug.Print CStr(n)", handler)
            .Should().Equal(expected, change.StartsWith("r.SelStart") ? "3" : "2");
    }

    /// <summary>The last line, put together from two by a text that code writes over them, has one alignment, and the caret behind it has the same.</summary>
    [AvaloniaTheory]
    [InlineData("SelRTF")]
    [InlineData("SelText")]
    public void A_line_made_of_two_has_one_look(string member) =>
        RichTextBoxRuntimeTests.Run($"r.Text = \"abcd\" & vbCrLf & \"ef\"\nr.SelLength = 4\nr.SelAlignment = 2\nr.SelStart = 2\nr.SelLength = 6\nr.{member} = \"x\"\nDebug.Print r.Text\n"
                + "r.SelStart = 0\nr.SelLength = 3\nn = r.SelAlignment\nr.SelStart = 3\nDebug.Print CStr(r.SelAlignment = n)", "Dim n\n")
            .Should().Equal("abx", "True");

    [AvaloniaFact]
    public void Nor_is_one_in_a_UserControl()
    {
        using var run = new UserControlKeyTests.Run("Begin RichTextLib.RichTextBox r\nWidth = 1000\nHeight = 500\nEnd",
            controlCode: "Dim n As Integer\nPrivate Sub r_Change()\nn = n + 1\nIf n > 50 Then Exit Sub\nr.SelText = \"x\"\nEnd Sub\n"
                + "Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nr.Text = \"abc\"\nDebug.Print r.Text & \" \" & n\nEnd Sub\n");
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value("xabc 1"));
    }
}
