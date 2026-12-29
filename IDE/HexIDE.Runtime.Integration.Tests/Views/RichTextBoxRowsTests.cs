using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// What a RichTextBox answers to the statements and keys of TestData/RichTextBox/rows.txt (#9004). Each line has its kind, the statements that ran, the keys pressed after
/// them, and VB6's own answer, SP6, native and p-code alike (2026-12-26): a-richtextboxs-text-from-code.md.
/// </summary>
public class RichTextBoxRowsTests
{
    private static readonly Dictionary<string, string> Answers = new()
    {
        ["sel"] = "Place & \" [\" & H(.SelText) & \"]\"",
        ["prot"] = ".SelStart & \" \" & .SelProtected & \" bold \" & .SelBold",
        ["keys"] = "H(.Text) & \" \" & Place & \" [\" & H(.SelText) & \"] al \" & .SelAlignment",
        ["key"] = "H(.Text) & \" caret \" & .SelStart & \" protected there \" & .SelProtected",
        ["cut"] = "Place & \" | \" & H(.TextRTF)",
        ["selrtf"] = "H(.SelRTF)",
        ["into"] = "\"e\" & n & \" \" & Place & \" \" & H(.Text) & \" | \" & H(.TextRTF)",
        ["rtf"] = "\"e\" & n & \" | \" & H(.Text) & \" | \" & H(.TextRTF)",
        ["code"] = "\"e\" & n & \" \" & d & \" | \" & Place & \" \" & H(.TextRTF)",
        ["find"] = "IIf(n, \"e\" & n, \"\") & \" \" & TypeName(v) & \" \" & v & \" | \" & Place & \" |\" & ev",
    };

    [AvaloniaTheory]
    [InlineData("sel", 23)]
    [InlineData("prot", 32)]
    [InlineData("keys", 70)]
    [InlineData("key", 34)]
    [InlineData("cut", 6)]
    [InlineData("selrtf", 189)]
    [InlineData("into", 366)]
    [InlineData("rtf", 4)]
    [InlineData("code", 80)]
    [InlineData("find", 301)]
    public void Every_row_answers_as_VB6_does(string kind, int count)
    {
        var rows = File.ReadAllLines(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "RichTextBox", "rows.txt"))
            .Select(line => line.Split('\t')).Where(row => row[0] == kind).ToArray();
        rows.Should().HaveCount(count);
        var code = new StringBuilder($"""
            Private v As Variant, n As Long, d As String, ev As String
            Private Function H(ByVal s As String) As String
                Dim i As Long, c As Long
                For i = 1 To Len(s)
                    c = AscW(Mid$(s, i, 1))
                    If c < 0 Then c = c + 65536
                    If c > 31 And c < 127 Then H = H & Chr$(c) Else H = H & "<" & Hex$(c) & ">"
                Next
            End Function
            Private Function Place() As String
                Place = xRichTextBox.SelStart & "," & xRichTextBox.SelLength
            End Function
            Private Sub xRichTextBox_SelChange()
                ev = ev & " SelChange"
            End Sub
            Private Sub xRichTextBox_Change()
                ev = ev & " Change"
            End Sub
            Private Sub Form_Load()
                Clipboard.Clear: Clipboard.SetText "Q"
            End Sub
            Public Sub Report()
                With xRichTextBox
                    Debug.Print {Answers[kind]}
                End With
            End Sub

            """);
        foreach (var (row, i) in rows.Select((row, i) => (row, i)))
            code.Append($"Public Sub P{i}()\n    On Error Resume Next\n    v = Empty\n    With xRichTextBox\n        {row[1]}\n        n = Err.Number: d = Err.Description\n    End With\nEnd Sub\n");
        using var run = OptionTabStopTests.Start((MembersOfEveryControlTests.FormWith("RichTextBox", []) + code).ReplaceLineEndings("\r\n"));
        run.Errors.Should().BeEmpty();
        run.Window.GetVisualDescendants().OfType<VBRichTextBox>().Single().Focus();
        var wrong = new List<string>();
        for (var i = 0; i < rows.Length; i++)
        {
            run.Call("P" + i);
            foreach (Match key in Regex.Matches(rows[i][2], @"([+^]?)(?:\{(\w+)\}|(.))")) Press(run, key);
            run.Call("Report");
            if (run.Printed[^1].Trim() != rows[i][3]) wrong.Add($"{rows[i][1]} {rows[i][2]}\n    VB6: {rows[i][3]}\n    is:  {run.Printed[^1]}");
        }
        run.Errors.Should().BeEmpty();
        string.Join("\n", wrong).Should().BeEmpty();
    }

    private static void Press(OptionTabStopTests.Run run, Match key)
    {
        var modifiers = key.Groups[1].Value switch { "+" => RawInputModifiers.Shift, "^" => RawInputModifiers.Control, _ => RawInputModifiers.None };
        if (key.Groups[2].Success)
            run.Press(key.Groups[2].Value switch
            {
                "UP" => PhysicalKey.ArrowUp, "DOWN" => PhysicalKey.ArrowDown, "LEFT" => PhysicalKey.ArrowLeft, "RIGHT" => PhysicalKey.ArrowRight,
                "HOME" => PhysicalKey.Home, "END" => PhysicalKey.End, "BS" => PhysicalKey.Backspace, "DEL" => PhysicalKey.Delete,
                _ => throw new InvalidOperationException(key.Value),
            }, modifiers);
        else if (key.Groups[3].Value == "~")
        {
            run.Press(PhysicalKey.Enter);
        }
        else if (modifiers != RawInputModifiers.None) run.Press(key.Groups[3].Value == "v" ? PhysicalKey.V : PhysicalKey.E, modifiers);
        else
        {
            run.Window.KeyTextInput(key.Groups[3].Value);
            OptionTabStopTests.Pump();
        }
    }
}
