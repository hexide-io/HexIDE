using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// What listens to a form through <c>WithEvents</c> hears its events (#8368). Each expected line is what the same program wrote on
/// VB6 SP6 on 2026-12-24, native and p-code alike, except where a test says otherwise. F is the form's own handler; A, B and C
/// are classes, attached in that order.
/// </summary>
public class FormListenerTests
{
    [AvaloniaFact]
    public async Task A_control_the_class_itself_puts_in_a_variable_As_Form_is_13()
    {
        var printed = await Run("On Error Resume Next\nDim h As Spy\nLoad Form2: Set h = New Spy: h.Hear Form2.Command1: Buf = \"\": L CStr(Err.Number): Out\nUnload Form2",
            "", Form("Form2", ""));

        printed.Should().Equal("13");
    }

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private static string Handlers(string variable, string who, params string[] events) => string.Concat(events.Select(e =>
    {
        var name = e.Split('(')[0];
        return $"Private Sub {variable}_{name}({(e.Contains('(') ? e[(name.Length + 1)..^1] : "")})\n"
            + (e.Contains("Cancel") ? $"L {who} & \" {name} \" & Cancel\nIf CancelAt = {who} & \" {name}\" Then Cancel = 5\n" : $"L {who} & \" {name}\"\n")
            + $"Act {who} & \" {name}\"\nEnd Sub\n";
    }));

    private static readonly string[] Events =
    [
        "Load", "Resize", "QueryUnload(Cancel As Integer, UnloadMode As Integer)", "Unload(Cancel As Integer)", "Initialize", "Terminate",
        "Click", "MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)", "MouseUp(Button As Integer, Shift As Integer, X As Single, Y As Single)"
    ];

    private static readonly string Spy = "Public Who As String\nPrivate WithEvents frm As Form\nPublic Sub Hear(ByVal f As Object)\nSet frm = f\nEnd Sub\n"
        + "Private Sub Class_Terminate()\nL Who & \" ends\"\nAct Who & \" ends\"\nEnd Sub\n" + Handlers("frm", "Who", Events)
        + "Public WithEvents Box As CommandButton, WithEvents F2 As Form\nPublic Event Ev()\nPublic Sub Fire()\nRaiseEvent Ev\nEnd Sub\n";

    // At the event On1 names, once, Act does what Do1 says.
    private const string Module = """
        Public Buf As String, a As Spy, b As Spy, c As Spy, On1 As String, Do1 As String, F As Form1, CancelAt As String
        Public Sub L(ByVal s As String)
            Buf = Buf & IIf(Len(Buf), ", ", "") & s
        End Sub
        Public Sub Out()
            Debug.Print Buf: Buf = ""
        End Sub
        Public Function Listener(ByVal who As String) As Spy
            Set Listener = New Spy: Listener.Who = who: Listener.Hear F
        End Function
        Public Sub Act(ByVal at As String)
            If at <> On1 Then Exit Sub
            On1 = ""
            Select Case Do1
                Case "attach c": Set c = Listener("C")
                Case "let a go": a.Hear Nothing
                Case "let b go": b.Hear Nothing
                Case "end a": Set a = Nothing
                Case "end b": Set b = Nothing
                Case "attach a again": a.Hear Nothing: a.Hear F
                Case "error": Err.Raise 5
                Case "resize": F.Width = F.Width + 600
            End Select
        End Sub

        """;

    private static string Form(string name, string code) => $"""
        VERSION 5.00
        Begin VB.Form {name}
           ClientHeight = 2000
           ClientWidth = 3000
           Begin VB.CommandButton Command1
              Height = 375
              Width = 1215
           End
        End
        Attribute VB_Name = "{name}"

        """ + code;

    /// <summary>Runs <paramref name="main"/> as the project's Sub Main, and gives what it printed.</summary>
    private static Task<List<string>> Run(string main, string form1More = "", params string[] otherForms) =>
        RunThen(null, main, form1More, otherForms);

