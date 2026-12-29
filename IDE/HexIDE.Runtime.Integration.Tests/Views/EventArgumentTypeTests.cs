using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// What an event passes by reference is a variable of the type its handler declares: a value put into it is converted, and one that
/// can't be leaves it as it was (#8990). The rows in TestData/EventArguments are VB6 SP6's, with real keys, native code and p-code
/// alike: 24 values in each event, what the parameter reads after that, and what comes of it.
/// </summary>
public class EventArgumentTypeTests
{
    private sealed record Row(string Event, string Assigned, string Reads, string Then);

    private static readonly Row[] Rows = File
        .ReadLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "EventArguments", "event-arguments.tsv"))
        .Skip(1).Select(line => line.Split('\t')).Select(cells => new Row(cells[0], cells[1], cells[2], cells[3])).ToArray();

    [AvaloniaTheory]
    [InlineData("press", "Text1_KeyPress(KeyAscii As Integer)")]
    [InlineData("down", "Text1_KeyDown(KeyCode As Integer, Shift As Integer)")]
    [InlineData("validate", "Text1_Validate(Cancel As Boolean)")]
    [InlineData("tab by code", "TabStrip1_BeforeClick(Cancel As Integer)")]
    [InlineData("queryunload", "Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)")]
    [InlineData("unload", "Form_Unload(Cancel As Integer)")]
    public void A_value_put_into_it_is_converted_as_VB6_does(string name, string handler)
    {
        var parameter = handler[(handler.IndexOf('(') + 1)..handler.IndexOf(' ')];
        var rows = Rows.Where(row => row.Event == name).ToList();
        rows.Should().HaveCount(24);

        // Joined, so a failure names every row that differs and not only the first.
        string.Join("\n", rows.Select(row => (row, Is: Outcome(name, handler, parameter, row.Assigned)))
                .Where(pair => pair.Is != Expected(pair.row))
                .Select(pair => $"{parameter} = {pair.row.Assigned}: {pair.Is}, in VB6 {pair.row.Reads} | {pair.row.Then}"))
            .Should().BeEmpty();
    }

    // KeyAscii at 5 or 6 types nothing in VB6, as most control characters do. HexIDE puts the character in, which is a fault of its own:
    // the parameter holds the right number.
    private static string Expected(Row row) => row.Event == "press" && (row.Reads.Split(' ')[^1] is "5" or "6")
        ? $"{row.Reads} | in the box: {row.Reads.Split(' ')[^1]}"
        : $"{row.Reads} | {row.Then}";

    // The procedure the parameter is handed on to writes to the event's own.
    [AvaloniaTheory]
    [InlineData("Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)")]
    [InlineData("Form_Unload(Cancel As Integer)")]
    public void A_procedure_it_is_handed_to_converts_as_well(string handler)
    {
        using var run = new Run($"""
            Private Sub {handler}
                Refuse Cancel
                Debug.Print TypeName(Cancel) & " " & Cancel
            End Sub
            Private Sub Refuse(x As Integer)
                x = True
            End Sub
            """);

        run.Window.Context.UnloadFromCloseBox();
        Dispatcher.UIThread.RunJobs();

        run.Printed.Should().Equal("Integer -1");
        run.Window.IsVisible.Should().BeTrue();
    }

    // VB6 was measured with the first. The event is the same one, so its Cancel is an Integer in the others too.
    [AvaloniaTheory]
    [InlineData("Set TabStrip1.SelectedItem = TabStrip1.Tabs(2)")]
    [InlineData("TabStrip1.Tabs(2).Selected = True")]
    [InlineData("click")]
    [InlineData("arrow key")]
    public void BeforeClick_has_an_Integer_however_the_tab_is_chosen(string way)
    {
        using var run = new Run($"""
            Private Sub TabStrip1_BeforeClick(Cancel As Integer)
                Cancel = True
                Debug.Print TypeName(Cancel) & " " & Cancel
            End Sub
            Private Sub Form_Load()
                TabStrip1.Tabs.Add , , "Second"
            End Sub
            Public Sub Choose()
                {(way.Contains("Tabs(2)") ? way : "")}
            End Sub
            """);
        var strip = run.Window.GetLogicalDescendants().OfType<VBTabStrip>().Single();

        if (way == "arrow key")
        {
            strip.Focus();
            run.Window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        }
        else if (way != "click")
            run.Window.Context.ExecuteSub("Choose");
        else
        {
            var tab = strip.TranslatePoint(new Point(60, 10), run.Window)!.Value;
            run.Window.MouseDown(tab, MouseButton.Left);
            run.Window.MouseUp(tab, MouseButton.Left);
        }
        Dispatcher.UIThread.RunJobs();

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Integer -1");
        strip.Model.SelectedItem!.Index.Should().Be(1);
    }

    private static string Outcome(string name, string handler, string parameter, string assigned)
    {
        using var run = new Run($"""
            Private Sub {handler}
                Dim was As String
                was = TypeName({parameter}) & " " & {parameter}
                On Error Resume Next
                {(assigned.Length == 0 ? "" : $"{parameter} = {assigned}")}
                Debug.Print was & " > " & TypeName({parameter}) & " " & {parameter} & IIf(Err.Number = 0, "", " e" & Err.Number)
            End Sub
            Private Sub Form_Load()
                TabStrip1.Tabs.Add , , "Second"
            End Sub
            Public Sub Choose()
                Set TabStrip1.SelectedItem = TabStrip1.Tabs(2)
            End Sub
            """);
        var window = run.Window;
        var text = window.GetLogicalDescendants().OfType<VBTextBox>().Single(box => VBProps.GetName(box) == "Text1");
        text.Focus();
        Dispatcher.UIThread.RunJobs();
        run.Printed.Clear();
        switch (name)
        {
            case "press" or "down":
                window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.None);
                window.KeyTextInput("a");
                break;
            case "validate": window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None); break;
            case "tab by code": window.Context.ExecuteSub("Choose"); break;
            default: window.Context.UnloadFromCloseBox(); break;
        }
        Dispatcher.UIThread.RunJobs();
        run.Errors.Should().BeEmpty();
        var then = name switch
        {
            "press" or "down" => "in the box: " + (text.Text is { Length: > 0 } typed ? string.Join(" ", typed.Select(c => (int)c)) : "empty"),
            "validate" => "the focus in " + (text.IsFocused ? "t1" : "t2"),
            "tab by code" => "tab " + window.GetLogicalDescendants().OfType<VBTabStrip>().Single().Model.SelectedItem!.Index,
            _ => window.IsVisible ? "still loaded" : "gone",
        };
        return string.Join(" / ", run.Printed) + " | " + then;
    }

    private sealed class Run : IDisposable
    {
        private readonly CancellationTokenSource cancellation = new();

        public List<string> Printed { get; } = [];
        public List<Exception> Errors { get; } = [];
        public VBFormRuntime Window { get; }

        public Run(string code)
        {
            var project = new ProjectDefinition(VBProjectType.EXE, "P");
            var form = new FormDeserializer().Deserialize(project, ("""
                VERSION 5.00
                Begin VB.Form Form1
                   ClientHeight = 3000
                   ClientWidth = 6000
                   Begin VB.TextBox Text1
                      Height = 495
                      Left = 120
                      TabIndex = 0
                      Top = 120
                      Width = 1215
                   End
                   Begin VB.TextBox Text2
                      Height = 495
                      Left = 1500
                      TabIndex = 1
                      Top = 120
                      Width = 1215
                   End
                   Begin MSComctlLib.TabStrip TabStrip1
                      Height = 1500
                      Left = 120
                      TabIndex = 2
                      Top = 900
                      Width = 5000
                   End
                End
                Attribute VB_Name = "Form1"

                """ + code).ReplaceLineEndings("\r\n"), Substitute.For<IDeserializeErrorSink>())!;
            project.AddForm(form);
            VBDebugConsole.Output += Print;
            VBWindowContext.Faulted += OnError;
            VBWindowContext.RunTimeError += OnError;
            VBWindowContext.CompileError += OnError;
            VBLoader.RunForm(form, cancellation.Token, out var window);
            Window = window;
            Dispatcher.UIThread.RunJobs();
        }

        private void Print(string text) => Printed.Add(text.TrimEnd());
        private void OnError(VBWindowContext _, Exception error) => Errors.Add(error);

        public void Dispose()
        {
            cancellation.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= Print;
            VBWindowContext.Faulted -= OnError;
            VBWindowContext.RunTimeError -= OnError;
            VBWindowContext.CompileError -= OnError;
            cancellation.Dispose();
        }
    }
}
