using Avalonia.Controls;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 IDE measurements: docs/vb6-fidelity-oracle/control-arrays.md ("When F5 checks an event procedure's
// declaration" and "What counts as an empty procedure for F5's declaration check", #6318).
public class EmptyHandlerTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string message) { }
    }

    private static string Source(bool element, string handler, string body = "") =>
        "VERSION 5.00\nBegin VB.Form Form1\n"
        + (element ? "Begin VB.CommandButton Command1\nIndex = 0\n" : "Begin VB.TextBox Text1\nText = \"Text1\"\n")
        + "End\nEnd\nAttribute VB_Name = \"Form1\"\n"
        + "Private Sub Form_Initialize()\nDebug.Print \"initialize\"\nEnd Sub\n"
        + $"Private Sub {handler}\n{body}End Sub\n";

    private static (List<string> Printed, List<Exception> Errors) Run(
        string source, Action<VBFormRuntime>? raiseEvent = null)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var printed = new List<string>();
        var errors = new List<Exception>();
        void Compile(VBWindowContext _, VBCompileErrorException error) => errors.Add(error);
        void Fault(VBWindowContext _, Exception error) => errors.Add(error);
        void Runtime(VBWindowContext _, VBRunTimeException error) => errors.Add(error);
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.CompileError += Compile;
        VBWindowContext.Faulted += Fault;
        VBWindowContext.RunTimeError += Runtime;
        try
        {
            VBLoader.RunForm(form, CancellationToken.None, out var window);
            try
            {
                Dispatcher.UIThread.RunJobs();
                if (raiseEvent is not null && errors.Count == 0)
                {
                    printed.Select(s => s.Trim()).Should().Equal("initialize");
                    raiseEvent(window);
                    Dispatcher.UIThread.RunJobs();
                }
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.CompileError -= Compile;
            VBWindowContext.Faulted -= Fault;
            VBWindowContext.RunTimeError -= Runtime;
        }
        return (printed, errors);
    }

    private static void ChangeText(VBFormRuntime window)
    {
        var textBox = window.Context.FormInstance!.Controls!.All.OfType<VBTextBox>().Single();
        textBox.Text = "x";
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("\n")]
    public void An_empty_Change_with_an_extra_parameter_does_not_stop_the_form_or_run_on_Change(string body)
    {
        var run = Run(Source(false, "Text1_Change(X As Integer)", body), ChangeText);
        run.Errors.Should().BeEmpty();
        run.Printed.Select(s => s.Trim()).Should().Equal("initialize");
    }

    [AvaloniaFact]
    public void An_empty_element_Click_without_Index_does_not_stop_the_form_or_run_on_Click()
    {
        var run = Run(Source(true, "Command1_Click()"), window =>
        {
            var button = window.Context.FormInstance!.Controls!.All.OfType<VBCommandButton>().Single();
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        });
        run.Errors.Should().BeEmpty();
        run.Printed.Select(s => s.Trim()).Should().Equal("initialize");
    }

    [AvaloniaTheory]
    [InlineData(false, "Text1_Change(X As Integer)", "    ' only a comment\n")]
    [InlineData(false, "Text1_Change(X As Integer)", "    Rem only a remark\n")]
    [InlineData(false, "Text1_Change(X As Integer)", "    Debug.Print X\n")]
    [InlineData(true, "Command1_Click(Index As Long)", "")]
    public void The_remaining_mismatches_stop_before_Initialize_at_the_handler_declaration(
        bool element, string handler, string body)
    {
        var source = Source(element, handler, body);
        var run = Run(source);
        run.Printed.Should().BeEmpty();
        var error = run.Errors.Should().ContainSingle().Subject.Should().BeOfType<VBCompileErrorException>().Subject;
        error.Message.Should().Be("Compile error:\n\nProcedure declaration does not match description of event or procedure having the same name");
        var line = source[..source.IndexOf($"Private Sub {handler}", StringComparison.Ordinal)].Count(c => c == '\n') + 1;
        error.Line.Should().Be(line);
        ErrorLocation.Of(error).Should().Be(new ErrorLocation("Form1", line));
    }

    [AvaloniaFact]
    public void An_empty_matching_Change_runs_without_error()
    {
        var run = Run(Source(false, "Text1_Change()"), ChangeText);
        run.Errors.Should().BeEmpty();
        run.Printed.Select(s => s.Trim()).Should().Equal("initialize");
    }

    private static string ListViewSource(string handler, string body = "Debug.Print \"handler\"", string properties = "") =>
        $$"""
        VERSION 5.00
        Begin VB.Form Form1
           Begin MSComctlLib.ListView ListView1
              {{properties}}Height = 2400
              Width = 4000
           End
        End
        Attribute VB_Name = "Form1"
        Private Sub Form_Initialize()
            Debug.Print "initialize"
        End Sub
        Private Sub {{handler}}
            {{body}}
        End Sub
        """;

    // The ListView declarations were measured in VB6 SP6's IDE (#6261). These tests exercise HexIDE's count check.
    [AvaloniaFact]
    public void A_ListView_ItemClick_with_its_VB6_declaration_lets_the_form_run()
    {
        var run = Run(ListViewSource("ListView1_ItemClick(ByVal Item As MSComctlLib.ListItem)"));

        run.Errors.Should().BeEmpty();
        run.Printed.Select(s => s.Trim()).Should().Equal("initialize");
    }

    // VB6 SP6 refused ItemClick without ByVal at F5 and /make, and ran it with an empty body
    // (docs/vb6-fidelity-oracle/a-listview-handler-declared-without-byval.md, #6457). ItemCheck and ColumnClick follow
    // from the ByVal VB6's own stubs give them (#6261), not from a measurement of their own.
    [AvaloniaTheory]
    [InlineData("ListView1_ItemClick(Item As MSComctlLib.ListItem)")]
    [InlineData("ListView1_ItemCheck(Item As MSComctlLib.ListItem)")]
    [InlineData("ListView1_ColumnClick(ColumnHeader As MSComctlLib.ColumnHeader)")]
    public void A_nonempty_ListView_handler_taking_by_reference_what_the_event_passes_ByVal_stops_the_form(string handler)
    {
        var source = ListViewSource(handler);
        var run = Run(source);

        run.Printed.Should().BeEmpty();
        var error = run.Errors.Should().ContainSingle().Subject.Should().BeOfType<VBCompileErrorException>().Subject;
        error.Message.ReplaceLineEndings("\n").Should().Be(
            "Compile error:\n\nProcedure declaration does not match description of event or procedure having the same name");
        var text = source.ReplaceLineEndings("\n");
        var line = text[..text.IndexOf($"Private Sub {handler}", StringComparison.Ordinal)].Count(c => c == '\n') + 1;
        error.Line.Should().Be(line);
        ErrorLocation.Of(error).Should().Be(new ErrorLocation("Form1", line));
    }

    // An array element's Index comes first, so the passing is compared one parameter on. VB6 wasn't measured with a
    // ListView array; this follows from the element rows (#4205) and the ItemClick rows (#6457), reasoned.
    [AvaloniaTheory]
    [InlineData("ListView1_ItemClick(Index As Integer, ByVal Item As MSComctlLib.ListItem)", true)]
    [InlineData("ListView1_ItemClick(Index As Integer, Item As MSComctlLib.ListItem)", false)]
    public void A_ListView_array_elements_ItemClick_is_checked_after_its_Index(string handler, bool runs)
    {
        var run = Run(ListViewSource(handler, properties: "Index = 0\n"));

        if (runs)
        {
            run.Errors.Should().BeEmpty();
            run.Printed.Select(s => s.Trim()).Should().Equal("initialize");
        }
        else
        {
            run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>();
            run.Printed.Should().BeEmpty();
        }
    }

    [AvaloniaFact]
    public void An_empty_ListView_ItemClick_without_ByVal_lets_the_form_run()
    {
        var run = Run(ListViewSource("ListView1_ItemClick(Item As MSComctlLib.ListItem)", body: ""));

        run.Errors.Should().BeEmpty();
        run.Printed.Select(s => s.Trim()).Should().Equal("initialize");
    }

    // ByVal on an argument the event itself passes by reference isn't measured (#4205 varied only an element's Index),
    // so it isn't checked.
    [AvaloniaFact]
    public void A_ListView_BeforeLabelEdit_taking_Cancel_ByVal_lets_the_form_run()
    {
        var run = Run(ListViewSource("ListView1_BeforeLabelEdit(ByVal Cancel As Integer)"));

        run.Errors.Should().BeEmpty();
        run.Printed.Select(s => s.Trim()).Should().Equal("initialize");
    }

    [AvaloniaFact]
    public void A_ListView_ItemClick_declared_as_VB6_writes_it_runs_and_reads_its_Item()
    {
        const string source = """
            VERSION 5.00
            Begin VB.Form Form1
               Begin MSComctlLib.ListView ListView1
                  Height = 2400
                  Width = 4000
               End
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Initialize()
                Debug.Print "initialize"
            End Sub
            Private Sub Form_Load()
                ListView1.ListItems.Add , , "one"
                ListView1.ListItems.Add , , "two"
            End Sub
            Private Sub ListView1_ItemClick(ByVal Item As MSComctlLib.ListItem)
                Debug.Print "clicked " & Item.Text
            End Sub
            """;
        var run = Run(source, window =>
        {
            var list = window.Context.FormInstance!.Controls!.All.OfType<VBListView>().Single();
            list.RaiseEvent(new Avalonia.Input.KeyEventArgs
            {
                RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Down,
            });
        });

        run.Errors.Should().BeEmpty();
        run.Printed.Select(s => s.Trim()).Should().Equal("initialize", "clicked two");
    }

    [AvaloniaFact]
    public void A_nonempty_ListView_BeforeLabelEdit_with_an_extra_parameter_stops_the_form()
    {
        var run = Run(ListViewSource("ListView1_BeforeLabelEdit(Cancel As Integer, Extra As Integer)"));

        var error = run.Errors.Should().ContainSingle().Subject.Should().BeOfType<VBCompileErrorException>().Subject;
        error.Message.ReplaceLineEndings("\n").Should().Be(
            "Compile error:\n\nProcedure declaration does not match description of event or procedure having the same name");
        run.Printed.Should().BeEmpty();
    }
}