    /// <summary>The same, with <paramref name="during"/> run while the forms Sub Main left are showing. Then the program is stopped.</summary>
    private static async Task<List<string>> RunThen(Action? during, string main, string form1More = "", params string[] otherForms)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        foreach (var form in otherForms.Prepend(Form("Form1", Handlers("Form", "\"F\"", Events) + form1More)))
            project.AddForm(new FormDeserializer().Deserialize(project, form.ReplaceLineEndings("\r\n"), new NullSink())!);
        foreach (var (name, kind, code) in new[] { ("Module1", ModuleKind.StandardModule, Module + "Sub Main()\n" + main + "\nEnd Sub\n"), ("Spy", ModuleKind.ClassModule, Spy) })
        {
            var module = new ModuleDefinition(project, name, kind);
            module.UpdateCode(code.ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }
        var printed = new List<string>();
        void Faulted(VBWindowContext _, Exception e) => printed.Add("fault: " + e.Message);
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += Faulted;
        VBWindowContext.CompileError += Faulted;
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            var program = VBLoader.RunMadeProgram(project, stop.Token, out _,
                debugController: null, commandLine: null, waitForForms: during is not null);
            if (during is not null)
            {
                during();
                stop.Cancel();
            }
            await program;
            return printed;
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }

    private const string TwoListen = "Set F = New Form1: Set a = Listener(\"A\"): Set b = Listener(\"B\"): Buf = \"\"\n";
    private const string End = "\nCancelAt = \"\": On1 = \"\": Unload F: Set a = Nothing: Set b = Nothing: Set c = Nothing: Set F = Nothing";

    [AvaloniaFact]
    public async Task A_form_is_heard_from_its_Load_to_its_Unload_after_its_own_handlers()
    {
        var printed = await Run(TwoListen + "Load F: Out\nF.Width = 5000: Out\nUnload F: Out\nSet a = Nothing: Set b = Nothing: Out\nSet F = Nothing: Out");

        printed.Should().Equal("F Load, B Load, A Load", "F Resize, B Resize, A Resize",
            "F QueryUnload 0, B QueryUnload 0, A QueryUnload 0, F Unload 0, B Unload 0, A Unload 0", "A ends, B ends", "F Terminate");
    }

    // The first line is the event in which it happens, the second the next Resize.
    [AvaloniaTheory]
    [InlineData("F Load", "attach c", "F Load, B Load, A Load", "F Resize, C Resize, B Resize, A Resize")]
    [InlineData("F Resize", "attach c", "F Resize, B Resize, A Resize", "F Resize, C Resize, B Resize, A Resize")]
    [InlineData("A Resize", "attach c", "F Resize, B Resize, A Resize", "F Resize, C Resize, B Resize, A Resize")]
    [InlineData("F Resize", "let a go", "F Resize, B Resize", "F Resize, B Resize")]
    [InlineData("F Resize", "let b go", "F Resize, A Resize", "F Resize, A Resize")]
    [InlineData("B Resize", "let a go", "F Resize, B Resize", "F Resize, B Resize")]
    [InlineData("B Resize", "let b go", "F Resize, B Resize, A Resize", "F Resize, A Resize")]
    [InlineData("F Resize", "end a", "F Resize, A ends, B Resize", "F Resize, B Resize")]
    [InlineData("B Resize", "end a", "F Resize, B Resize, A ends", "F Resize, B Resize")]
    [InlineData("B Resize", "end b", "F Resize, B Resize, B ends, A Resize", "F Resize, A Resize")]
    [InlineData("F Resize", "attach a again", "F Resize, B Resize", "F Resize, A Resize, B Resize")]
    [InlineData("B Resize", "attach a again", "F Resize, B Resize", "F Resize, A Resize, B Resize")]
    public async Task Attaching_or_letting_go_inside_an_event(string at, string what, string then, string next)
    {
        var start = at.EndsWith("Load") ? "" : "Load F: Buf = \"\"\n";
        var first = at.EndsWith("Load") ? "Load F: Out\n" : "F.Width = F.Width + 600: Out\n";

        var printed = await Run($"{TwoListen}{start}On1 = \"{at}\": Do1 = \"{what}\"\n{first}F.Width = F.Width + 600: Out{End}");

        printed.Should().Equal(then, next);
    }

