using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;
using HexIDE.Integration.Tests;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Every name on every intrinsic control's own list, through CallByName with each call type and up to two arguments, against what
/// vb6.exe gave (#7569, oracle page every-name-on-every-intrinsic-control-through-callbyname.md). TestData/CallByName/controls.tsv is that measurement: a number is the error,
/// and a type name is what <c>v = CallByName(...)</c> left in a Variant.
/// </summary>
public sealed class CallByNameInventoryTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "hexide-callbyname-list-" + Guid.NewGuid().ToString("N"));
    public CallByNameInventoryTests() => Directory.CreateDirectory(folder);
    public void Dispose() { try { Directory.Delete(folder, true); } catch (IOException) { } }
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    // Where HexIDE answers and VB6's answer was something else, and why.
    private static readonly Dictionary<string, string> Different = new()
    {
        ["DriveListBox.ListIndex, 4, 1"] = "the measured machine had one drive",
        ["DriveListBox.TopIndex, 4, 1"] = "the measured machine had one drive",
        ["HScrollBar.RightToLeft, 4, 1"] = "VB6 gives 7 on a Windows without right-to-left support",
        ["VScrollBar.RightToLeft, 4, 1"] = "VB6 gives 7 on a Windows without right-to-left support",
        ["FileListBox.FileName, 4, 1"] = "a file name that isn't in the folder is 53, which HexIDE doesn't check",
    };

    // These go when the machine running the test has one drive too, as CI's Linux one has, so they never count as out of date.
    private static bool DependsOnTheDrives(string cell) => cell.StartsWith("DriveListBox.", StringComparison.Ordinal);

    // What the list, the call type and the arguments decide between them. HexIDE gives these whether or not it has the member itself.
    private static readonly string[] Decided = ["438", "450", "446", "385", "344", "13", "382", "383"];

    // Methods HexIDE doesn't reach through CallByName at all (#7123), whatever the arguments.
    private static readonly string[] NotReached = ["Circle", "Line", "PSet", "PaintPicture", "Scale"];

    private static string[][] Rows() => File.ReadAllLines(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests",
        "TestData", "CallByName", "controls.tsv")).Select(line => line.Split('\t')).ToArray();

    [AvaloniaTheory]
    [InlineData("PictureBox"), InlineData("Label"), InlineData("TextBox"), InlineData("Frame"), InlineData("CommandButton")]
    [InlineData("CheckBox"), InlineData("OptionButton"), InlineData("ComboBox"), InlineData("ListBox"), InlineData("HScrollBar")]
    [InlineData("VScrollBar"), InlineData("Timer"), InlineData("DriveListBox"), InlineData("DirListBox"), InlineData("FileListBox")]
    [InlineData("Shape"), InlineData("Line"), InlineData("Image"), InlineData("Menu")]
    public async Task Every_listed_name_answers_as_VB6_does(string type)
    {
        var rows = Rows();
        var calls = rows[0][2..];
        var wrong = new List<string>();
        var refused = new List<string>();
        var stale = new List<string>();
        var answered = 0;
        await With(type, calls, async ask =>
        {
            foreach (var row in rows.Where(r => r[0] == type))
                for (var i = 0; i < calls.Length; i++)
                {
                    var cell = $"{type}.{row[1]}, {calls[i]}";
                    var expected = row[i + 2];
                    try
                    {
                        var actual = await ask(row[1], i);
                        answered++;
                        if (actual != expected && !Different.ContainsKey(cell)) wrong.Add($"{cell}: VB6 {expected}, HexIDE {actual}");
                        if (actual == expected && Different.ContainsKey(cell) && !DependsOnTheDrives(cell)) stale.Add(cell);
                    }
                    catch (NotImplementedException ex)
                    {
                        // A DataFormat reads as an object, and it's the assignment to v that VB6 refuses with 438.
                        var isRead = row[1] == "DataFormat" && calls[i] is "2" or "3";
                        if (Decided.Contains(expected) && !isRead && !(type == "PictureBox" && NotReached.Contains(row[1]))) refused.Add($"{cell}: VB6 {expected}, HexIDE refuses: {ex.Message}");
                    }
                }
        });

        string.Join("\n", wrong).Should().BeEmpty();
        string.Join("\n", refused).Should().BeEmpty();
        string.Join("\n", stale).Should().BeEmpty("a difference that's gone comes off the list");
        answered.Should().BeGreaterThan(100);
    }

    // The same page's other half: names a control's list leaves out, call types that aren't one of VB6's five, and the default member
    // under the name "".
    [AvaloniaTheory]
    [InlineData("PictureBox"), InlineData("Label"), InlineData("TextBox"), InlineData("Frame"), InlineData("CommandButton")]
    [InlineData("CheckBox"), InlineData("OptionButton"), InlineData("ComboBox"), InlineData("ListBox"), InlineData("HScrollBar")]
    [InlineData("VScrollBar"), InlineData("Timer"), InlineData("DriveListBox"), InlineData("DirListBox"), InlineData("FileListBox")]
    [InlineData("Shape"), InlineData("Line"), InlineData("Image"), InlineData("Menu")]
    public async Task An_unlisted_name_and_an_unknown_call_type_are_438(string type)
    {
        string[] arguments = ["", ", 1", ", 1, 2", ", Form1"];
        var calls = new[] { 0, 1, 2, 3, 4, 5, 6, 8, 16, -1 }.SelectMany(kind => arguments.Select(a => kind + a)).ToArray();
        var wrong = new List<string>();
        await With(type, calls, async ask =>
        {
            for (var i = 0; i < calls.Length; i++)
            {
                async Task Is(string name, string expected)
                {
                    var actual = await ask(name, i);
                    if (actual != expected) wrong.Add($"{type}.{(name == "" ? "(default)" : name)}, {calls[i]}: VB6 {expected}, HexIDE {actual}");
                }
                await Is("Nope", calls[i] is "4" or "8" ? "446" : "438");
                if (calls[i].Split(',')[0] is not ("2" or "3" or "4" or "8")) await Is("", "438");
                else if (calls[i] is "4" or "8") await Is("", "446");
                else if (calls[i][0] is '2' or '3' && calls[i].Length > 1) await Is("", "344");
            }
        });
        string.Join("\n", wrong).Should().BeEmpty();
    }

    // AddItem, RemoveItem and Clear are hidden on these controls' lists, and check their arguments before they're refused.
    [AvaloniaTheory]
    [InlineData("AddItem", "450", "438", "438", "450")]
    [InlineData("RemoveItem", "450", "13", "450", "450")]
    [InlineData("Clear", "438", "450", "450", "450")]
    public async Task A_hidden_list_method_checks_its_arguments_first(string method, params string[] expected)
    {
        string[] calls = ["1", "1, \"x\"", "1, \"x\", 0", "1, \"x\", 0, 1"];
        foreach (var type in CallByNameExceptions.HiddenMethodControls)
        {
            var answers = new List<string>();
            await With(type, calls, async ask =>
            {
                for (var i = 0; i < calls.Length; i++) answers.Add(await ask(method, i));
            });
            answers.Should().Equal(expected, type);
        }
    }

    // Neither list has Drag, and VB6 takes it.
    [AvaloniaTheory]
    [InlineData("Shape")]
    [InlineData("Line")]
    public async Task A_Shape_and_a_Line_take_Drag(string type)
    {
        string[] calls = ["1", "1, 0", "1, 1", "1, 2", "1, 3", "1, \"x\"", "1, 0, 0"];
        var answers = new List<string>();
        await With(type, calls, async ask =>
        {
            for (var i = 0; i < calls.Length; i++) answers.Add(await ask("Drag", i));
        });
        answers.Should().Equal("Empty", "Empty", "Empty", "Empty", "5", "13", "450");
    }

    private async Task With(string type, string[] calls, Func<Func<string, int, Task<string>>, Task> body)
    {
        var size = type switch
        {
            "Menu" => "      Caption = \"M\"",
            "Timer" => "      Left = 100\r\n      Top = 100",
            "Line" => "      X1 = 100\r\n      X2 = 700\r\n      Y1 = 100\r\n      Y2 = 400",
            "ComboBox" or "DriveListBox" => "      Height = 315\r\n      Left = 100\r\n      Top = 100\r\n      Width = 705",
            _ => "      Height = 600\r\n      Left = 100\r\n      Top = 100\r\n      Width = 705",
        };
        var form = $"""
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "Form1"
               ClientHeight = 4500
               ClientWidth = 6000
               Begin VB.{type} x
            {size}
               End
            End
            Attribute VB_Name = "Form1"
            Public Sub Conceal()
                Me.Hide     ' the measured form was loaded and never shown, so SetFocus is 5
            End Sub
            Public Sub Ask(ByVal m As String, ByVal i As Long)
                Dim v As Variant, o As Object
                Set o = Me.Controls("x")
                On Error Resume Next
                If TypeName(o) = "ListBox" Or TypeName(o) = "ComboBox" Then o.Clear     ' each call was measured on an empty list
                ' Two files and no folders, whatever machine this runs on, and no Pattern left by an earlier call.
                If TypeName(o) = "DirListBox" Or TypeName(o) = "FileListBox" Then o.Path = "{folder}"
                If TypeName(o) = "FileListBox" Then o.Pattern = "*.*"
                Err.Clear
                Select Case i
            {string.Join("\n", calls.Select((call, i) => $"    Case {i}: v = CallByName(o, m, {call.Replace("Form1", "Me")})"))}
                End Select
                If Err.Number Then Debug.Print CStr(Err.Number) Else Debug.Print TypeName(v)
            End Sub
            """;
        File.WriteAllText(Path.Combine(folder, "Form1.frm"), form.ReplaceLineEndings("\r\n"), Encoding.ASCII);
        File.WriteAllText(Path.Combine(folder, "P.vbp"), "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n", Encoding.ASCII);
        var project = (await new ProjectLoader().LoadAsync(Path.Combine(folder, "P.vbp"), new NullSink())).Project;
        var printed = new List<string>();
        Action<string> print = printed.Add;
        using var cancel = new CancellationTokenSource();
        VBDebugConsole.Output += print;
        _ = VBLoader.RunMadeProgram(project, cancel.Token, out var window);
        try
        {
            Dispatcher.UIThread.RunJobs();
            var context = FormRoot.View(window)!.Context;
            await context.ControlEvent("Conceal");
            await body(async (member, call) =>
            {
                printed.Clear();
                await context.ControlEvent("Ask", [new Vb6Value(member), new Vb6Value((long)call)]);
                return printed.Single();
            });
        }
        finally
        {
            VBDebugConsole.Output -= print;
            cancel.Cancel();
            window?.Close();
        }
    }
}
