using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Integration.Tests;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// The keys of a RichTextBox one by one, with KeyPreview and with handlers that change the code or the text, and the places where new text takes over from old (#9047, #9004, #9089).
/// Each line of TestData/RichTextBox/handlers.txt has a name, the steps that handlers.frm takes, "=", and what the same program said in VB6, SP6, native and p-code alike
/// (2026-12-28): in-box-controls-the-richtextbox.md. A step of k is a key with Windows' number, and with c or s for Ctrl or Shift, and # the limit in the form's file.
/// </summary>
public class RichTextBoxHandlersTests
{
    private static readonly string Data = Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "RichTextBox");

    // Rows in which HexIDE differs, and why.
    private static readonly HashSet<string> Different =
    [
        // Page Up and Page Down aren't there yet (#1100).
        "key Page Up lines", "key Page Up preview", "key Page Up line", "how /P=0 Page Down", "how /P=122 Page Down", "how /P=13 Page Down", "how /V/FD=0 Page Down", "how /V/FP=0 Page Down", "how /V/FD=66 Page Down", "how /V/FP=122 Page Down", "how /V/FP=122/P=65 Page Down", "how /V/FD=0/P=0 Page Down", "more preview Page Down", "more preview Ctrl+Page Down", "more preview Shift+Page Down", "more D=33 a", "more D=33 Shift+a",
        // Nor are Ctrl+1, 2 and 5, for the space between lines, nor Ctrl+Shift+A in a box for one line, which selects everything.
        "more preview Ctrl+1", "more preview Ctrl+2", "more preview Ctrl+5", "key Ctrl+Shift+a line",
        // A KeyCode changed into a sign's types nothing, since what a sign's key types depends on the keyboard. And one changed into 9 never moves the focus.
        "more D=48 Shift+a", "more D=190 a", "more D=190 Shift+a", "more D=9 Shift+a",
        // VB6 loses the text and says "Out of memory" where Text starts with a Chr$(0). HexIDE keeps it.
        "zero Text first", "zero Text only",
        // A text given as TextRTF that isn't any raises Change twice in VB6 (#1100).
        "zero TextRTF plain",
        // VB6 writes the size again, which is the same.
        "picture plain typed over", "picture plain taken out",
    ];

    [AvaloniaTheory]
    [InlineData("key")]
    [InlineData("how")]
    [InlineData("more")]
    [InlineData("above")]
    [InlineData("over|far|End|Home|Up|Down|Left|Right")]
    [InlineData("deep")]
    [InlineData("guard|clear")]
    [InlineData("zero")]
    [InlineData("before")]
    [InlineData("plain")]
    [InlineData("protected")]
    [InlineData("picture")]
    [InlineData("copy")]
    public void Every_step_answers_as_VB6_does(string kind)
    {
        var rows = File.ReadAllLines(Path.Combine(Data, "handlers.txt")).Where(line => Regex.IsMatch(line, $"^({kind})[ \t]")).Select(line => line.Split("\t=\t")).ToArray();
        rows.Should().NotBeEmpty();
        var cases = Path.Combine(Directory.CreateTempSubdirectory("hexide-rtf-").FullName, "cases.txt");
        try
        {
            File.WriteAllBytes(cases, Encoding.Latin1.GetBytes(string.Join("\r\n", rows.Select(row => row[0])) + "\r\n"));
            using var run = OptionTabStopTests.Start(File.ReadAllText(Path.Combine(Data, "handlers.frm")).Replace("<CASES>", cases));
            var taken = false;
            run.Window.AddHandler(InputElement.KeyDownEvent, (_, e) => taken = e.Handled, RoutingStrategies.Bubble, handledEventsToo: true);
            run.Call("Begin");
            run.Call("Go");
            while (run.Printed is [.., var last] && Regex.Match(last, @"^(KEY|LIMIT) (\d+),?(\w*)") is { Success: true } step)
            {
                var number = int.Parse(step.Groups[2].Value);
                // Code can't set a limit below the text's length yet (#1100), but a form's file can.
                if (step.Groups[1].Value == "LIMIT") run.Window.GetVisualDescendants().OfType<VBRichTextBox>().Single(box => box.Document.Text == "abcdefghijkl").InputMaxLength = number;
                else Strike(run, number, step.Groups[3].Value.Contains('s'), step.Groups[3].Value.Contains('c'), () => taken);
                run.Call("Go");
            }
            run.Errors.Should().BeEmpty();
            var answers = run.Printed.Where(line => !Regex.IsMatch(line, "^(KEY|LIMIT) ")).ToArray();
            answers.Should().HaveCount(rows.Length + 1, "it says DONE behind the rows");
            var wrong = new List<string>();
            foreach (var (row, answer) in rows.Zip(answers))
            {
                var name = row[0].Split('\t')[0];
                var said = answer.TrimEnd('\r', '\n')[Math.Min(name.Length + 1, answer.TrimEnd('\r', '\n').Length)..];
                if (said == row[1] == Different.Contains(name)) wrong.Add($"{row[0]}\n    VB6: {row[1]}\n    is:  {said}");
            }
            string.Join("\n", wrong).Should().BeEmpty();
        }
        finally { Directory.Delete(Path.GetDirectoryName(cases)!, recursive: true); }
    }

    // What the keys of a UK keyboard type.
    private const string Signs = ";=,-./'";
    private const string WithShift = ":+<_>?@";

    /// <summary>As a keyboard does it: Shift and Ctrl first, then the key, then its letter if nobody has taken the key, and all of them up again.</summary>
    private static void Strike(OptionTabStopTests.Run run, int code, bool shift, bool control, Func<bool> taken)
    {
        var command = (RawInputModifiers)RichTextBoxInputTests.CommandModifiers;
        var (key, letter) = code switch
        {
            >= 65 and <= 90 => (Key.A + code - 65, (char)(shift ? code : code + 32)),
            >= 48 and <= 57 => (Key.D0 + code - 48, shift ? ")!\"£$%^&*("[code - 48] : (char)code),
            >= 96 and <= 105 => (Key.NumPad0 + code - 96, (char)(code - 48)),
            >= 112 and <= 123 => (Key.F1 + code - 112, '\0'),
            >= 186 and <= 192 => (new[] { Key.OemSemicolon, Key.OemPlus, Key.OemComma, Key.OemMinus, Key.OemPeriod, Key.OemQuestion, Key.OemTilde }[code - 186], (shift ? WithShift : Signs)[code - 186]),
            >= 219 and <= 223 => (new[] { Key.OemOpenBrackets, Key.OemPipe, Key.OemCloseBrackets, Key.OemQuotes, Key.Oem8 }[code - 219], (shift ? "{|}~¬" : @"[\]#`")[code - 219]),
            _ => code switch
            {
                8 => (Key.Back, '\0'), 9 => (Key.Tab, '\0'), 12 => (Key.Clear, '\0'), 13 => (Key.Enter, '\0'), 27 => (Key.Escape, '\0'), 32 => (Key.Space, ' '), 33 => (Key.PageUp, '\0'),
                34 => (Key.PageDown, '\0'), 35 => (Key.End, '\0'), 36 => (Key.Home, '\0'), 37 => (Key.Left, '\0'), 38 => (Key.Up, '\0'), 39 => (Key.Right, '\0'), 40 => (Key.Down, '\0'),
                45 => (Key.Insert, '\0'), 46 => (Key.Delete, '\0'), 106 => (Key.Multiply, '*'), 107 => (Key.Add, '+'), 109 => (Key.Subtract, '-'), 110 => (Key.Decimal, '.'), 111 => (Key.Divide, '/'),
                _ => throw new InvalidOperationException(code.ToString()),
            },
        };
        var held = RawInputModifiers.None;
        void Down(Key one, RawInputModifiers with)
        {
            run.Window.KeyPress(one, with, PhysicalKey.None, null);
            OptionTabStopTests.Pump();
        }
        void Up(Key one, RawInputModifiers with)
        {
            run.Window.KeyRelease(one, with, PhysicalKey.None, null);
            OptionTabStopTests.Pump();
        }
        if (shift) Down(Key.LeftShift, held |= RawInputModifiers.Shift);
        if (control) Down(Key.LeftCtrl, held |= command);
        Down(key, held);
        // With Ctrl only the space bar types.
        if (letter != '\0' && !taken() && (!control || code == 32))
        {
            run.Window.KeyTextInput(letter.ToString());
            OptionTabStopTests.Pump();
        }
        Up(key, held);
        if (control) Up(Key.LeftCtrl, held &= ~command);
        if (shift) Up(Key.LeftShift, held & ~RawInputModifiers.Shift);
    }
}