    // The rows from here to Cancel's are #8018's.
    [AvaloniaFact]
    public async Task A_listener_hears_what_its_own_Class_Terminate_does_to_the_form()
    {
        var printed = await Run($"{TwoListen}Load F: Buf = \"\": On1 = \"A ends\": Do1 = \"resize\"\nSet a = Nothing: Out\nF.Width = F.Width + 600: Out{End}");

        printed.Should().Equal("A ends, F Resize, B Resize, A Resize", "F Resize, B Resize");
    }

    [AvaloniaFact]
    public async Task A_form_hears_an_object_after_it_unloads_and_in_its_own_Form_Terminate()
    {
        var listener = Form("Form2", "Public WithEvents S As Spy\nPrivate Sub S_Ev()\nL \"G Ev\"\nEnd Sub\n"
            + "Private Sub Form_Terminate()\nL \"G ends\": S.Fire: L \"G fired\"\nEnd Sub\n");

        var printed = await Run("Dim g As Form2, s As Spy\nSet s = New Spy: Set g = New Form2: Load g: Set g.S = s\ns.Fire: Out\nUnload g: s.Fire: Out\n"
            + "Set g = Nothing: Out\ns.Fire: Out", "", listener);

        printed.Should().Equal("G Ev", "G Ev", "G ends, G Ev, G fired", "");
    }

    // Each holds the right thing first, which goes on being heard after the 13.
    [AvaloniaTheory]
    [InlineData("Form1", "Set h.V = F", "New Form2", "F.DoPing", "H Ping")]
    [InlineData("Form1", "Set h.V = F", "New Spy", "F.DoPing", "H Ping")]
    [InlineData("TextBox", "Set h.V = g.Text1", "New Spy", "g.Text1.Text = \"two\"", "own two, H Change")]
    [InlineData("TextBox", "Set h.V = g.Text1", "New Form2", "g.Text1.Text = \"two\"", "own two, H Change")]
    [InlineData("Form", "Set h.V = F", "New Spy", "F.Width = F.Width + 600", "F Resize, H Resize")]
    [InlineData("Form", "Set h.V = F", "g.Text1", "F.Width = F.Width + 600", "F Resize, H Resize")]
    [InlineData("Form", "Set h.V = F", "F.Font", "F.Width = F.Width + 600", "F Resize, H Resize")]
    [InlineData("TextBox", "Set h.V = g.Text1", "F.Font", "g.Text1.Text = \"two\"", "own two, H Change")]
    public async Task What_it_is_not_declared_as_is_refused(string type, string first, string wrong, string then, string heard)
    {
        var holder = Form("Form2", "Private Sub Text1_Change()\nL \"own \" & Text1.Text\nEnd Sub\n")
            .Replace("   Begin VB.CommandButton", "   Begin VB.TextBox Text1\n      Height = 300\n      Width = 1200\n   End\n   Begin VB.CommandButton");
        var listener = Form("Form3", $"Public WithEvents V As {type}\n" + string.Concat(new[] { "Ping", "Change", "Resize" }.Select(e => $"Private Sub V_{e}()\nL \"H {e}\"\nEnd Sub\n")));

        var printed = await Run("On Error Resume Next\nDim g As Form2, h As Form3, o As Object\n"
            + $"Set F = New Form1: Set g = New Form2: Set h = New Form3: Load F: Load g: Load h\n{first}\nSet o = {wrong}: Set h.V = o: Buf = \"\": L CStr(Err.Number): Out\n{then}: Out\n"
            + "Set o = Nothing: Unload h: Unload g: Unload F", "Public Event Ping()\nPublic Sub DoPing()\nRaiseEvent Ping\nEnd Sub\n", holder, listener);

        printed.Should().Equal("13", heard);
    }

