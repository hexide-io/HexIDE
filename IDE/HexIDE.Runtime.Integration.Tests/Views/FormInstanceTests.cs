using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A running form is an instance of its module, with a real <c>Me</c> (#822). Every expectation here was measured on
/// vb6.exe, native and p-code agreeing: the oracle's <i>A form as an object: its names, its lifecycle and its predeclared
/// instance</i>, and for the WithEvents rows <i>A form-based game's runtime surface</i>. Run from
/// <see cref="VBLoader.RunForm"/>, where F5 starts.
/// </summary>
/// <remarks>
/// The names rows are pinned both ways: through <c>Me</c>, and bare, which is implicit <c>Me</c> (#995).
/// </remarks>
public class FormInstanceTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string FormHeader =
        "VERSION 5.00\r\n"
      + "Begin VB.Form Form1 \r\n"
      + "   Caption         =   \"Form1\"\r\n"
      + "   ClientHeight    =   3000\r\n"
      + "   ClientWidth     =   4000\r\n"
      + "   Begin VB.Timer Timer1\r\n"
      + "      Left = 3000\r\n"
      + "   End\r\n"
      + "   Begin VB.TextBox Text1 \r\n"
      + "      Height          =   495\r\n"
      + "      Left            =   120\r\n"
      + "      TabIndex        =   0\r\n"
      + "      Text            =   \"t1\"\r\n"
      + "      Top             =   120\r\n"
      + "      Width           =   1215\r\n"
      + "   End\r\n"
      + "End\r\n"
      + "Attribute VB_Name = \"Form1\"\r\n";

    private sealed record Run(List<string> Printed, List<Exception> Errors)
    {
        /// <summary>Whether the window was showing once the start had run.</summary>
        public bool Shown { get; set; }
    }

    /// <summary>Run Form1 with <paramref name="formCode"/>, and the named modules, as F5 does, then close it.</summary>
    private static Run RunForm(string formCode, params (string Name, ModuleKind Kind, string Code)[] modules) =>
        RunFormIn(new ProjectDefinition(VBProjectType.EXE, "P"), formCode, modules);

    /// <summary>The same, in a project the test has set up: another form, or a reference.</summary>
    private static Run RunFormIn(ProjectDefinition project, string formCode, params (string Name, ModuleKind Kind, string Code)[] modules)
    {
        var form = new FormDeserializer().Deserialize(project, (FormHeader + formCode).ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        foreach (var (name, kind, code) in modules)
        {
            var module = new ModuleDefinition(project, name, kind);
            module.UpdateCode(code.ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }

        var run = new Run([], []);
        void OnFaulted(VBWindowContext _, Exception e) => run.Errors.Add(e);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => run.Errors.Add(e);
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => run.Errors.Add(e);
        VBDebugConsole.Output += run.Printed.Add;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        try
        {
            VBLoader.RunForm(form, CancellationToken.None, out var window);
            Dispatcher.UIThread.RunJobs();
            run.Shown = window.IsVisible;
            window.Close();
        }
        finally
        {
            VBDebugConsole.Output -= run.Printed.Add;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        }
        return run;
    }

    private static Run RunFormLoad(string body, params (string Name, ModuleKind Kind, string Code)[] modules) =>
        RunForm($"Private Sub Form_Load()\n{body}\nEnd Sub\n", modules);

    // An index goes to what the form's member holds (#8369). VB6's answers, native code and p-code, SP6, 2026-12-24.
    [AvaloniaTheory]
    [InlineData("r = Form1.V(1)", "r", "0 20")]
    [InlineData("r = Form1.V(2)(1)", "r", "0 2")]
    [InlineData("r = Form1.C(1)", "r", "0 one")]
    [InlineData("r = Form1.O(1)", "r", "0 x1")]
    [InlineData("r = Form1.B(1)", "r", "0 x1")]
    [InlineData("r = Form1.GV(1)", "r", "0 20")]
    [InlineData("r = Form1.FV(1)", "r", "0 20")]
    [InlineData("r = Form1.LV(1)", "r", "0 20")]
    [InlineData("Form1.V(1) = 5", "Form1.V(1) & \"|\" & TypeName(b(1))", "0 20|String")]
    [InlineData("Set Form1.V(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|String")]
    [InlineData("Form1.O(1) = 5", "Form1.V(1) & \"|\" & TypeName(b(1))", "0 20|Integer")]
    [InlineData("Set Form1.O(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|Bag")]
    [InlineData("Set Form1.B(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|Bag")]
    [InlineData("Set Form1.C(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "424 Integer|String")]
    [InlineData("Form1.GV(1) = 5", "Form1.V(1) & \"|\" & TypeName(b(1))", "0 20|String")]
    [InlineData("Set Form1.GV(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|String")]
    [InlineData("Form1.LV(1) = 5", "Form1.V(1) & \"|\" & TypeName(b(1))", "0 20|String")]
    [InlineData("Set Form1.LV(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|String")]
    [InlineData("r = f1.V(1)", "r", "0 20")]
    [InlineData("r = f1.V(2)(1)", "r", "0 2")]
    [InlineData("r = f1.C(1)", "r", "0 one")]
    [InlineData("r = f1.O(1)", "r", "0 x1")]
    [InlineData("r = f1.B(1)", "r", "0 x1")]
    [InlineData("r = f1.GV(1)", "r", "0 20")]
    [InlineData("r = f1.FV(1)", "r", "0 20")]
    [InlineData("r = f1.LV(1)", "r", "0 20")]
    [InlineData("f1.V(1) = 5", "Form1.V(1) & \"|\" & TypeName(b(1))", "0 20|String")]
    [InlineData("Set f1.V(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|String")]
    [InlineData("f1.O(1) = 5", "Form1.V(1) & \"|\" & TypeName(b(1))", "0 20|Integer")]
    [InlineData("Set f1.O(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|Bag")]
    [InlineData("Set f1.B(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|Bag")]
    [InlineData("Set f1.C(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "424 Integer|String")]
    [InlineData("f1.GV(1) = 5", "Form1.V(1) & \"|\" & TypeName(b(1))", "0 20|String")]
    [InlineData("Set f1.GV(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|String")]
    [InlineData("f1.LV(1) = 5", "Form1.V(1) & \"|\" & TypeName(b(1))", "0 20|String")]
    [InlineData("Set f1.LV(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|String")]
    [InlineData("Set ff.V(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "451 Integer|String")]
    [InlineData("Set ff.O(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|Bag")]
    [InlineData("Set ff.B(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|Bag")]
    [InlineData("Set ff.C(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "438 Integer|String")]
    [InlineData("Set ff.GV(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "450 Integer|String")]
    [InlineData("Set ff.LV(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "450 Integer|String")]
    [InlineData("Set fo.V(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "451 Integer|String")]
    [InlineData("Set fo.O(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|Bag")]
    [InlineData("Set fo.B(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "0 Integer|Bag")]
    [InlineData("Set fo.C(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "438 Integer|String")]
    [InlineData("Set fo.GV(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "450 Integer|String")]
    [InlineData("Set fo.LV(1) = x", "TypeName(Form1.V(1)) & \"|\" & TypeName(b(1))", "450 Integer|String")]
    public void An_index_goes_to_what_a_forms_member_holds(string statement, string shown, string expected)
    {
        const string bag = """
            Private d(0 To 5) As Variant
            Public Property Get Item(x As Variant) As Variant
            Attribute Item.VB_UserMemId = 0
            If IsObject(d(x)) Then Set Item = d(x) Else Item = d(x)
            End Property
            Public Property Let Item(x As Variant, ByVal v As Variant)
            d(x) = v
            End Property
            Public Property Set Item(x As Variant, ByVal v As Variant)
            Set d(x) = v
            End Property
            """;
        var run = RunForm($$"""
            Public V As Variant
            Public O As Object
            Public C As Collection
            Public B As Bag
            Public S As String
            Public Property Get GV() As Variant
            GV = V
            End Property
            Public Property Get GN() As Long
            GN = 7
            End Property
            Public Property Get GS() As String
            GS = "gs"
            End Property
            Public Function FV() As Variant
            FV = V
            End Function
            Public Function FN() As Long
            FN = 7
            End Function
            Public Function F1(ByVal a As Long) As Variant
            F1 = V
            End Function
            Public Property Get LV() As Variant
            LV = V
            End Property
            Public Property Let LV(ByVal x As Variant)
            V = x
            End Property
            Private Sub Form_Load()
            Dim f1 As Form1, ff As Form, fo As Object, h As Bag, x As Bag, r As Variant, er As Long
            Set h = New Bag: h(1) = "x1": Set x = New Bag: Set C = New Collection: C.Add "one": Set B = h: Set O = h: V = Array(10, 20, Array(1, 2))
            Set f1 = Me: Set ff = Me: Set fo = Me: r = "-"
            On Error Resume Next
            {{statement.ReplaceLineEndings("\n")}}
            er = Err.Number: Err.Clear
            Debug.Print er & " " & {{shown.Replace("b(1)", "h(1)")}}
            End Sub
            """, ("Bag", ModuleKind.ClassModule, bag));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected);
    }

    // VB6 SP6 native/p-code measurements: https://github.com/hexide-io/HexIDE/issues/4864
    [AvaloniaTheory]
    [InlineData("Control", "", "Set c = Text1", 0, "c Is Text1")]
    [InlineData("Control", "Set c = Text1", "Set c = Me", 13, "c Is Text1")]
    [InlineData("Control", "Set c = Text1", "Set c = New Class1", 13, "c Is Text1")]
    [InlineData("Control", "Set c = Text1", "Set c = New Collection", 13, "c Is Text1")]
    [InlineData("Control", "Set c = Text1", "Set c = Text1.Font", 13, "c Is Text1")]
    [InlineData("Control", "Set c = Text1", "Set c = Controls", 13, "c Is Text1")]
    [InlineData("Control", "Set c = Text1", "Set c = Form2", 13, "c Is Text1")]
    [InlineData("Control", "Set c = Text1: Set o = Me", "Set c = o", 13, "c Is Text1")]
    [InlineData("Control", "Set c = Text1: Set v = Me", "Set c = v", 13, "c Is Text1")]
    [InlineData("Control", "Set c = Text1: Set v = New Class1", "Set c = v", 13, "c Is Text1")]
    [InlineData("Control", "Set o = Timer1", "Set c = o", 0, "TypeName(c) = \"Timer\"")]
    [InlineData("Control", "Set c = Text1", "Set c = Nothing", 0, "c Is Nothing")]
    [InlineData("Control", "", "Set c = Me", 13, "c Is Nothing")]
    [InlineData("VB.Control", "", "Set c = Text1", 0, "c Is Text1")]
    [InlineData("VB.Control", "Set o = Timer1", "Set c = o", 0, "TypeName(c) = \"Timer\"")]
    [InlineData("VB.Control", "Set c = Text1", "Set c = Me", 13, "c Is Text1")]
    [InlineData("VB.Control", "Set c = Text1", "Set c = New Class1", 13, "c Is Text1")]
    [InlineData("VB.Control", "Set c = Text1", "Set c = New Collection", 13, "c Is Text1")]
    [InlineData("VB.Control", "Set c = Text1: Set o = Me", "Set c = o", 13, "c Is Text1")]
    public void Control_scalar_store_checks_the_actual_object(string declaration, string setup, string statement,
        int error, string retained)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project,
            (FormHeader.Replace("Form1", "Form2") + "Private Sub Form_Load()\nDebug.Print \"unexpected load\"\nEnd Sub")
            .ReplaceLineEndings("\r\n"), new NullSink())!);
        var run = RunFormIn(project, $"""
            Private Sub Form_Load()
                Dim c As {declaration}, o As Object, v As Variant
                {setup}
                On Error Resume Next
                Err.Clear
                {statement}
                Debug.Print CStr(Err.Number)
                Debug.Print {retained}
            End Sub
            """, ("Class1", ModuleKind.ClassModule, ""));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(error.ToString(System.Globalization.CultureInfo.InvariantCulture), "True");
    }

    [AvaloniaTheory]
    [InlineData("", "Set c = Form1", 13, "c Is Nothing")]
    [InlineData("", "Set c = Form1.Text1", 0, "c Is Form1.Text1")]
    [InlineData("Set c = Form1.Text1", "Set c = Form1", 13, "c Is Form1.Text1")]
    public void Control_scalar_store_in_a_standard_module(string setup, string statement, int error, string retained)
    {
        var run = RunFormLoad("Probe", ("Module1", ModuleKind.StandardModule, $"""
            Public Sub Probe()
                Dim c As Control
                {setup}
                On Error Resume Next
                Err.Clear
                {statement}
                Debug.Print CStr(Err.Number)
                Debug.Print {retained}
            End Sub
            """));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(error.ToString(System.Globalization.CultureInfo.InvariantCulture), "True");
    }

    // vb6.exe SP6 native/p-code: hexide-io/HexIDE#4925, cases 6–7.
    [AvaloniaTheory]
    [InlineData("TextBox")]
    [InlineData("Control")]
    public void Type_array_field_accepts_a_control_and_record_copy_shares_it(string type)
    {
        var run = RunFormLoad("Probe", ("Module1", ModuleKind.StandardModule, $"""
            Private Type T
                a(1) As {type}
            End Type
            Public Sub Probe()
                Dim u As T, w As T
                Set u.a(0) = Form1.Text1
                u.a(0).Text = "x"
                Debug.Print Form1.Text1.Text
                Debug.Print TypeName(u.a(0))
                w = u
                Debug.Print w.a(0) Is u.a(0)
            End Sub
            """));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("x", "TextBox", "True");
    }

    [AvaloniaTheory]
    [InlineData("TextBox")]
    [InlineData("Control")]
    public void Type_array_field_rejects_a_form(string type)
    {
        var run = RunFormLoad("Probe", ("Module1", ModuleKind.StandardModule, $"""
            Private Type T
                a(1) As {type}
            End Type
            Public Sub Probe()
                Dim u As T
                On Error Resume Next
                Set u.a(0) = Form1
                Debug.Print CStr(Err.Number)
            End Sub
            """));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("13");
    }

    [AvaloniaFact]
    public void Indexed_Let_on_an_Object_field_holding_a_TextBox_raises_344()
    {
        var run = RunFormLoad("Probe", ("Module1", ModuleKind.StandardModule, """
            Private Type T
                o As Object
            End Type
            Public Sub Probe()
                Dim u As T
                Set u.o = Form1.Text1
                On Error Resume Next
                u.o(1) = 9
                Debug.Print CStr(Err.Number)
                Debug.Print Err.Description
                Debug.Print Form1.Text1.Text
            End Sub
            """));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("344", "Must specify index for object array", "t1");
    }

    // A form's module-level variable, a standard module's Public variable and a class's Public field declared As Control
    // check the same way. VB6 SP6 native/p-code: https://github.com/hexide-io/HexIDE/issues/4864 (oracle PR #4866).
    [AvaloniaTheory]
    [InlineData("mc")]
    [InlineData("gc")]
    [InlineData("k.c")]
    public void Control_store_beyond_a_local_checks_the_actual_object(string target)
    {
        var run = RunForm($"""
            Private mc As Control

            Private Sub Form_Load()
                Dim k As Class1
                Set k = New Class1
                Set {target} = Text1
                On Error Resume Next
                Err.Clear
                Set {target} = Me
                Debug.Print CStr(Err.Number)
                Debug.Print {target} Is Text1
            End Sub
            """, ("Class1", ModuleKind.ClassModule, "Public c As Control\n"),
            ("Module2", ModuleKind.StandardModule, "Public gc As Control\n"));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("13", "True");
    }

    // VB6 SP6 native/p-code: https://github.com/hexide-io/HexIDE/issues/4878 (oracle PR #4866).
    // A first-element 13 enters the body and continues; a later 13 ends with the variable Nothing.
    [AvaloniaTheory]
    [InlineData("col.Add Text1: col.Add Me: col.Add Timer1", "col", "body 0 TextBox|13 Nothing")]
    [InlineData("col.Add Me: col.Add Text1", "col", "body 13 Nothing|body 0 TextBox|0 Nothing")]
    [InlineData("", "Forms", "body 13 Nothing|0 Nothing")]
    public void For_Each_into_a_Control_variable_checks_each_element(string fill, string source, string expected)
    {
        var run = RunFormLoad($"""
            Dim c As Control, col As New Collection
            {fill}
            On Error Resume Next
            Err.Clear
            For Each c In {source}
                Debug.Print "body " & Err.Number & " " & TypeName(c)
                Err.Clear
            Next
            Debug.Print CStr(Err.Number) & " " & TypeName(c)
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected.Split('|'));
    }

    // All three elements and the post-loop read were measured in #4878, native and p-code.
    [AvaloniaFact]
    public void Later_element_type_mismatch_clears_the_object_loop_variable()
    {
        var run = RunFormLoad("""
            Dim t As Class1, col As New Collection
            col.Add New Class1: col.Add New Class2: col.Add New Class1
            On Error Resume Next
            For Each t In col
                Debug.Print "body " & Err.Number & " " & TypeName(t)
                Err.Clear
            Next
            Debug.Print CStr(Err.Number) & " " & TypeName(t)
            """, ("Class1", ModuleKind.ClassModule, ""), ("Class2", ModuleKind.ClassModule, ""));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("body 0 Class1", "13 Nothing");
    }

    // Every row, in order: https://github.com/hexide-io/HexIDE/issues/4640 (VB6 SP6, native and p-code).
    [AvaloniaFact]
    public void As_New_forms_keep_identity_across_Unload_and_recreate_after_Nothing_in_local_and_module_slots()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project,
            (FormHeader.Replace("Form1", "Form2") + """
            Private number As Integer
            Private Sub Form_Initialize()
                nextId = nextId + 1
                number = nextId
                Debug.Print "initialize " & number
            End Sub
            Private Sub Form_Load()
                Debug.Print "load " & number
            End Sub
            Private Sub Form_Unload(Cancel As Integer)
                Debug.Print "unload " & number
            End Sub
            Private Sub Form_Terminate()
                Debug.Print "terminate " & number
            End Sub
            Public Function Id() As Integer
                Id = number
            End Function
            """).ReplaceLineEndings("\r\n"), new NullSink())!);
        var run = RunFormIn(project, """
            Private Sub Form_Load()
                Probe
                Debug.Print "returned " & Forms.Count
                Unload gg
                Set gg = Nothing
                Debug.Print "released " & Forms.Count
            End Sub
            Private Sub Probe()
                Dim g As New Form2
                Debug.Print "declared " & Forms.Count
                Debug.Print g Is Nothing
                Debug.Print "nothing " & Forms.Count
                Debug.Print TypeName(g)
                Debug.Print "type " & Forms.Count
                Debug.Print "id " & g.Id
                Debug.Print "member " & Forms.Count
                g.Caption = "g"
                Debug.Print "caption " & Forms.Count
                Unload g
                Debug.Print g Is Nothing
                Debug.Print "unloaded " & Forms.Count
                Debug.Print "id " & g.Id
                Debug.Print "member " & Forms.Count
                g.Caption = "g again"
                Debug.Print "reloaded " & Forms.Count
                Unload g
                Set g = Nothing
                Debug.Print "cleared " & Forms.Count
                Debug.Print g Is Nothing
                Debug.Print "recreated " & Forms.Count
                Debug.Print "id " & g.Id
                Debug.Print "member " & Forms.Count
                Debug.Print "global " & gg.Id
                Debug.Print "global member " & Forms.Count
                gg.Show
                Debug.Print "shown " & Forms.Count
                Debug.Print gg Is Form2
                Debug.Print "default " & Forms.Count
            End Sub
            """, ("Module1", ModuleKind.StandardModule, "Public nextId As Integer\nPublic gg As New Form2"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(
            "declared 1", "initialize 1", "False", "nothing 1", "Form2", "type 1", "id 1", "member 1",
            "load 1", "caption 2", "unload 1", "False", "unloaded 1", "id 1", "member 1",
            "load 1", "reloaded 2", "unload 1", "terminate 1", "cleared 1",
            "initialize 2", "False", "recreated 1", "id 2", "member 1",
            "initialize 3", "global 3", "global member 1", "load 3", "shown 2",
            "initialize 4", "False", "default 2", "terminate 2", "returned 2",
            "unload 3", "terminate 3", "released 1");
    }

    // A control named like VB6's statement is in its way on its own form alone (measured, #8845).
    [AvaloniaFact]
    public void Another_forms_control_named_Unload_is_not_in_the_way()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project, ("VERSION 5.00\nBegin VB.Form Form2\nClientHeight = 900\nClientWidth = 900\n"
            + UserControlKeyTests.Block("VB.CommandButton", "Unload", 0) + UserControlKeyTests.Block("VB.CommandButton", "Load", 1)
            + "End\nAttribute VB_Name = \"Form2\"\n").ReplaceLineEndings("\r\n"), new NullSink())!);

        var run = RunFormIn(project, """
            Private Sub Form_Load()
                Load Form2
                Debug.Print Forms.Count
                Unload Form2
                Debug.Print Forms.Count
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(" 2 ", " 1 ");
    }

    // A form of the name is in its way for every module of the project (measured, #8845).
    [AvaloniaTheory]
    [InlineData("Kill", "Kill \"zz.zz\"")]
    [InlineData("Unload", "Unload Me")]
    [InlineData("Load", "Call Load(Me)")]
    public void A_form_named_like_the_statement_is_refused(string name, string line)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project, ($"VERSION 5.00\nBegin VB.Form {name}\nClientHeight = 900\nClientWidth = 900\nEnd\nAttribute VB_Name = \"{name}\"\n")
            .ReplaceLineEndings("\r\n"), new NullSink())!);

        var run = RunFormIn(project, $"Private Sub Form_Load()\nOn Error Resume Next\n{line}\nDebug.Print \"went on\"\nEnd Sub\n");

        run.Printed.Should().BeEmpty();
        run.Errors.Should().ContainSingle().Which.Message.Should().Contain("Invalid use of property");
    }

    private static Run RunFormWithAsNewFormArray(string formCode, string otherFormCode = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project,
            (FormHeader.Replace("Form1", "Form2") + otherFormCode).ReplaceLineEndings("\r\n"), new NullSink())!);
        return RunFormIn(project, formCode,
            ("Module1", ModuleKind.StandardModule, "Public Others(3) As New Form2"));
    }

    // Measured on VB6 6.00.9782: https://github.com/hexide-io/HexIDE/issues/6403
    [AvaloniaFact]
    public void Load_accepts_an_element_of_an_As_New_form_array()
    {
        var run = RunFormWithAsNewFormArray("""
            Private Sub Form_Load()
                Load Others(1)
                Others(1).Caption = "second"
                Debug.Print Others(1).Caption
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("second");
    }

    // #6403 uses the form-instance Load measured in #822.
    [AvaloniaFact]
    public void Load_runs_the_form_array_elements_Form_Load_once()
    {
        var run = RunFormWithAsNewFormArray("""
            Private Sub Form_Load()
                Load Others(1)
                Debug.Print "returned"
            End Sub
            """, """
            Private Sub Form_Load()
                Debug.Print "loaded"
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("loaded", "returned");
    }

    // Load makes the element, so evaluating Form2.Box1(1) first, as #6403's indexed path does, would raise 340 instead.
    [AvaloniaFact]
    public void Load_reaches_another_forms_control_array_element()
    {
        const string form2 = """
            VERSION 5.00
            Begin VB.Form Form2
               Caption = "Form2"
               ClientHeight = 3000
               ClientWidth = 4000
               Begin VB.TextBox Box1
                  Height = 495
                  Index = 0
                  Left = 120
                  Top = 120
                  Width = 1215
               End
            End
            Attribute VB_Name = "Form2"

            """;
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project, form2.ReplaceLineEndings("\r\n"), new NullSink())!);
        var run = RunFormIn(project, """
            Private Sub Form_Load()
                On Error Resume Next
                Load Form2.Box1(1)
                Debug.Print Err.Number & " " & Form2.Box1.Count
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0 2");
    }

    [AvaloniaFact]
    public void Load_keeps_the_existing_refusal_for_a_non_form_array()
    {
        var run = RunFormLoad("Load Others(1)", ("Module1", ModuleKind.StandardModule, "Public Others(3) As Integer"));

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be("Load is only supported for control arrays; 'Others' is not one");
    }

    // Measured on VB6 SP6, native and p-code agreeing (#4640's PR): a module's `Public g As New Form2` holds the new
    // instance while its Form_Initialize runs, so `g Is Me` there is True and no second instance is made. The same holds
    // after `Set g = Nothing`, for the next instance. A class's slot does the same (#4605).
    [AvaloniaFact]
    public void An_As_New_form_is_in_its_variable_while_its_Form_Initialize_runs()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project,
            (FormHeader.Replace("Form1", "Form2") + """
            Private number As Integer
            Private Sub Form_Initialize()
                nextId = nextId + 1
                number = nextId
                If nextId > 3 Then Exit Sub
                Debug.Print "initialize " & number & " " & (g Is Me) & " " & nextId
            End Sub
            Private Sub Form_Terminate()
                Debug.Print "terminate " & number
            End Sub
            Public Function Id() As Integer
                Id = number
            End Function
            """).ReplaceLineEndings("\r\n"), new NullSink())!);
        var run = RunFormIn(project, """
            Private Sub Form_Load()
                Debug.Print "id " & g.Id
                Debug.Print "made " & nextId
                Set g = Nothing
                Debug.Print TypeName(g)
                Debug.Print "made " & nextId
            End Sub
            """, ("Module1", ModuleKind.StandardModule, "Public nextId As Integer\nPublic g As New Form2"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(
            "initialize 1 True 1", "id 1", "made 1", "terminate 1",
            "initialize 2 True 2", "Form2", "made 2");
    }

    // Forms.Add, VB6 SP6 native and p-code: https://github.com/hexide-io/HexIDE/issues/9120.
    public static TheoryData<bool, string> FormsAddCallers =>
        new() { { false, "Forms" }, { true, "Forms" }, { false, "fs" }, { true, "fs" } };

    private static Run RunFormsAdd(bool fromModule, string body, string load = "Debug.Print \"load\"")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var form2 = FormHeader.Replace("Form1", "Form2") + $"""
            Public Hits As Integer
            Private Sub Form_Load()
                {load}
            End Sub
            Private Sub Form_Unload(Cancel As Integer)
                Debug.Print "unload"
            End Sub
            """;
        project.AddForm(new FormDeserializer().Deserialize(project, form2.ReplaceLineEndings("\r\n"), new NullSink())!);
        // Adding the startup form runs its Load again, on a second instance.
        const string start = "Private Sub Form_Load()\nIf Forms.Count = 1 Then Probe\nEnd Sub\n";
        var probe = $"Public Sub Probe()\nDim fs As Object\nSet fs = Forms\n{body}\nEnd Sub\n";
        return RunFormIn(project, fromModule ? start : start + probe,
            ("Module1", ModuleKind.StandardModule, fromModule ? probe : ""),
            ("Class1", ModuleKind.ClassModule, ""));
    }

    [AvaloniaTheory]
    [MemberData(nameof(FormsAddCallers))]
    public void Forms_Add_loads_each_instance_hidden_at_the_end_of_Forms(bool fromModule, string receiver)
    {
        var run = RunFormsAdd(fromModule, $"""
            Dim f As Form, g As Form, item As Form
            Set f = {receiver}.Add("Form2")
            Debug.Print Forms.Count & "|" & f.Visible & "|" & (f Is Form2)
            Load f
            Set g = {receiver}.Add("Form2")
            Debug.Print Forms.Count & "|" & (g Is f)
            For Each item In Forms
                Debug.Print TypeName(item) & "|" & (item Is g)
            Next
            Unload g
            f.Show
            Debug.Print CStr(f.Visible)
            Unload f
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("load", "2|False|False", "load", "3|False",
            "Form1|False", "Form2|False", "Form2|True", "unload", "True", "unload");
    }

    [AvaloniaTheory]
    [MemberData(nameof(FormsAddCallers))]
    public void Forms_Add_returns_a_typed_instance_with_its_own_fields(bool fromModule, string receiver)
    {
        var run = RunFormsAdd(fromModule, $"""
            Dim o As Form2
            Set o = {receiver}.Add("Form2")
            o.Hits = 3
            Debug.Print o.Hits & "|" & Form2.Hits
            Load o
            Debug.Print "loaded " & Forms.Count
            Unload o
            Debug.Print "left " & Forms.Count
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("load", "3|0", "loaded 2", "unload", "left 1");
    }

    public static IEnumerable<object[]> FormsAddExpressions()
    {
        foreach (var fromModule in new[] { false, true })
        foreach (var receiver in new[] { "Forms", "fs" })
        {
            yield return [fromModule, $"{receiver}.Add \"Form2\"", "load|held 2|unload"];
            yield return [fromModule, $"With {receiver}.Add(\"Form2\")\nDebug.Print .Visible\nEnd With", "load|False|held 2|unload"];
            yield return [fromModule, $"Debug.Print TypeName({receiver}.Add(\"Form2\"))", "load|Form2|held 2|unload"];
            yield return [fromModule, $"Debug.Print TypeName({receiver}.Add(\"FORM2\"))", "load|Form2|held 2|unload"];
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(FormsAddExpressions))]
    public void Forms_Add_keeps_the_form_loaded_without_Set(bool fromModule, string statement, string expected)
    {
        var run = RunFormsAdd(fromModule, $"{statement}\nDebug.Print \"held \" & Forms.Count\nUnload Forms(1)");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected.Split('|'));
    }

    [AvaloniaTheory]
    [MemberData(nameof(FormsAddCallers))]
    public void Forms_Add_can_make_another_instance_of_the_startup_form(bool fromModule, string receiver)
    {
        var run = RunFormsAdd(fromModule, $"""
            Dim f As Form
            Set f = {receiver}.Add("Form1")
            Debug.Print TypeName(f) & "|" & (f Is Form1) & "|" & Forms.Count
            Unload f
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Form1|False|2");
    }

    [AvaloniaTheory]
    [MemberData(nameof(FormsAddCallers))]
    public void Forms_Add_needs_a_form_name_and_Remove_is_still_438(bool fromModule, string receiver)
    {
        var run = RunFormsAdd(fromModule, $"""
            Dim f As Form
            On Error Resume Next
            Err.Clear: Set f = {receiver}.Add("Nope"): Debug.Print CStr(Err.Number)
            Err.Clear: Set f = {receiver}.Add(""): Debug.Print CStr(Err.Number)
            Err.Clear: Set f = {receiver}.Add(5): Debug.Print CStr(Err.Number)
            Err.Clear: Set f = {receiver}.Add("Class1"): Debug.Print CStr(Err.Number)
            Err.Clear: Set f = {receiver}.Add("Project1.Form2"): Debug.Print CStr(Err.Number)
            Err.Clear: {receiver}.Remove 0: Debug.Print CStr(Err.Number)
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("424", "424", "424", "424", "424", "438");
    }

    // Like Load in several-forms-load-show-hide-modal-and-when-the-run-ends.md, section 8 (#9120).
    [AvaloniaTheory]
    [MemberData(nameof(FormsAddCallers))]
    public void Forms_Add_reports_a_Load_error_at_the_event(bool fromModule, string receiver)
    {
        var run = RunFormsAdd(fromModule, $"""
            On Error GoTo caught
            {receiver}.Add "Form2"
            Unload Forms(1)
            Exit Sub
            caught:
            Debug.Print "caught"
            """, "Dim d As Integer\nDebug.Print 1 / d");

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBRunTimeException>().Which.Error.ErrNo.Should().Be(11);
        run.Printed.Should().Equal("unload");
    }

    [AvaloniaTheory]
    [InlineData(false, "Forms.Add")]
    [InlineData(true, "fs.Add")]
    [InlineData(false, "fs.Add \"Form2\", 1")]
    [InlineData(true, "Forms.Add \"Form2\", 1")]
    [InlineData(true, "Set f = Forms.Add(\"Form2\", 1)")]
    public void Forms_Add_takes_one_argument(bool fromModule, string statement)
    {
        var run = RunFormsAdd(fromModule, $"Dim f As Form\nOn Error Resume Next\n{statement}\nDebug.Print Err.Number & \"|\" & Forms.Count");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("450|1");
    }

    // VB6 SP6, native and p-code, 2026-12-28 (#9120).
    [AvaloniaTheory]
    [InlineData("Null", "13|1")]
    [InlineData("v", "424|1")]
    [InlineData("True", "424|1")]
    [InlineData("CVErr(5)", "13|1")]
    [InlineData("Array(1, 2)", "13|1")]
    [InlineData("n", "13|1")]
    [InlineData("New Collection", "13|1")]
    [InlineData("Forms(0)", "13|1")]
    [InlineData("\" Form2\"", "424|1")]
    [InlineData("\"Form2 \"", "424|1")]
    [InlineData("\"[Form2]\"", "424|1")]
    [InlineData("\"Form2\" & Chr$(0)", "0|2")]
    public void What_Forms_Add_takes_as_a_name(string value, string expected)
    {
        foreach (var fromModule in new[] { false, true })
            foreach (var receiver in new[] { "Forms", "fs" })
            {
                var run = RunFormsAdd(fromModule, $"Dim v As Variant, n As Object\nOn Error Resume Next\n{receiver}.Add {value}\nDebug.Print Err.Number & \"|\" & Forms.Count",
                    load: "");
                run.Errors.Should().BeEmpty();
                run.Printed.Should().Equal(expected);
            }
    }

    // What it gives is late-bound, as Forms(0) is, and a variable of another form's type is 13 with the form loaded.
    [AvaloniaFact]
    public void What_Forms_Add_gives()
    {
        var run = RunFormsAdd(true, """
            Dim f As Class1
            On Error Resume Next
            Forms.Add("Form2").Nope
            Debug.Print Err.Number & "|" & Forms.Count
            Err.Clear
            Set f = Forms.Add("Form2")
            Debug.Print Err.Number & "|" & Forms.Count
            """, load: "");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("438|2", "13|3");
    }

    // Measured VB6 SP6, native and p-code: #4598, oracle PR #4613.
    private static ProjectDefinition NewFormProject(string declarations = "", string members = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var code = declarations + "\n" + """
            Private Sub Form_Initialize()
                Debug.Print "initialize"
            End Sub
            Private Sub Form_Load()
                Debug.Print "load"
            End Sub
            Private Sub Form_Terminate()
                Debug.Print "terminate"
            End Sub
            Public Function Id() As String
                Id = "Form2"
            End Function

            """ + members;
        project.AddForm(new FormDeserializer().Deserialize(project,
            (FormHeader.Replace("Form1", "Form2") + code).ReplaceLineEndings("\r\n"), new NullSink())!);
        return project;
    }

    [AvaloniaFact]
    public void New_forms_from_module_locals_globals_results_and_ByVal_arguments_have_class_lifetimes()
    {
        var run = RunFormIn(NewFormProject(), """
            Private Sub Form_Load()
                ModLocal
                Set gf = New Form2
                Debug.Print TypeName(gf)
                Debug.Print gf Is Form2
                Dim x As Form2
                Set x = Make()
                Debug.Print Forms.Count
                Take New Form2
                Set x = New Form2
                Debug.Print "replaced"
            End Sub
            """, ("Module1", ModuleKind.StandardModule, """
            Public gf As Form2
            Public Sub ModLocal()
                Dim f As Form2
                Set f = New Form2
                Debug.Print TypeName(f)
                Debug.Print f.Id
            End Sub
            Public Function Make() As Form2
                Set Make = New Form2
            End Function
            Public Sub Take(ByVal w As Form2)
                Debug.Print TypeName(w)
            End Sub
            """));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("initialize", "Form2", "Form2", "terminate", "initialize", "Form2",
            "initialize", "False", "initialize", " 1 ", "initialize", "Form2", "terminate",
            "initialize", "terminate", "replaced", "terminate");
    }

    [AvaloniaFact]
    public void A_class_initializer_can_make_a_form_and_its_field_releases_after_Class_Terminate()
    {
        var run = RunFormIn(NewFormProject(), """
            Private Sub Form_Load()
                Dim c As Class1
                Set c = New Class1
                Set c = Nothing
                Debug.Print "after"
            End Sub
            """, ("Class1", ModuleKind.ClassModule, """
            Private SUT As Form2
            Private Sub Class_Initialize()
                Set SUT = New Form2
            End Sub
            Private Sub Class_Terminate()
                Debug.Print "class terminate"
            End Sub
            """));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("initialize", "class terminate", "terminate", "after");
    }

    [AvaloniaFact]
    public void A_New_form_conforms_to_its_form_base_and_implemented_interface_without_loading()
    {
        var run = RunFormIn(NewFormProject("Implements IThing", """
            Private Sub IThing_Hello()
                Debug.Print "hello"
            End Sub
            """), """
            Private Sub Form_Load()
                Dim f As Form2
                Dim x As Form
                Dim t As IThing
                Set f = New Form2
                Debug.Print TypeOf f Is Form2
                Debug.Print TypeOf f Is Form
                Debug.Print TypeOf f Is IThing
                Set x = f
                Set t = New Form2
                t.Hello
                Debug.Print Forms.Count
            End Sub
            """, ("IThing", ModuleKind.ClassModule, "Public Sub Hello()\nEnd Sub\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("initialize", "True", "True", "True", "initialize", "hello", " 1 ", "terminate", "terminate");
    }

    // VB6 SP6, native and p-code (2026-12-26, #7865): "Every shape of a member, through an interface in an Object" in implements-and-interface-typed-variables.md.
    [AvaloniaFact]
    public void A_form_kept_as_an_interface_is_itself_again_As_Form()
    {
        var run = RunFormIn(NewFormProject("Implements IThing", """
            Public Property Get V() As Long
                V = 22
            End Property
            Private Property Get IThing_V() As Long
                IThing_V = 11
            End Property
            """), """
            Private Sub Form_Load()
                Dim x As IThing, f As Form, o As Object
                Set x = New Form2
                Set o = x
                Debug.Print CStr(o.V)
                On Error Resume Next
                Debug.Print o.Caption
                Debug.Print CStr(Err.Number)
                Err.Clear
                Set f = x: Set o = f
                f.Caption = "a form"
                Debug.Print CStr(o.V) & " " & o.Caption & " " & Err.Number
            End Sub
            """, ("IThing", ModuleKind.ClassModule, "Public Property Get V() As Long\nEnd Property\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("initialize", "11", "438", "load", "22 a form 0");
    }

    // VB6 SP6, native and p-code (2026-12-26, #7865): "What the converted copy leaves in an Object" in implements-and-interface-typed-variables.md.
    [AvaloniaFact]
    public void A_form_kept_as_an_interface_has_only_the_interfaces_members()
    {
        var run = RunFormIn(NewFormProject("Implements IThing", """
            Private Property Get IThing_V() As Long
                IThing_V = 11
            End Property
            """), """
            Private Sub Form_Load()
                Dim x As IThing, o As Object
                Set x = New Form2
                Debug.Print CStr(x.V)
                Set o = x
                Debug.Print CStr(CallByName(o, "V", VbGet))
                On Error Resume Next
                Debug.Print CallByName(o, "Caption", VbGet)
                Debug.Print CStr(Err.Number): Err.Clear
                Load o.Cmd(1)
                Debug.Print CStr(Err.Number): Err.Clear
                Unload o.Cmd(1)
                Debug.Print CStr(Err.Number): Err.Clear
                AsAForm o
                Debug.Print o.Caption & "." & Err.Number
            End Sub
            Private Sub AsAForm(p As Form)
                p.Caption = "a form"
            End Sub
            """, ("IThing", ModuleKind.ClassModule, "Public Property Get V() As Long\nEnd Property\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("initialize", "11", "11", "438", "438", "438", "load", "a form.0");
    }

    // A copy of a control's variable is the control, not a Variant: a Let in a procedure that it's handed on to is the control's. And what isn't a control but goes into a variable
    // As Control comes back into it. VB6 SP6, native and p-code (2026-12-27, #7865).
    [AvaloniaTheory]
    [InlineData("Dim x As TextBox: Set x = Text1: Reset x", "TextBox new")]
    [InlineData("Dim x As Control: Set x = Text1: Reset x", "TextBox new")]
    [InlineData("Dim x As Object: Set x = Text1: Reset x", "TextBox new")]
    [InlineData("Dim x As TextBox: Set x = Text1: ResetB x", "TextBox new")]
    [InlineData("Dim x As Control: Set x = Screen: Look x", "Screen t1")]
    [InlineData("Dim x As Control: Set x = App: Look x", "App t1")]
    [InlineData("Dim x As Control: Set x = Clipboard: Look x", "Clipboard t1")]
    [InlineData("Dim x As Control: Set x = Printer: Look x", "Printer t1")]
    public void A_controls_variable_given_to_an_Object_parameter(string statements, string left)
    {
        var run = RunForm($"""
            Private Sub Form_Load()
                {statements}
                Debug.Print TypeName(x) & " " & Text1.Text
            End Sub
            Private Sub Look(d As Object)
            End Sub
            Private Sub Reset(o As Object)
                SetIt o, "new"
            End Sub
            Private Sub ResetB(ByVal o As Object)
                SetIt o, "new"
            End Sub
            Private Sub SetIt(v, ByVal n)
                v = n
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(left);
    }

    // The old habit, `Set Form2 = Nothing` in the form's Unload, with Form2 given to a procedure that closes it. A parameter As Form or As Object, or an untyped one, has a copy that
    // goes back as the call ends, so the name has the old form again. VB6 SP6, native and p-code (2026-12-26, #7865).
    [AvaloniaTheory]
    [InlineData("f As Form", true, "Unload f", 5)]
    [InlineData("f As Object", true, "Unload f", 5)]
    [InlineData("f", true, "Unload f", 5)]
    [InlineData("f As Form2", true, "Unload f", 0)]
    [InlineData("ByVal f As Form", true, "Unload f", 0)]
    [InlineData("f As Form", false, "Unload f", 5)]
    [InlineData("f As Form", true, "Unload f: Set f = Nothing", 0)]
    [InlineData("f As Form", false, "Unload f: Set f = Nothing", 0)]
    [InlineData("f", false, "Unload f: Set f = Nothing", 0)]
    [InlineData("ByVal f As Form", false, "Unload f: Set f = Nothing", 5)]
    public void A_form_that_lets_go_of_its_name_while_it_is_a_parameter(string parameter, bool letsGo, string close, int number)
    {
        var run = RunFormIn(NewFormProject("Public N As Long", $"""
            Private Sub Form_Unload(Cancel As Integer)
                If {letsGo} Then Set Form2 = Nothing
            End Sub
            """), $"""
            Private Sub Form_Load()
                Load Form2
                Form2.N = 5
                CloseIt Form2
                Debug.Print CStr(Form2.N)
            End Sub
            Private Sub CloseIt({parameter})
                {close}
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Contain(number.ToString());
        run.Printed.Count(line => line == "initialize").Should().Be(number == 5 ? 1 : 2);
    }

    [AvaloniaFact]
    public void Each_New_form_runs_its_own_declarations_and_Initialize()
    {
        var run = RunFormIn(NewFormProject("Private number As Integer", """
            Public Sub NumberIt()
                Debug.Print number
                number = number + 1
            End Sub
            """), """
            Private Sub Form_Load()
                Dim f As Form2
                Dim h As Form2
                Set f = New Form2
                Set h = New Form2
                f.NumberIt
                h.NumberIt
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("initialize", "initialize", " 0 ", " 0 ", "terminate", "terminate");
    }

    [AvaloniaFact]
    public void A_New_form_checks_implemented_interface_conformance_before_initializing()
    {
        // Same conformance rule and measured message as ImplementsTests; #4598 requires it for forms too.
        var run = RunFormIn(NewFormProject("Implements IThing"), """
            Private Sub Form_Load()
                Dim f As Form2
                Set f = New Form2
            End Sub
            """, ("IThing", ModuleKind.ClassModule, "Public Sub Hello()\nEnd Sub\n"));

        run.Printed.Should().BeEmpty();
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>()
            .Which.Message.Should().EndWith("Object module needs to implement 'Hello' for interface 'IThing'");
    }

    // VB6 SP6 native and p-code, #7121 (oracle PR #7716), with-new-default-instances-and-set-through-members.md.
    private const string WithNewFormEvents = """
        Public Z As Long

        Private Sub Form_Initialize()
            Debug.Print "initialize"
        End Sub
        Private Sub Form_Load()
            Debug.Print "load"
        End Sub
        Private Sub Form_Resize()
            Debug.Print "resize"
        End Sub
        Private Sub Form_Activate()
            Debug.Print "activate"
        End Sub
        Private Sub Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)
            Debug.Print "query unload " & Z
        End Sub
        Private Sub Form_Unload(Cancel As Integer)
            Debug.Print "unload " & Z
        End Sub
        Private Sub Form_Terminate()
            Debug.Print "terminate " & Z
        End Sub
        """;

    private static async Task<List<string>> RunWithNewForm(string main, string header = FormHeader)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        var form = new FormDeserializer().Deserialize(project, (header + WithNewFormEvents).ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode(main.ReplaceLineEndings("\r\n"));
        project.AddModule(module);

        var printed = new List<string>();
        VBDebugConsole.Output += printed.Add;
        try
        {
            await VBLoader.RunMadeProgram(project, TestContext.Current.CancellationToken, out _,
                debugController: null, commandLine: null, waitForForms: false);
            return printed;
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
        }
    }

    // A form's property with one accessor Private: that one isn't there for a module (#7580). VB6 SP6, native code and p-code, 2026-12-26.
    private const string HalfPrivate = """
        Public Property Get GP() As Variant
            Debug.Print "get"
        End Property
        Private Property Let GP(ByVal v As Variant)
            Debug.Print "private let"
        End Property
        Public Property Get GS() As Object
            Debug.Print "get"
        End Property
        Private Property Set GS(ByVal v As Object)
            Debug.Print "private set"
        End Property
        Private Property Get GG() As Variant
            Debug.Print "private get"
        End Property
        Public Property Let GG(ByVal v As Variant)
            Debug.Print "let " & v
        End Property
        Public Sub Within()
            GP = 5
            Set GS = Me
            Debug.Print GG
        End Sub

        """;

    [AvaloniaTheory]
    [InlineData("Form1.GP = 5")]
    [InlineData("Set Form1.GS = Form1")]
    [InlineData("Debug.Print Form1.GG")]
    [InlineData("Form1.GP(1) = 5")]
    [InlineData("f.GP = 5")]
    [InlineData("Set f.GS = f")]
    [InlineData("Debug.Print f.GG")]
    public async Task A_forms_Private_accessor_is_hidden_from_a_module(string statement)
    {
        var run = () => RunWithNewForm($"Sub Main()\n    Dim f As Form1\n    Set f = Form1\n    {statement}\nEnd Sub\n", FormHeader + HalfPrivate);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Method or data member not found");
    }

    [AvaloniaTheory]
    [InlineData("Form1.GG = 5", "let 5|0")]
    [InlineData("o.GG = 5", "let 5|0")]
    [InlineData("o.GP = 5", "get|451")]
    [InlineData("Set o.GS = o", "450")]
    [InlineData("Debug.Print o.GG", "450")]
    [InlineData("Form1.Within", "private let|private set|private get||0")]
    public async Task A_forms_other_accessor_and_its_own_code_still_run(string statement, string expected)
    {
        var printed = await RunWithNewForm($"""
            Sub Main()
                Dim o As Object
                Set o = Form1
                On Error Resume Next
                {statement}
                Debug.Print CStr(Err.Number)
            End Sub
            """, FormHeader + HalfPrivate);

        printed.Skip(1).TakeWhile(line => !line.StartsWith("query unload") && !line.StartsWith("terminate")).Should().Equal(expected.Split('|'));
    }

    [AvaloniaFact]
    public async Task With_New_form_loads_on_Tag_and_Forms_retains_it_after_End_With()
    {
        var printed = await RunWithNewForm("""
            Sub Main()
                Debug.Print "before " & Forms.Count
                With New Form1
                    Debug.Print "inside " & Forms.Count
                    .Tag = 5
                    Debug.Print Forms.Count & "|" & .Tag & "|" & .Caption & "|" & .Visible
                End With
                Debug.Print "after " & Forms.Count
                Debug.Print Forms(0) Is Form1
                Unload Forms(0)
            End Sub
            """);

        printed.Should().StartWith("before 0", "initialize", "inside 0", "load",
            "1|5|Form1|False", "after 1", "initialize", "False");
    }

    [AvaloniaFact]
    public async Task With_New_form_terminates_at_End_With_after_only_a_public_field_write()
    {
        var printed = await RunWithNewForm("""
            Sub Main()
                With New Form1
                    .Z = 7
                    Debug.Print "inside " & Forms.Count
                End With
                Debug.Print "after"
            End Sub
            """);

        printed.Should().Equal("initialize", "inside 0", "terminate 7", "after");
    }

    [AvaloniaFact]
    public async Task With_New_form_in_a_single_line_If_terminates_at_End_With()
    {
        var printed = await RunWithNewForm("""
            Sub Main()
                If True Then With New Form1: .Z = 7: End With: Debug.Print "after"
            End Sub
            """);

        printed.Should().Equal("initialize", "terminate 7", "after");
    }

    [AvaloniaFact]
    public async Task With_New_form_stays_loaded_and_shown_after_End_With()
    {
        var printed = await RunWithNewForm("""
            Sub Main()
                With New Form1
                    .Show
                    DoEvents
                    Debug.Print "inside " & Forms.Count
                End With
                Debug.Print Forms.Count & "|" & Forms(0).Visible
                Unload Forms(0)
            End Sub
            """);

        printed.Should().StartWith("initialize", "load", "resize", "activate", "inside 1", "1|True");
    }

    [AvaloniaFact]
    public async Task For_Each_unloads_every_form_retained_after_With_New()
    {
        var printed = await RunWithNewForm("""
            Sub Main()
                Dim f As Form
                With New Form1
                    .Z = 1
                    .Tag = 5
                End With
                With New Form1
                    .Z = 2
                    .Show
                    DoEvents
                End With
                Debug.Print "before unload " & Forms.Count
                For Each f In Forms
                    Unload f
                Next
                Debug.Print "after unload " & Forms.Count
            End Sub
            """);

        printed.Should().ContainInOrder("before unload 2", "query unload 1", "unload 1", "query unload 2", "unload 2", "after unload 0");
        printed.Should().ContainInOrder("unload 1", "terminate 1");
        printed.Should().ContainInOrder("unload 2", "terminate 2");
    }

    [AvaloniaFact]
    public async Task With_New_form_releases_the_target_when_the_body_raises()
    {
        var printed = await RunWithNewForm("""
            Sub Main()
                On Error Resume Next
                Probe
                Debug.Print "returned"
            End Sub

            Private Sub Probe()
                With New Form1
                    .Z = 7
                    Err.Raise 5
                    Debug.Print "still inside"
                End With
            End Sub
            """);

        printed.Should().Equal("initialize", "terminate 7", "returned");
    }

    [AvaloniaTheory]
    [InlineData("VB.MDIForm", "")]
    [InlineData("VB.Form", "   MDIChild       =   -1\r\n")]
    [InlineData("VB.Form", "   MDIChild       =   0\r\n   MDIChild       =   -1\r\n")]
    public async Task With_New_refuses_an_MDI_form_or_child(string formType, string properties)
    {
        var header = FormHeader.Replace("Begin VB.Form Form1 \r\n", $"Begin {formType} Form1 \r\n{properties}");
        var run = () => RunWithNewForm("""
            Sub Main()
                With New Form1
                End With
            End Sub
            """, header);

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("With New Form1*#7121*");
    }

    // Of a repeated property VB6 takes the last line (a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md).
    [AvaloniaFact]
    public async Task With_New_runs_a_form_whose_last_MDIChild_line_is_False()
    {
        var header = FormHeader.Replace("Begin VB.Form Form1 \r\n",
            "Begin VB.Form Form1 \r\n   MDIChild       =   -1\r\n   MDIChild       =   0\r\n");
        var printed = await RunWithNewForm("""
            Sub Main()
                With New Form1
                    .Z = 7
                End With
            End Sub
            """, header);

        printed.Should().Equal("initialize", "terminate 7");
    }

    [AvaloniaFact]
    public void Unset_project_form_function_returns_Nothing()
    {
        // VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/issues/4622.
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project, OtherForm, new NullSink())!);
        var run = RunFormIn(project, """
            Private Sub Form_Load()
                Debug.Print TypeName(Blank()) & " " & VarType(Blank()) & " " & (Blank() Is Nothing)
            End Sub
            """, ("Module1", ModuleKind.StandardModule, "Public Function Blank() As Form2\nEnd Function\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Nothing 9 True");
    }

    // ── Names inside a form ─────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Me_is_the_form_and_its_name_is_the_same_instance()
    {
        // Measured: Form1, Form1, True. It used to be the window, whose .NET type name is FormRuntime.
        var run = RunFormLoad("    Debug.Print TypeName(Me) & \" \" & TypeName(Form1) & \" \" & (Me Is Form1)");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Form1 Form1 True");
    }

    [AvaloniaFact]
    public void The_forms_own_property_is_read_and_written_by_name_where_a_module_declares_one()
    {
        // Measured, native and p-code (#977, f-own): the form's own Property Get and Let, before Module1's of the name.
        // Called from Form_Load here; the probe called Go from Sub Main after Load Form1.
        var run = RunForm("""
            Private mPG As Long
            Public Property Get PG() As Long
                PG = 1 + mPG
            End Property
            Public Property Let PG(ByVal v As Long)
                Debug.Print "own let " & v
                mPG = v
            End Property
            Public Property Get First() As String
                First = "Ada"
            End Property
            Public Property Get Full() As String
                Full = First & "!"
            End Property
            Public Sub Go()
                Debug.Print "read " & PG
                PG = 9
                Debug.Print "after " & PG
                Debug.Print "full " & Full
            End Sub
            Private Sub Form_Load()
                Go
            End Sub
            """,
            ("Module1", ModuleKind.StandardModule, """
            Public Property Get PG() As Long
                PG = 5
            End Property
            Public Property Let PG(ByVal v As Long)
                Debug.Print "module let " & v
            End Property
            Public Property Get First() As String
                First = "Module"
            End Property
            """));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("read 1", "own let 9", "after 10", "full Ada!");
    }

    [AvaloniaFact]
    public void The_forms_Caption_is_its_own_where_a_module_declares_one()
    {
        // Measured unqualified (`Caption = "set by form"`); the bare name is #995, so this goes through Me.
        var run = RunFormLoad("    Me.Caption = \"set by form\"\n    Debug.Print Me.Caption & \" [\" & Module1.Caption & \"]\"",
            ("Module1", ModuleKind.StandardModule, "Public Caption As String\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("set by form []");
    }

    [AvaloniaFact]
    public void The_forms_Tag_is_its_own_where_a_module_has_a_Function_of_the_name()
    {
        var run = RunFormLoad("    Debug.Print \"[\" & Me.Tag & \"] \" & Module1.Tag()",
            ("Module1", ModuleKind.StandardModule, "Public Function Tag() As String\n    Tag = \"module tag\"\nEnd Function\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("[] module tag");
    }

    [AvaloniaFact]
    public void A_control_is_the_forms_where_a_module_declares_a_Public_of_its_name()
    {
        var run = RunFormLoad("    Debug.Print TypeName(Text1) & \" \" & TypeName(Me.Text1)",
            ("Module1", ModuleKind.StandardModule, "Public Text1 As String\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("TextBox TextBox");
    }

    [AvaloniaFact]
    public void A_forms_Public_is_its_own_where_a_module_declares_one()
    {
        var run = RunForm("Public Score As Long\nPrivate Sub Form_Load()\n    Score = 5\n    Debug.Print Me.Score & \" \" & Module1.Score\nEnd Sub\n",
            ("Module1", ModuleKind.StandardModule, "Public Score As Long\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("5 0");
    }

    [AvaloniaFact]
    public void A_form_procedure_calling_another_runs_on_the_same_instance()
    {
        var run = RunForm("Private Score As Long\nPrivate Sub Bump()\n    Score = Score + 1\nEnd Sub\n"
            + "Private Sub Form_Load()\n    Bump\n    Bump\n    Debug.Print Score & \" \" & Me.Text1.Text\nEnd Sub\n");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("2 t1");
    }

    // ── The form from a standard module ─────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_module_reaches_the_form_through_its_name()
    {
        // Measured: cap, 5, t1. The form's name was bound in its own module only, so a module could not say Form1.
        var run = RunForm("Public Score As Long\nPrivate Sub Form_Load()\n    Me.Caption = \"cap\"\n    Score = 5\n    FromModule\nEnd Sub\n",
            ("Module1", ModuleKind.StandardModule,
                "Sub FromModule()\n    Debug.Print Form1.Caption & \" \" & Form1.Score & \" \" & Form1.Text1.Text\nEnd Sub\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("cap 5 t1");
    }

    [AvaloniaFact]
    public void A_forms_Public_variable_is_not_a_global()
    {
        // Measured: Score=[], a new variable in Module1, there being no Option Explicit.
        var run = RunForm("Public Score As Long\nPrivate Sub Form_Load()\n    Score = 5\n    FromModule\nEnd Sub\n",
            ("Module1", ModuleKind.StandardModule, "Sub FromModule()\n    Debug.Print \"Score=[\" & Score & \"]\"\nEnd Sub\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Score=[]");
    }

    [AvaloniaFact]
    public void A_forms_Public_Sub_is_not_a_global()
    {
        // Measured: "Sub or Function not defined", at compile time; here as the call runs. The form was resolved as a
        // standard module, so the call reached it.
        var run = RunForm("Public Sub Hello()\n    Debug.Print \"hello\"\nEnd Sub\nPrivate Sub Form_Load()\n    CallIt\nEnd Sub\n",
            ("Module1", ModuleKind.StandardModule, "Sub CallIt()\n    Hello\nEnd Sub\n"));

        run.Printed.Should().BeEmpty();
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBSubOrFunctionNotDefinedException>()
            .Which.Message.Should().Contain("Sub or Function not defined");
    }

    [AvaloniaFact]
    public void A_modules_Sub_is_found_where_the_form_has_one_of_the_same_name()
    {
        // Measured: "module2 ping". With the form resolved as a standard module, Module1's call had two Public Pings to
        // choose from, and was "Ambiguous name detected".
        var run = RunForm("Public Sub Ping()\n    Debug.Print \"form ping\"\nEnd Sub\nPrivate Sub Form_Load()\n    CallPing\nEnd Sub\n",
            ("Module1", ModuleKind.StandardModule, "Sub CallPing()\n    Ping\nEnd Sub\n"),
            ("Module2", ModuleKind.StandardModule, "Public Sub Ping()\n    Debug.Print \"module2 ping\"\nEnd Sub\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("module2 ping");
    }

    // ── The lifecycle ───────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void The_forms_declarations_are_in_place_at_Initialize_which_comes_before_Load_and_Resize()
    {
        // Measured: `initialize: UBound(a)=5 n=0`, `load`, then `resize`. Before, Initialize was never raised, a form's
        // declarations never ran (#256), and Resize came before Load (#994).
        var run = RunForm("Const K = 5\nDim a(1 To K) As Integer\nDim n As Integer\n"
            + "Private Sub Form_Initialize()\n    Debug.Print \"initialize: UBound(a)=\" & UBound(a) & \" n=\" & n\nEnd Sub\n"
            + "Private Sub Form_Load()\n    Debug.Print \"load\"\nEnd Sub\n"
            + "Private Sub Form_Resize()\n    Debug.Print \"resize\"\nEnd Sub\n");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(["initialize: UBound(a)=5 n=0", "load", "resize"], "showing the window raises Resize once (#994)");
    }

    [AvaloniaFact]
    public void A_modules_Public_Const_is_read_from_Form_Load()
    {
        // #256: a form's run never ran the modules' declarations, so a qualified Public Const read Empty.
        var run = RunFormLoad("    Helpers.Announce\n    Debug.Print \"constQ=[\" & Helpers.Greeting & \"] varQ=[\" & Helpers.CallCount & \"]\"",
            ("Helpers", ModuleKind.StandardModule,
                "Public Const Greeting As String = \"const-ok\"\nPublic CallCount As Long\nPublic Sub Announce()\n    CallCount = CallCount + 1\nEnd Sub\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("constQ=[const-ok] varQ=[1]");
    }

    [AvaloniaTheory]
    [InlineData("Text1.Text = \"x\"", "Text1.Text")]
    [InlineData("Me.Caption = \"x\"", "Me.Caption")]
    [InlineData("Caption = \"x\"", "Caption")]
    public void A_control_or_built_in_member_used_in_Form_Initialize_loads_the_form_there(string statement, string readBack)
    {
        // VB6 loads the form there and then, inside Initialize, and Load isn't raised again after it (measured, #822). It
        // used to be refused (#1009), since running Load afterwards would have left the wrong value.
        var run = RunForm($"Private Sub Form_Initialize()\n    {statement}\n    Debug.Print \"initialize end \" & {readBack}\nEnd Sub\n"
            + "Private Sub Form_Load()\n    Debug.Print \"load\"\nEnd Sub\n");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("load", "initialize end x");
        run.Shown.Should().BeTrue();
    }

    [AvaloniaFact]
    public void A_fault_in_Form_Load_ends_the_start_before_the_window_is_shown()
    {
        // AppActivate is not implemented, so the statement faults, and a fault ends the run.
        var run = RunForm("Private Sub Form_Load()\n    Debug.Print \"load\"\n    AppActivate \"Notepad\"\n    Debug.Print \"load end\"\nEnd Sub\n");

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>();
        run.Printed.Should().Equal("load");
        run.Shown.Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_run_time_error_in_Form_Initialize_is_reported_and_the_start_goes_on()
    {
        // An unhandled run-time error stops its event procedure and leaves the run going, as in any event today. VB6
        // halts the run there instead (debugger-vb6-divergences D23).
        var run = RunForm("Private Sub Form_Initialize()\n    Debug.Print 1 / 0\nEnd Sub\n"
            + "Private Sub Form_Load()\n    Debug.Print \"load\"\nEnd Sub\n");

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBRunTimeException>();
        run.Printed.Should().Equal("load");
        run.Shown.Should().BeTrue();
    }

    [AvaloniaFact]
    public void A_control_event_raised_from_Form_Load_runs_inside_it()
    {
        // Measured: `load start`, `change x`, `load end`. Load runs before the show now, when the window's content is not
        // in the visual tree yet, and the event found no form through it (#1010 review).
        var run = RunForm("Private Sub Form_Load()\n    Debug.Print \"load start\"\n    Text1.Text = \"x\"\n    Debug.Print \"load end\"\nEnd Sub\nPrivate Sub Text1_Change()\n    Debug.Print \"change \" & Text1.Text\nEnd Sub\n");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("load start", "change x", "load end");
    }

    [AvaloniaFact]
    public void A_forms_declarations_of_VBs_own_types_and_of_other_forms_are_Nothing_until_Set()
    {
        // Measured, with Form2 in the project: every TypeName is Nothing but OLE_COLOR's, a Long, and each object is Nothing.
        // A form's declarations never ran before #822; once they did, each of these refused the start (#1010 review).
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project, OtherForm, new NullSink())!);

        var run = RunFormIn(project, "Private mParent As Form\nPrivate mObj As Object\nPrivate mCol As Collection\nPrivate mFont As StdFont\nPrivate mColour As OLE_COLOR\nPrivate mText As TextBox\nPrivate mOther As Form2\nPrivate mSelf As Form1\nPrivate mPic As IPictureDisp\nPrivate mCtl As Control\nPrivate Sub Form_Load()\n    Debug.Print TypeName(mParent) & \" \" & TypeName(mObj) & \" \" & TypeName(mCol) & \" \" & TypeName(mFont) & \" \" & TypeName(mColour) & \" \" & TypeName(mText) & \" \" & TypeName(mOther) & \" \" & TypeName(mSelf) & \" \" & TypeName(mPic) & \" \" & TypeName(mCtl)\n    Debug.Print (mParent Is Nothing) & \" \" & (mObj Is Nothing) & \" \" & (mCol Is Nothing) & \" \" & (mOther Is Nothing) & \" \" & (mCtl Is Nothing)\nEnd Sub\n");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Nothing Nothing Nothing Nothing Long Nothing Nothing Nothing Nothing Nothing", "True True True True True");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_declaration_of_a_type_nothing_declares_ends_the_start_unless_a_library_may_declare_it(bool referencesALibrary)
    {
        // With only the in-box libraries, a name nobody declares is VB6's "User-defined type not defined", and the start
        // ends there: Load would run on declarations that never were (#1010 review). With another library referenced, the
        // name may be that library's, which HexIDE can't read, so it is an object slot, Nothing until Set.
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        if (referencesALibrary)
            project.AddReference(new VbReference("{00000201-0000-0010-8000-00AA006D2EA4}", "2.1", 0, null, "Microsoft ActiveX Data Objects 2.1 Library"));

        var run = RunFormIn(project, "Private mConn As Connection\nPrivate Sub Form_Load()\n    Debug.Print \"load \" & TypeName(mConn)\nEnd Sub\n");

        if (referencesALibrary)
        {
            run.Errors.Should().BeEmpty();
            run.Printed.Should().Equal("load Nothing");
            run.Shown.Should().BeTrue();
        }
        else
        {
            run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>()
                .Which.Message.Should().Contain("User-defined type not defined");
            run.Printed.Should().BeEmpty();
            run.Shown.Should().BeFalse();
        }
    }

    [AvaloniaFact]
    public void A_qualified_type_from_a_library_HexIDE_cant_read_is_Nothing_until_Set()
    {
        var run = RunForm("Private mConn As ADODB.Connection\nPrivate Sub Form_Load()\n    Debug.Print TypeName(mConn)\nEnd Sub\n");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Nothing");
    }

    [AvaloniaFact]
    public void Setting_the_forms_name_to_Nothing_from_a_module_leaves_the_loaded_form_alive()
    {
        // Measured: `dropped`, then `after drop: 5 Form1`, and Terminate only after the unload. A loaded form is held by
        // more than its name; that Set used to terminate the instance under its own window (#1010 review).
        var run = RunForm("Public Score As Long\nPrivate WithEvents mSrc As Source\nPrivate Sub mSrc_ResultV(ByVal r As Integer)\n    Debug.Print \"got \" & r\nEnd Sub\nPrivate Sub Form_Load()\n    Score = 5\n    Set mSrc = New Source\n    Drop\n    Debug.Print \"after drop: \" & Me.Score & \" \" & TypeName(Me)\n    Debug.Print \"x \" & mSrc.FireV()\nEnd Sub\n",
            ("Module1", ModuleKind.StandardModule, "Sub Drop()\n    Set Form1 = Nothing\n    Debug.Print \"dropped\"\nEnd Sub\n"),
            ("Source", ModuleKind.ClassModule, Source));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("dropped", "after drop: 5 Form1", "got 3", "x 3");
    }

    private const string OtherForm =
        "VERSION 5.00\r\n"
      + "Begin VB.Form Form2 \r\n"
      + "   Caption         =   \"Form2\"\r\n"
      + "End\r\n"
      + "Attribute VB_Name = \"Form2\"\r\n";

    // ── Implicit Me: a bare name is the form's (#995) ───────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_bare_Caption_is_the_forms_and_so_is_a_bare_Top()
    {
        // L1, measured: `set by form` twice, then True. A bare Caption used to make a new variable.
        var run = RunFormLoad("    Caption = \"set by form\"\n    Debug.Print Caption & \"|\" & Me.Caption & \"|\" & (Top = Me.Top)");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("set by form|set by form|True");
    }

    [AvaloniaFact]
    public void A_bare_Caption_is_the_forms_where_a_module_declares_a_Public_of_the_name()
    {
        // L2, measured: the form's member comes before the project's globals.
        var run = RunFormLoad("    Caption = \"set by form\"\n    Debug.Print Me.Caption & \" [\" & Module1.Caption & \"]\"",
            ("Module1", ModuleKind.StandardModule, "Public Caption As String\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("set by form []");
    }

    [AvaloniaFact]
    public void A_forms_code_reads_and_writes_a_modules_Public_names_bare()
    {
        // Measured: `0 3`, then 4 (#880). A name that is not one of the form's members is the module's.
        var run = RunFormLoad("    Debug.Print G & \" \" & M\n    G = 4\n    Debug.Print \"\" & Module1.G",
            ("Module1", ModuleKind.StandardModule, "Public G As Long\nPublic Const M = 3\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0 3", "4");
    }

    [AvaloniaFact]
    public void A_bare_Tag_is_the_forms_where_a_module_has_a_Function_of_the_name()
    {
        // L3, measured.
        var run = RunFormLoad("    Debug.Print \"[\" & Tag & \"] \" & Module1.Tag()",
            ("Module1", ModuleKind.StandardModule, "Public Function Tag() As String\n    Tag = \"module tag\"\nEnd Function\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("[] module tag");
    }

    [AvaloniaFact]
    public void A_bare_Name_and_Left_are_the_forms_and_Left_with_arguments_is_VBAs()
    {
        // L6, L7 and their combination, measured: `Form1 ab True`. A form property takes no arguments, so a call with
        // some reaches VBA.
        var run = RunFormLoad("    Debug.Print Name & \" \" & Left(\"abc\", 2) & \" \" & (Left = Me.Left)");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Form1 ab True");
    }

    [AvaloniaFact]
    public void Left_dollar_with_arguments_is_VBAs_Left_dollar()
    {
        // Measured, native and p-code: `String [ab]`. Left$ with no arguments would be the form's Left, which has no `$`.
        var run = RunFormLoad("    Debug.Print TypeName(Left$(\"abcdef\", 2)) & \" [\" & Left$(\"abcdef\", 2) & \"]\"");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("String [ab]");
    }

    [AvaloniaFact]
    public void A_bare_Caption_is_the_forms_under_Option_Explicit()
    {
        // Measured: `set|set`. It used to be "Variable not defined".
        var run = RunForm("Option Explicit\nPrivate Sub Form_Load()\n    Caption = \"set\"\n    Debug.Print Caption & \"|\" & Me.Caption\nEnd Sub\n");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("set|set");
    }

    [AvaloniaFact]
    public void A_local_shadows_the_forms_member()
    {
        // Measured: `local|Form1`.
        var run = RunFormLoad("    Dim Caption As String\n    Caption = \"local\"\n    Debug.Print Caption & \"|\" & Me.Caption");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("local|Form1");
    }

    [AvaloniaFact]
    public void A_bare_name_the_Form_lacks_is_still_a_new_variable()
    {
        var run = RunFormLoad("    Score = 5\n    Debug.Print Score");

        run.Errors.Should().BeEmpty();
        // A number printed alone has Print's spaces, for its sign and after it (#1380).
        run.Printed.Should().Equal(" 5 ");
    }

    [AvaloniaFact]
    public void A_modules_bare_Caption_is_its_own_variable_not_the_forms()
    {
        var run = RunFormLoad("    SetIt",
            ("Module1", ModuleKind.StandardModule, "Sub SetIt()\n    Caption = \"mod\"\n    Debug.Print Caption & \"|\" & Form1.Caption\nEnd Sub\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("mod|Form1");
    }

    [AvaloniaTheory]
    [InlineData("    hWnd = 5")]
    [InlineData("    Count = 1")]
    [InlineData("    Me.HasDC = True")]
    public void Assigning_to_a_read_only_member_of_the_form_is_VB6s_compile_error(string statement)
    {
        // Measured for hWnd, hDC, Count and HasDC, bare and through Me: this message, not a read-only-property one.
        var run = RunFormLoad(statement + "\n    Debug.Print \"ran\"");

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>()
            .Which.Message.Should().Contain("Function or interface marked as restricted");
        run.Printed.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("    WhatsThisMode", "WhatsThisMode")]
    public void A_member_VB6s_Form_has_and_HexIDE_lacks_is_refused_as_not_implemented(string statement, string named)
    {
        // Controls runs since #1060, CurrentX/Cls since #988, and text output since #989.
        var run = RunFormLoad(statement + "\n    Debug.Print \"ran\"");

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain(named);
        run.Printed.Should().BeEmpty();
    }

    // VB6 parses both spellings (#6921, https://github.com/hexide-io/HexIDE/pull/7035).
    [AvaloniaFact]
    public void Form_Print_without_a_space_prints_the_same_as_with_a_space()
    {
        static Run Print(string gap) => RunFormLoad($"""
            Dim p As Pt
            p.In1.X = 7
            With p
                Me.Print{gap}.In1.X;
            End With
            Debug.Print CurrentX = TextWidth(" 7 ")
            """, ("Module1", ModuleKind.StandardModule, """
            Public Type Inner
                X As Long
            End Type
            Public Type Pt
                In1 As Inner
            End Type
            """));

        foreach (var run in new[] { Print(" "), Print("") })
        {
            run.Errors.Should().BeEmpty();
            run.Printed.Should().Equal("True");
        }
    }

    [AvaloniaTheory]
    [InlineData("    CurrentX = 0")]
    [InlineData("    CurrentX = 100\n    CurrentY = 200\n    Cls")]
    public void CurrentX_and_Cls_are_the_forms_drawing_members(string statement)
    {
        // #988: docs/vb6-fidelity-oracle/the-drawing-methods-line-pset-circle-cls-and-point.md.
        var run = RunFormLoad(statement + "\n    Debug.Print CStr(CurrentX) & \" \" & TypeName(CurrentX)");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0 Single");
    }

    [AvaloniaTheory]
    [InlineData("    Debug.Print Caption(1)")]
    [InlineData("    Debug.Print Left(5)")]
    [InlineData("    Debug.Print Left(\"abc\", 1, 2)")]
    public void A_property_of_the_form_called_with_arguments_VBA_cant_take_is_never_a_project_procedure(string statement)
    {
        // Measured: each is "Wrong number of arguments or invalid property assignment", the first though Module1 declares
        // `Function Caption(n)`. VBA's Left takes the call only with its two arguments. Running Module1's Caption would be a
        // wrong result; HexIDE refuses instead, as not implemented, since which error VB6 gives depends on the property's type.
        var run = RunFormLoad(statement + "\n    Debug.Print \"ran\"",
            ("Module1", ModuleKind.StandardModule, "Public Function Caption(ByVal n As Integer) As String\n    Caption = \"module \" & n\nEnd Function\n"));

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("with arguments");
        run.Printed.Should().BeEmpty();
    }

    // ── The debugger ────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Locals_shows_a_forms_Me_with_its_own_properties_then_its_variables_and_controls()
    {
        // Me was the window, and Locals listed the window's VB6 properties under it, then the form's variables and
        // controls. Me is now the form's instance, and Locals shows the same tree.
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var code = "Private mCount As Integer\nPrivate Sub Form_Load()\n    mCount = 7\n    Stop\nEnd Sub\n";
        var form = new FormDeserializer().Deserialize(project, (FormHeader + code).ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var dbg = new HexIDE.Runtime.Debugging.DebugController();
        dbg.Reset();

        var run = VBLoader.RunForm(form, CancellationToken.None, out var window, dbg);
        try
        {
            Dispatcher.UIThread.RunJobs();   // the walk reaches Stop, and parks there
            dbg.State.Should().Be(HexIDE.Runtime.Debugging.DebugState.Paused);
            var me = dbg.GetLocals()!.Locals.Single(n => n.Name == "Me");
            me.TypeName.Should().Be("Form1");
            var children = me.Expand();
            var names = children.Select(n => n.Name).ToList();
            names.Should().Contain(["Caption", "mCount", "Text1"]);
            names.Should().NotContain("Form1", "the form's name is how it is reached, not one of its variables");
            names.IndexOf("Caption").Should().BeLessThan(names.IndexOf("mCount"), "the form's own properties come first");
            children.Single(n => n.Name == "mCount").Value.Should().Be("7");
        }
        finally
        {
            dbg.Stop();
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        run.IsCompleted.Should().BeTrue();
    }

    [AvaloniaFact]
    public void Locals_in_a_modules_procedure_does_not_list_the_form()
    {
        // The form's name is seeded into every module, as Debug and Err are, so that Form1.X resolves anywhere. VB6 lists
        // neither under a module, and nor does Locals.
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project,
            (FormHeader + "Private Sub Form_Load()\n    Pause\nEnd Sub\n").ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Public G As Long\r\nSub Pause()\r\n    Dim local As Long\r\n    G = 1\r\n    Stop\r\nEnd Sub\r\n");
        project.AddModule(module);
        var dbg = new HexIDE.Runtime.Debugging.DebugController();
        dbg.Reset();

        var run = VBLoader.RunForm(form, CancellationToken.None, out var window, dbg);
        try
        {
            Dispatcher.UIThread.RunJobs();
            dbg.State.Should().Be(HexIDE.Runtime.Debugging.DebugState.Paused);
            var locals = dbg.GetLocals()!.Locals;
            locals.Select(n => n.Name).Should().Equal("Module1", "local");
            locals[0].Expand().Select(n => n.Name).Should().Equal("G");
        }
        finally
        {
            dbg.Stop();
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        run.IsCompleted.Should().BeTrue();
    }

    [AvaloniaFact]
    public void Locals_does_not_list_a_form_that_has_not_been_made_yet()
    {
        // Measured for a class instance and a module: VB6 lists neither's as one of its variables (#8498).
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        FormDefinition Add(string name, string code)
        {
            var added = new FormDeserializer().Deserialize(project,
                (FormHeader.Replace("Form1", name) + code).ReplaceLineEndings("\r\n"), new NullSink())!;
            project.AddForm(added);
            return added;
        }
        var form = Add("Form1", "Private mBusy As Boolean\nPrivate Sub Form_Load()\n    Dim a As New Thing\n    a.Pause Me, Form2\nEnd Sub\n");
        Add("Form2", "");
        var type = new ModuleDefinition(project, "Thing", ModuleKind.ClassModule);
        type.UpdateCode("Private mName As String\r\nPublic Sub Pause(ByVal f As Form1, g As Form2)\r\n    Stop\r\nEnd Sub\r\n");
        project.AddModule(type);
        var dbg = new HexIDE.Runtime.Debugging.DebugController();
        dbg.Reset();

        var run = VBLoader.RunForm(form, CancellationToken.None, out var window, dbg);
        try
        {
            Dispatcher.UIThread.RunJobs();
            dbg.State.Should().Be(HexIDE.Runtime.Debugging.DebugState.Paused);
            var locals = dbg.GetLocals()!.Locals;
            locals.Select(n => n.Name).Should().Equal("Me", "f", "g");
            locals[0].Expand().Select(n => n.Name).Should().Equal("mName");
            locals[1].Expand().Select(n => n.Name).Should().Contain("mBusy").And.NotContain("Form2");
        }
        finally
        {
            dbg.Stop();
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        run.IsCompleted.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Step_Into_from_design_mode_uses_the_measured_start_positions(bool hasInitialize)
    {
        // Measured: https://github.com/hexide-io/HexIDE/issues/4449 — Initialize declaration, statement, End, Load declaration.
        // The no-Initialize Load declaration was measured in oracle PR #4683 (issue #4449, round 2).
        var code = "Private Score As Integer\nDim Grid(1 To 3) As Integer\n"
            + (hasInitialize ? "Private Sub Form_Initialize()\n    Score = 1\nEnd Sub\n" : "")
            + "Private Sub Form_Load()\n    Score = Score + 1\n    Debug.Print Score\nEnd Sub\n";
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, (FormHeader + code).ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        // A stop is reported on its line counted from the top of the file, header included (#273), so each expected
        // line is found in the whole file rather than counted from the code.
        var whole = FormCodeText.WholeFile(form).ReplaceLineEndings("\n").Split('\n');
        int LineOf(string statement) => System.Array.IndexOf(whole, statement) + 1;
        var dbg = new HexIDE.Runtime.Debugging.DebugController { TimeSliceMs = null };
        var stops = new List<int>();
        dbg.Stopped += info => stops.Add(info.Line);
        dbg.Reset();
        dbg.StepInto();

        var run = VBLoader.RunForm(form, CancellationToken.None, out var window, dbg);
        try
        {
            Dispatcher.UIThread.RunJobs();
            if (hasInitialize)
            {
                stops.Should().Equal([LineOf("Private Sub Form_Initialize()")]);
                foreach (var expected in new[] { LineOf("    Score = 1"), LineOf("    Score = 1") + 1,
                             LineOf("Private Sub Form_Load()"), LineOf("    Score = Score + 1") })
                {
                    dbg.StepOver();
                    Dispatcher.UIThread.RunJobs();
                    stops[^1].Should().Be(expected);
                }
            }
            else
                stops.Should().Equal([LineOf("Private Sub Form_Load()")]);
        }
        finally
        {
            dbg.Stop();
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        run.IsCompleted.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Step_Over_off_startup_Load_runs_Resize_then_stops_at_Activate(bool hasInitialize)
    {
        // VB6 SP6, #4449 round 2 / oracle PR #4683: programs E and F. Resize runs between Load and
        // Activate without a step stop. Exercise the real startup show and its dispatched events.
        var code = (hasInitialize ? "Private Sub Form_Initialize()\n    Debug.Print \"initialize\"\nEnd Sub\n" : "")
            + "Private Sub Form_Load()\n    Debug.Print \"load\"\nEnd Sub\n"
            + "Private Sub Form_Resize()\n    Debug.Print \"resize\"\nEnd Sub\n"
            + "Private Sub Form_Activate()\n    Debug.Print \"activate\"\nEnd Sub\n";
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, (FormHeader + code).ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var whole = FormCodeText.WholeFile(form).ReplaceLineEndings("\n").Split('\n');
        int LineOf(string statement) => System.Array.IndexOf(whole, statement) + 1;
        var dbg = new HexIDE.Runtime.Debugging.DebugController { TimeSliceMs = null };
        var printed = new List<string>();
        var stops = new List<int>();
        dbg.Stopped += info => stops.Add(info.Line);
        dbg.Reset();
        dbg.StepInto();
        VBDebugConsole.Output += printed.Add;
        using var cancellation = new CancellationTokenSource();
        var run = VBLoader.RunForm(form, cancellation.Token, out var window, dbg);
        try
        {
            Dispatcher.UIThread.RunJobs();
            printed.Should().BeEmpty("the startup declaration stops before its statement runs");
            var expected = new List<int>();
            if (hasInitialize)
                expected.AddRange([LineOf("Private Sub Form_Initialize()"), LineOf("    Debug.Print \"initialize\""),
                    LineOf("    Debug.Print \"initialize\"") + 1]);
            expected.AddRange([LineOf("Private Sub Form_Load()"), LineOf("    Debug.Print \"load\""),
                LineOf("    Debug.Print \"load\"") + 1, LineOf("Private Sub Form_Activate()"),
                LineOf("    Debug.Print \"activate\""), LineOf("    Debug.Print \"activate\"") + 1]);
            for (var i = 0; i < expected.Count; i++)
            {
                stops.Should().Equal(expected.GetRange(0, i + 1));
                if (expected[i] == LineOf("Private Sub Form_Activate()"))
                    printed.Should().Equal(hasInitialize ? ["initialize", "load", "resize"] : ["load", "resize"]);
                dbg.StepOver();
                Dispatcher.UIThread.RunJobs();
            }
            dbg.State.Should().Be(HexIDE.Runtime.Debugging.DebugState.Running);
            stops.Should().Equal(expected);
            printed.Should().Equal(hasInitialize ? ["initialize", "load", "resize", "activate"] : ["load", "resize", "activate"]);
        }
        finally
        {
            dbg.Stop();
            cancellation.Cancel();
            Dispatcher.UIThread.RunJobs();
            window.Close();
            VBDebugConsole.Output -= printed.Add;
        }
        await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    [AvaloniaFact]
    public async Task The_Immediate_window_reads_a_bare_member_as_the_forms()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var code = "Private Sub Form_Load()\n    Caption = \"paused\"\n    Stop\nEnd Sub\n";
        var form = new FormDeserializer().Deserialize(project, (FormHeader + code).ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var dbg = new HexIDE.Runtime.Debugging.DebugController { TimeSliceMs = null };
        dbg.Reset();

        var run = VBLoader.RunForm(form, CancellationToken.None, out var window, dbg);
        try
        {
            Dispatcher.UIThread.RunJobs();
            dbg.State.Should().Be(HexIDE.Runtime.Debugging.DebugState.Paused);
            (await dbg.EvaluateAsync("Caption")).Should().Be("paused");
        }
        finally
        {
            dbg.Stop();
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        run.IsCompleted.Should().BeTrue();
    }

    [AvaloniaFact]
    public void A_forms_code_reads_another_modules_Public_Enum_member_and_a_classs_bare()
    {
        // Measured (#889): `from a form 2`, and a class's Public Enum member is visible too. HexIDE read both as Empty.
        var run = RunFormLoad("    Debug.Print \"from a form \" & colMax & \" \" & clsA",
            ("Module2", ModuleKind.StandardModule, "Public Enum Cols\n    colA\n    colB\n    colMax\nEnd Enum\n"),
            ("Class1", ModuleKind.ClassModule, "Public Enum ClsE\n    clsA = 40\nEnd Enum\n"));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("from a form 2 40");
    }

    // ── WithEvents on a form (#972) ─────────────────────────────────────────────────────────────────────

    private const string Source =
        "Public Event ResultV(ByVal r As Integer)\nPublic Event ResultR(r As Integer)\n"
      + "Public Function FireV() As Integer\n    Dim x As Integer\n    x = 3\n    RaiseEvent ResultV(x)\n    FireV = x\nEnd Function\n"
      + "Public Function FireR() As Integer\n    Dim x As Integer\n    x = 3\n    RaiseEvent ResultR(x)\n    FireR = x\nEnd Function\n";

    [AvaloniaTheory]
    [InlineData("FireV", "ResultV", "ByVal r As Integer", "x 3")]   // measured: the handler got 3; the raiser's x is still 3
    [InlineData("FireR", "ResultR", "r As Integer", "x 99")]        // measured: the handler got 3; the raiser's x is 99
    public void A_WithEvents_variable_in_a_form_binds(string fire, string evt, string parameter, string raiserSees)
    {
        // A form had no object of its own to be the sink, so the handler never ran (#972).
        var run = RunForm("Private WithEvents mSrc As Source\n"
            + $"Private Sub mSrc_{evt}({parameter})\n    Debug.Print \"got \" & r\n    r = 99\nEnd Sub\n"
            + $"Private Sub Form_Load()\n    Set mSrc = New Source\n    Debug.Print \"x \" & mSrc.{fire}()\nEnd Sub\n",
            ("Source", ModuleKind.ClassModule, Source));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("got 3", raiserSees);
    }

    // vb6.exe refuses each of them, and the same with Text1.Text (SP6, #8404). The text took the control's place in the form.
    [AvaloniaTheory]
    [InlineData("LSet Text1 = \"xy\"")]
    [InlineData("RSet Text1 = \"xy\"")]
    [InlineData("Mid(Text1, 1, 1) = \"x\"")]
    public void A_controls_own_name_takes_no_text(string statement)
    {
        var run = RunFormLoad($"On Error Resume Next\n{statement}\nDebug.Print TypeName(Text1)");

        run.Errors.Should().ContainSingle().Which.Message.Should().Contain("Variable required - can't assign to this expression");
        run.Printed.Should().BeEmpty();
    }
}