    [AvaloniaTheory]
    [InlineData("Form", "MDIForm1", "459")]
    [InlineData("MDIForm", "MDIForm1", "0")]
    [InlineData("MDIForm", "New Form1", "13")]
    [InlineData("MDIForm", "New Spy", "13")]
    public async Task An_MDI_form_goes_only_into_one_declared_As_MDIForm(string type, string given, string error)
    {
        var mdi = "VERSION 5.00\nBegin VB.MDIForm MDIForm1\n   ClientHeight = 3000\n   ClientWidth = 4500\nEnd\nAttribute VB_Name = \"MDIForm1\"\n";
        var listener = Form("Form3", $"Public WithEvents V As {type}\n");

        var printed = await Run($"On Error Resume Next\nDim h As Form3, o As Object\nSet h = New Form3: Load MDIForm1\nSet o = {given}: Set h.V = o: Buf = \"\": L CStr(Err.Number): Out\n"
            + "Set h.V = Nothing: Set o = Nothing: Unload MDIForm1", "", mdi, listener);

        printed.Should().Equal(error);
    }

    [AvaloniaTheory]
    [InlineData("Set h.F2 = o")]
    [InlineData("CallByName h, \"F2\", 8, o")]
    public async Task A_control_given_to_a_classs_variable_As_Form_is_13(string set)
    {
        var printed = await Run($"On Error Resume Next\nDim h As Spy, o As Object\nLoad Form2: Set h = New Spy: Set o = Form2.Command1\n{set}: Buf = \"\": L CStr(Err.Number): Out\nUnload Form2",
            "", Form("Form2", ""));

        printed.Should().Equal("13");
    }

    [AvaloniaFact]
    public async Task A_control_given_to_a_classs_variable_from_outside_is_refused_rather_than_unheard()
    {
        var run = () => Run("Load Form2: Set a = New Spy: Set a.Box = Form2.Command1", "", Form("Form2", ""));

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#8338*");
    }

    [AvaloniaFact]
    public async Task A_control_given_to_a_forms_variable_from_outside_is_heard()
    {
        static string Box(string name, int top, string more = "") =>
            $"   Begin VB.TextBox {name}\n      Height = 300\n{more}      Top = {top}\n      Width = 1200\n   End\n";
        var holder = Form("Form2", "Private Sub Text1_Change()\nL \"own \" & Text1.Text\nEnd Sub\n")
            .Replace("   Begin VB.CommandButton", Box("Text1", 400) + Box("Text2", 800) + Box("Arr", 1200, "      Index = 0\n") + "   Begin VB.CommandButton");
        var listener = Form("Form3", "Public WithEvents txt As TextBox\nPrivate Sub txt_Change()\nL \"G \" & txt.Text\nEnd Sub\n");

        var printed = await Run("""
            On Error Resume Next
            Dim g As Form2, h As Form3, o As Object
            Set g = New Form2: Set h = New Form3: Load g: Load h
            Set h.txt = g.Text1: g.Text1.Text = "one": Out
            Set o = g.Command1: Set h.txt = o: L CStr(Err.Number): Err.Clear: g.Text1.Text = "two": Out
            Set h.txt = g.Arr(0): L CStr(Err.Number): Err.Clear: g.Text1.Text = "three": g.Arr(0).Text = "three": Out
            Set h.txt = g.Text2: g.Text1.Text = "four": g.Text2.Text = "four": Out
            CallByName h, "txt", 8, g.Text1: L CStr(Err.Number): g.Text1.Text = "five": g.Text2.Text = "five": Out
            Set h.txt = Nothing: g.Text1.Text = "six": Out
            Unload h: Unload g
            """, "", holder, listener);

        printed.Should().Equal("own one, G one", "13, own two, G two", "459, own three, G three", "own four, G four", "0, own five, G five", "own six");
    }

    [AvaloniaTheory]
    [InlineData("F QueryUnload", "F QueryUnload 0, B QueryUnload 5, A QueryUnload 5")]
    [InlineData("A QueryUnload", "F QueryUnload 0, B QueryUnload 0, A QueryUnload 0")]
    [InlineData("A Unload", "F QueryUnload 0, B QueryUnload 0, A QueryUnload 0, F Unload 0, B Unload 0, A Unload 0")]
    [InlineData("F Unload", "F QueryUnload 0, B QueryUnload 0, A QueryUnload 0, F Unload 0, B Unload 5, A Unload 5")]
    public async Task Cancel_goes_from_one_to_the_next_and_keeps_the_form(string cancelAt, string expected)
    {
        var printed = await Run($"{TwoListen}Load F: Buf = \"\": CancelAt = \"{cancelAt}\"\nUnload F: Out\nDebug.Print \"\" & Forms.Count{End}");

        printed.Should().Equal(expected, "1");
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("Load g: Buf = \"\": ")]
    public async Task Another_form_hears_it_too_loaded_or_not(string load)
    {
        var listener = Form("Form2", "Private WithEvents frm As Form\nPublic Sub Hear(ByVal f As Object)\nSet frm = f\nEnd Sub\n" + Handlers("frm", "\"G\"", Events));

        var printed = await Run("Dim g As Form2\nSet F = New Form1: Set g = New Form2: Buf = \"\": " + load + "g.Hear F\nLoad F: Out\nF.Width = 5000: Out\nUnload F: Out\nUnload g", "", listener);

        printed.Should().Equal("F Load, G Load", "F Resize, G Resize", "F QueryUnload 0, G QueryUnload 0, F Unload 0, G Unload 0");
    }

    [AvaloniaFact]
    public async Task A_form_can_listen_to_itself()
    {
        var itself = Form("Form2", "Private WithEvents frm As Form\nPublic Sub Hear(ByVal f As Object)\nSet frm = f\nEnd Sub\n"
            + Handlers("frm", "\"G\"", Events) + "Private Sub Form_Load()\nL \"own Load\"\nEnd Sub\nPrivate Sub Form_Unload(Cancel As Integer)\nL \"own Unload\"\nEnd Sub\n");

        var printed = await Run("Dim g As Form2\nSet g = New Form2: g.Hear g: Load g: Out\nUnload g: Out", "", itself);

        printed.Should().Equal("own Load, G Load", "G QueryUnload 0, own Unload, G Unload 0");
    }

    [AvaloniaTheory]
    [InlineData("Form", "F Load, G Load", "F Resize, G Resize")]
    [InlineData("VB.Form", "F Load, G Load", "F Resize, G Resize")]
    [InlineData("Form1", "F Load", "F Resize")]
    public async Task A_variable_of_the_forms_own_class_hears_only_what_the_form_declares(string type, string load, string resize)
    {
        var listener = Form("Form2", $"Private WithEvents frm As {type}\nPublic Sub Hear(ByVal f As Object)\nSet frm = f\nEnd Sub\nPrivate Sub frm_Ping()\nL \"G Ping\"\nEnd Sub\n"
            + Handlers("frm", "\"G\"", Events));

        var printed = await Run("Dim g As Form2\nSet F = New Form1: Set g = New Form2: g.Hear F: Buf = \"\"\nLoad F: Out\nF.Width = 5000: Out\nF.DoPing: Out\nUnload F: Unload g",
            "Public Event Ping()\nPublic Sub DoPing()\nRaiseEvent Ping\nEnd Sub\n", listener);

        printed[..3].Should().Equal(load, resize, type == "Form1" ? "G Ping" : "");
    }

    [AvaloniaFact]
    public async Task A_form_loaded_again_is_still_heard()
    {
        var printed = await Run("Set F = New Form1: Set a = Listener(\"A\"): Load F: Unload F: Buf = \"\"\nLoad F: Out\nF.Width = 5000: Out" + End);

        printed.Should().Equal("F Load, A Load", "F Resize, A Resize");
    }

    [AvaloniaFact]
    public async Task Only_the_form_it_holds_is_heard()
    {
        var printed = await Run("Dim other As Form1\nSet F = New Form1: Set a = Listener(\"A\"): Set other = New Form1: Buf = \"\"\nLoad other: Out\nLoad F: Out\n"
            + "a.Hear other: F.Width = 5000: Out\nother.Width = 5000: Out\na.Hear Nothing: other.Width = 6000: Out\nUnload other: Set other = Nothing" + End);

        // Reasoned from the rows above, not run on VB6 as a program of its own.
        printed.Should().Equal("F Load", "F Load, A Load", "F Resize", "F Resize, A Resize", "F Resize");
    }

    [AvaloniaFact]
    public async Task A_resizer_attached_in_Form_Load_moves_the_forms_controls_once_for_each_Resize()
    {
        var resizer = Form("Form2", "Public Moved As Integer\nPrivate WithEvents me2 As Form\nPrivate Sub Form_Load()\nSet me2 = Me\nEnd Sub\n"
            + "Private Sub me2_Resize()\nMoved = Moved + 1\nCommand1.Move 0, 0, me2.ScaleWidth, 300\nEnd Sub\n");

        var printed = await Run("Load Form2: Form2.Moved = 0: Form2.Width = 6000\nDebug.Print Form2.Moved & \" \" & (Form2.Command1.Width = Form2.ScaleWidth)\nUnload Form2", "", resizer);

        printed.Should().Equal("1 True");
    }

    [AvaloniaTheory]
    [InlineData("F Resize", "F Resize")]
    [InlineData("B Resize", "F Resize, B Resize")]
    public async Task An_error_in_a_listener_is_reported_as_one_in_the_forms_own_handler_and_ends_the_event(string at, string heard)
    {
        var printed = await Run($"{TwoListen}Load F: Buf = \"\": On1 = \"{at}\": Do1 = \"error\"\nF.Width = 5000: Out{End}");

        printed.Should().HaveCount(2);
        printed[0].Should().StartWith("fault: Run-time error '5'");
        printed[1].Should().Be(heard);
    }

    [AvaloniaFact]
    public async Task A_control_named_Form_is_not_the_form()
    {
        var form = Form("Form2", "Private Sub Form_Click()\nL \"control\"\nEnd Sub\n").Replace("CommandButton Command1", "CommandButton Form");

        var printed = await Run("Dim g As Form2\nSet g = New Form2: Load g: Set a = New Spy: a.Who = \"A\": a.Hear g: Buf = \"\"\ng.Controls(0).Value = True: Out\nUnload g", "", form);

        printed.Should().Equal("control");
    }

    [AvaloniaFact]
    public async Task An_MDI_form_is_heard_through_a_variable_As_MDIForm()
    {
        var mdi = "VERSION 5.00\nBegin VB.MDIForm MDIForm1\n   ClientHeight = 3000\n   ClientWidth = 4500\nEnd\nAttribute VB_Name = \"MDIForm1\"\n"
            + Handlers("MDIForm", "\"M\"", Events);
        var listener = Form("Form2", "Private WithEvents m As MDIForm\nPublic Sub Hear(ByVal f As Object)\nSet m = f\nEnd Sub\n" + Handlers("m", "\"G\"", Events));

        var printed = await Run("Dim g As Form2\nSet g = New Form2: g.Hear MDIForm1: Buf = \"\"\nLoad MDIForm1: Out\nMDIForm1.Width = 7000: Out\nUnload MDIForm1: Out\nUnload g", "", mdi, listener);

        printed.Should().Equal("M Load, G Load", "M Resize, G Resize", "M QueryUnload 0, G QueryUnload 0, M Unload 0, G Unload 0");
    }

    [AvaloniaTheory]
    [InlineData(true, "F MouseDown, A MouseDown, F MouseUp, A MouseUp, F Click, A Click")]
    [InlineData(false, "A MouseDown, A MouseUp, A Click")]
    public async Task A_click_on_the_form_reaches_the_listener_whether_or_not_the_form_handles_it(bool own, string expected)
    {
        VBFormRuntime? form = null;
        using var watch = Avalonia.Controls.Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((window, _) => form = window);
        void Press()
        {
            Dispatcher.UIThread.RunJobs();
            // On the form, and then on the button, which prints what was heard.
            foreach (var point in new[] { new Point(150, 100), new Point(20, 10) })
            {
                form!.MouseDown(point, MouseButton.Left);
                form!.MouseUp(point, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
            }
        }

        const string button = "Private Sub Command1_Click()\nOut\nEnd Sub\n";
        var printed = own
            ? await RunThen(Press, "Set F = New Form1: Set a = Listener(\"A\"): F.Show: Buf = \"\"", button)
            : await RunThen(Press, "Set a = New Spy: a.Who = \"A\": a.Hear Form2: Form2.Show: Buf = \"\"", "", Form("Form2", button));

        printed.Should().Equal(expected);
    }
}
