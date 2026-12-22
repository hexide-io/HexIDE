using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class DeclarationFormBindingTests
{
    // #7539, round 10, Table 1: vb6.exe SP6, native and p-code (2026-12-22).
    private static readonly Cell[] PatternA =
    [
        new("Class1", 'C', true), new("Object", 'C', false), new("Variant", 'C', false),
        new("Label", 'L', true), new("Control", 'L', false), new("Object", 'L', false), new("Variant", 'L', false),
        new("Form1", 'F', true), new("Form", 'F', false), new("Object", 'F', false), new("Variant", 'F', false),
    ];

    private sealed record Cell(string Type, char Kind, bool Early, string Detail = "")
    {
        public string Label => $"{Detail}{Type} ({Kind})";
        public string Source => Kind switch { 'C' => "New Class1", 'L' => "Form1.Label1", _ => "Form1" };
        public string Expected => Kind == 'C'
            ? (Early ? "error 6" : "35000")
            : (Early ? "True" : "False");
        public string Read(string slot) => Kind switch
        {
            'C' => $"{slot}.P * 7000",
            'L' => $"{slot}.Tag < v",
            _ => $"{slot}.Label1.Tag < v",
        };
    }

    private static IEnumerable<Cell> Cells(int form) => form switch
    {
        9 => [new("Class1", 'C', true, "Local As New "), new("Class1", 'C', true, "Module As New ")],
        15 => PatternA.Where(c => c.Early).Select(c => c with { Early = false, Detail = "ParamArray " }),
        19 => PatternA.Select(c => c with { Early = false }),
        28 or 32 => [new("Class1", 'C', true)],
        33 => PatternA.Where(c => c.Early).SelectMany(c => new[]
        {
            c with { Early = false, Detail = "Default " },
            c with { Early = false, Detail = "Item " },
        }),
        34 => [new("Class2", 'C', true, "Me "), new("Form1", 'F', true, "Me ")],
        35 => [new("Label", 'L', true, "Label1 "), new("Label", 'L', true, "Label2(0) "), new("Label", 'L', true, "Form1.Label2(0) ")],
        37 => [new("Class2", 'C', true, "WithEvents ")],
        38 => PatternA.Where(c => c.Kind != 'C').SelectMany(c => new[]
        {
            c with { Detail = "ByRef " }, c with { Detail = "ByVal " },
        }),
        39 => PatternA.Where(c => c.Kind != 'C'),
        _ => PatternA,
    };

    public static TheoryData<int, string> DeclarationForms
    {
        get
        {
            var rows = new TheoryData<int, string>();
            for (int form = 1; form <= 39; form++)
            {
                rows.Add(form, "\"10\"");
                if (Cells(form).Any(c => c.Kind != 'C'))
                    rows.Add(form, "10");
            }
            return rows;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(DeclarationForms))]
    public async Task Member_reads_follow_the_declaration(int form, string tag)
    {
        var body = new StringBuilder($"Form1.Label1.Tag = {tag}\nForm1.Label2(0).Tag = {tag}\n");
        var declarations = new StringBuilder();
        var procedures = new StringBuilder();
        var formDeclarations = new StringBuilder();
        var formProcedures = new StringBuilder();
        var classDeclarations = new StringBuilder();
        var classProcedures = new StringBuilder();
        var expected = new List<string>();
        foreach (var cell in Cells(form).Where(c => tag != "10" || c.Kind != 'C'))
        {
            var probe = $"Probe{expected.Count + 1}";
            var slot = $"s{expected.Count + 1}";
            var type = cell.Type;
            var source = cell.Source;
            string Read(string expr) => Report(cell.Label, cell.Read(expr));
            void Local(string code) => Sub(procedures, probe, "", code);
            void CallLocal(string code)
            {
                Local(code);
                body.AppendLine(probe);
            }

            expected.Add($"{cell.Label}={cell.Expected}");
            switch (form)
            {
                case 1:
                case 2:
                    CallLocal($"{(form == 1 ? "Dim" : "Static")} s As {type}\nSet s = {source}\n{Read("s")}");
                    break;
                case 3:
                case 4:
                case 8:
                    var member = form == 8 ? $"{slot}(0)" : slot;
                    declarations.AppendLine($"{(form == 4 ? "Public" : "Private")} {member} As {type}");
                    CallLocal($"Set {member} = {source}\n{Read(member)}");
                    break;
                case 5:
                case 6:
                case 7:
                    var arrayDeclaration = form switch
                    {
                        5 => $"Dim s(0) As {type}",
                        6 => $"Dim s() As {type}\nReDim s(0)",
                        _ => $"ReDim s(0) As {type}",
                    };
                    CallLocal($"{arrayDeclaration}\nSet s(0) = {source}\n{Read("s(0)")}");
                    break;
                case 9:
                    if (cell.Detail.StartsWith("Module", StringComparison.Ordinal))
                    {
                        declarations.AppendLine($"Private {slot} As New Class1");
                        CallLocal(Read(slot));
                    }
                    else
                        CallLocal($"Dim s As New Class1\n{Read("s")}");
                    break;
                case 10:
                case 11:
                case 12:
                case 13:
                case 14:
                    var modifier = form switch
                    {
                        11 => "ByVal ",
                        12 or 13 => "Optional ByVal ",
                        14 => "Optional ",
                        _ => "",
                    };
                    var omitted = form is 13 or 14;
                    Sub(procedures, probe, $"{modifier}q As {type}", omitted ? $"Set q = {source}\n{Read("q")}" : Read("q"));
                    if (form == 10)
                        body.AppendLine($"Dim {slot} As {type}\nSet {slot} = {source}\n{probe} {slot}");
                    else
                        body.AppendLine(omitted ? probe : $"{probe} {source}");
                    break;
                case 15:
                    Sub(procedures, probe, "ParamArray a()", Read("a(0)"));
                    body.AppendLine($"{probe} {source}");
                    break;
                case 16:
                    Sub(procedures, probe, $"a() As {type}", Read("a(0)"));
                    body.AppendLine($"Dim {slot}(0) As {type}\nSet {slot}(0) = {source}\n{probe} {slot}");
                    break;
                case 17:
                    procedures.AppendLine($"Public Property Set {probe}(ByVal q As {type})\n{Read("q")}\nEnd Property");
                    body.AppendLine($"Set {probe} = {source}");
                    break;
                case 18:
                case 19:
                case 22:
                    var get = $"Get{probe}";
                    var isArray = form == 19;
                    var returnType = isArray ? $"{type}()" : type;
                    var functionBody = isArray
                        ? $"Dim s(0) As {type}\nSet s(0) = {source}\n{get} = s"
                        : $"Set {get} = {source}";
                    if (form == 22)
                    {
                        functionBody += $"\n{Read(get)}";
                        body.AppendLine($"Dim {slot} As {type}\nSet {slot} = {get}()");
                    }
                    else
                        CallLocal(Read(isArray ? $"{get}()(0)" : $"{get}()"));
                    procedures.AppendLine($"Private Function {get}() As {returnType}\n{functionBody}\nEnd Function");
                    break;
                case 20:
                case 21:
                    var getter = $"Get{probe}";
                    (form == 20 ? procedures : classProcedures).AppendLine(
                        $"Public Property Get {getter}() As {type}\nSet {getter} = {source}\nEnd Property");
                    CallLocal(form == 20 ? Read(getter) : $"Dim o As Class2\nSet o = New Class2\n{Read($"o.{getter}")}");
                    break;
                case 23:
                    classDeclarations.AppendLine($"Public {slot} As {type}");
                    CallLocal($"Dim o As Class2\nSet o = New Class2\nSet o.{slot} = {source}\n{Read($"o.{slot}")}");
                    break;
                case 24:
                case 25:
                case 26:
                case 27:
                case 28:
                case 29:
                    var field = form switch { 25 => "m(0)", 26 or 27 => "m()", _ => "m" };
                    var fieldType = form == 28 ? "New Class1" : type;
                    var fieldRead = form switch
                    {
                        25 or 26 or 27 => "h.m(0)", 29 => "h.inner.m", _ => "h.m",
                    };
                    var holder = $"Holder{probe}";
                    var inner = $"Inner{probe}";
                    if (form == 29)
                        declarations.AppendLine($"Private Type {inner}\n    {field} As {fieldType}\nEnd Type");
                    declarations.AppendLine($"Private Type {holder}\n    {(form == 29 ? $"inner As {inner}" : $"{field} As {fieldType}")}\nEnd Type");
                    var initialize = form switch
                    {
                        26 => $"ReDim h.m(0)\nSet {fieldRead} = {source}",
                        27 => $"Dim src(0) As {type}, x As Variant\nSet src(0) = {source}\nx = src\nOn Error Resume Next\nh.m = x",
                        28 => "",
                        _ => $"Set {fieldRead} = {source}",
                    };
                    CallLocal($"Dim h As {holder}\n{initialize}\n{Read(fieldRead)}");
                    break;
                case 30:
                    CallLocal($"Dim col As Collection, e As {type}\nSet col = New Collection\ncol.Add {source}\nFor Each e In col\n{Read("e")}\nNext");
                    break;
                case 31:
                case 32:
                    var with = form == 31 ? $"Dim s As {type}\nSet s = {source}\nWith s" : "With New Class1";
                    CallLocal($"{with}\n{Read("")}\nEnd With");
                    break;
                case 33:
                    var item = cell.Detail == "Item " ? "col.Item(1)" : "col(1)";
                    CallLocal($"Dim col As Collection\nSet col = New Collection\ncol.Add {source}\n{Read(item)}");
                    break;
                case 34:
                    if (cell.Kind == 'C')
                    {
                        classProcedures.AppendLine("Public Property Get P() As Integer\nP = 5\nEnd Property");
                        Sub(classProcedures, probe, "", Read("Me"), "Public");
                        CallLocal($"Dim o As Class2\nSet o = New Class2\no.{probe}");
                    }
                    else
                    {
                        Sub(formProcedures, probe, "", Read("Me"), "Public");
                        body.AppendLine($"Form1.{probe}");
                    }
                    break;
                case 35:
                    if (cell.Detail.StartsWith("Form1.", StringComparison.Ordinal))
                        CallLocal(Read("Form1.Label2(0)"));
                    else
                    {
                        Sub(formProcedures, probe, "", Read(cell.Detail.TrimEnd()), "Public");
                        body.AppendLine($"Form1.{probe}");
                    }
                    break;
                case 36:
                    var eventName = $"Event{probe}";
                    classDeclarations.AppendLine($"Public Event {eventName}(ByVal q As {type})");
                    Sub(classProcedures, $"Raise{probe}", "", $"RaiseEvent {eventName}({source})", "Public");
                    Sub(formProcedures, $"src_{eventName}", $"ByVal q As {type}", Read("q"));
                    Sub(formProcedures, probe, "", $"Set src = New Class2\nsrc.Raise{probe}", "Public");
                    body.AppendLine($"Form1.{probe}");
                    break;
                case 37:
                    classProcedures.AppendLine("Public Property Get P() As Integer\nP = 5\nEnd Property");
                    formDeclarations.AppendLine("Private WithEvents we As Class2");
                    Sub(formProcedures, probe, "", $"Set we = New Class2\n{Read("we")}", "Public");
                    body.AppendLine($"Form1.{probe}");
                    break;
                case 38:
                case 39:
                    Sub(procedures, probe, $"{cell.Detail}{slot} As {type}", Read(slot), "Public");
                    if (form == 38)
                    {
                        Sub(formProcedures, $"Call{probe}", "", $"{probe} {(cell.Kind == 'L' ? "Label1" : "Me")}", "Public");
                        body.AppendLine($"Form1.Call{probe}");
                    }
                    else
                        body.AppendLine($"{probe} {source}");
                    break;
            }
        }

        if (form == 36)
            formDeclarations.AppendLine("Private WithEvents src As Class2");
        var actual = await PropertyAssignmentTests.RunBindingProbe(body.ToString(), withClass: true,
            declarations: declarations.ToString(), procedures: procedures.ToString(), formCode: $"{formDeclarations}\n{formProcedures}",
            class2Code: $"{classDeclarations}\n{classProcedures}");
        actual.Should().Equal(expected, "D{0:00}, Tag = {1}", form, tag);
    }

    private static void Sub(StringBuilder module, string name, string parameters, string body, string visibility = "Private") =>
        module.AppendLine($"{visibility} Sub {name}({parameters})\n{body}\nEnd Sub");

    private static string Report(string cell, string expression) => $"""
        Dim v, answer
        v = 9
        On Error Resume Next
        Err.Clear
        answer = {expression}
        If Err.Number = 0 Then
            Debug.Print "{cell}=" & CStr(answer)
        Else
            Debug.Print "{cell}=error " & CStr(Err.Number)
        End If
        """;

    // #7539, round 10, typed MSComctlLib objects (2026-12-22 01:25Z).
    [AvaloniaFact]
    public async Task Typed_TreeView_nodes_keep_their_members()
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn("""
            VERSION 5.00
            Begin VB.Form Form1
               Begin MSComctlLib.TreeView TreeView1
               End
            End
            Attribute VB_Name = "Form1"
            """);
        var values = new List<Vb6Value>();
        var interpreter = new BasicInterpreter(new Capture(values), ctx, env, """
            Dim ns As MSComctlLib.Nodes
            Dim n As MSComctlLib.Node
            Set ns = TreeView1.Nodes
            Set n = TreeView1.Nodes.Add(, , , "42")
            On Error Resume Next
            Debug.Print CStr(ns.Count)
            Debug.Print CStr(Err.Number)
            Err.Clear
            Debug.Print n.Text
            Debug.Print CStr(Err.Number)
            """);
        interpreter.SetAppInfo(new AppInfo(ControlLibraries: [ControlLibraries.MSComctlLib]));
        await interpreter.Execute();
        values.Select(value => value.Value?.ToString()).Should().Equal("1", "0", "42", "0");
    }

    // docs/vb6-fidelity-oracle/assigning-to-a-control-property.md, CallByName row.
    [AvaloniaFact]
    public async Task CallByName_reads_ComboBox_Text_as_a_Variant()
    {
        var actual = await PropertyAssignmentTests.RunBindingProbe($"""
            Form1.Combo1.Text = "10"
            {Report("CallByName", "CallByName(Form1.Combo1, \"Text\", 3) < v")}
            """);
        actual.Should().Equal("CallByName=False");
    }

    // #7539, round 10, array element passed ByRef (2026-12-22 01:25Z).
    [AvaloniaFact]
    public async Task A_Label_array_element_passed_ByRef_reads_early()
    {
        var actual = await PropertyAssignmentTests.RunBindingProbe("""
            Form1.Label1.Tag = "10"
            Dim s(0) As Label
            Set s(0) = Form1.Label1
            ReadTag s(0)
            """, procedures: $"""
            Private Sub ReadTag(c As Label)
                {Report("ByRef Label", "c.Tag < v")}
            End Sub
            """);
        actual.Should().Equal("ByRef Label=True");
    }

    // #7633, measured on vb6.exe SP6, native and p-code (2026-12-21): a Variant holding a copy of each array.
    [AvaloniaTheory]
    [InlineData("Class1", "New Class1", "Object()=8201")]
    [InlineData("Object", "New Class1", "Object()=8201")]
    [InlineData("Label", "Form1.Label1", "Object()=8201")]
    [InlineData("Control", "Form1.Label1", "Object()=8201")]
    [InlineData("Collection", "New Collection", "Object()=8201")]
    [InlineData("Form", "Form1", "Object()=8201")]
    [InlineData("Form1", "Form1", "Object()=8201")]
    [InlineData("Label", "", "Object()=8201")]
    [InlineData("Variant", "Form1.Label1", "Variant()=8204")]
    public async Task TypeName_and_VarType_of_a_Variant_holding_an_object_array(string type, string element, string expected)
    {
        var actual = await PropertyAssignmentTests.RunBindingProbe($"""
            Dim s(0) As {type}, x As Variant
            {(element.Length == 0 ? "" : $"Set s(0) = {element}")}
            x = s
            Debug.Print TypeName(x) & "=" & VarType(x)
            """, withClass: true);
        actual.Should().Equal(expected);
    }

    // #7539, round 11, Table 2 (2026-12-22, vb6.exe SP6, native and p-code).
    [AvaloniaTheory]
    [InlineData("field")]
    [InlineData("ByRef")]
    [InlineData("ByVal")]
    public async Task A_Type_field_declared_As_New_reads_early(string form)
    {
        var read = Report(form, form == "field" ? "h.m.P * 7000" : "q.P * 7000");
        var actual = await PropertyAssignmentTests.RunBindingProbe(
            $"Dim h As AutoNewHolder\n{(form == "field" ? read : "Probe h.m")}", withClass: true, declarations: """
            Private Type AutoNewHolder
                m As New Class1
            End Type
            """, procedures: $"""
            Private Sub Probe({(form == "ByVal" ? "ByVal " : "")}q As Class1)
                {read}
            End Sub
            """);
        actual.Should().Equal($"{form}=error 6");
    }

    [AvaloniaTheory]
    [InlineData("Dim", "Dim s As PQ.Class1\nSet s = New PQ.Class1", "s.P")]
    [InlineData("ByVal", "ByValProbe New PQ.Class1", "")]
    [InlineData("ByRef", "Dim s As PQ.Class1\nSet s = New PQ.Class1\nByRefProbe s", "")]
    [InlineData("Optional", "OptionalProbe", "")]
    [InlineData("Function", "", "FQ().P")]
    public async Task A_project_qualified_class_reads_early(string form, string setup, string expression)
    {
        var actual = await PropertyAssignmentTests.RunBindingProbe(
            $"{setup}\n{(expression.Length == 0 ? "" : Report(form, $"{expression} * 7000"))}",
            withClass: true, projectName: "PQ", procedures: $"""
            Private Sub ByValProbe(ByVal q As PQ.Class1)
                {Report(form, "q.P * 7000")}
            End Sub
            Private Sub ByRefProbe(q As PQ.Class1)
                {Report(form, "q.P * 7000")}
            End Sub
            Private Sub OptionalProbe(Optional q As PQ.Class1)
                Set q = New PQ.Class1
                {Report(form, "q.P * 7000")}
            End Sub
            Private Function FQ() As PQ.Class1
                Set FQ = New PQ.Class1
            End Function
            """);
        actual.Should().Equal($"{form}=error 6");
    }

    [AvaloniaTheory]
    [InlineData("Image", "s")]
    [InlineData("Image", "s(0)")]
    [InlineData("Label", "s")]
    [InlineData("Label", "s(0)")]
    public async Task A_project_class_takes_precedence_over_the_control_of_the_same_name(string className, string slot)
    {
        var setup = $"Dim {slot} As {className}\nSet {slot} = New {className}";
        var actual = await PropertyAssignmentTests.RunBindingProbe($"""
            {setup}
            {Report("P", $"{slot}.P")}
            Multiply
            """, withClass: true, className: className, procedures: $"""
            Private Sub Multiply()
                {setup}
                {Report("P * 7000", $"{slot}.P * 7000")}
            End Sub
            """);
        actual.Should().Equal("P=5", "P * 7000=error 6");
    }

    // #7539 round 11's review (2026-12-22), measured by hexide-docs on vb6.exe SP6, native and p-code: a bang lookup on a
    // Controls collection held As Object or As Variant reads late, with either Tag, as its default and Item reads already did.
    [AvaloniaTheory]
    [InlineData("Object", "\"10\"")]
    [InlineData("Object", "10")]
    [InlineData("Variant", "\"10\"")]
    [InlineData("Variant", "10")]
    public async Task A_bang_on_a_held_Controls_collection_reads_late(string declaredAs, string tag)
    {
        var actual = await PropertyAssignmentTests.RunBindingProbe($"""
            Form1.Label1.Tag = {tag}
            Dim co As {declaredAs}
            Set co = Form1.Controls
            {Report("bang", "co!Label1.Tag < v")}
            """);
        actual.Should().Equal("bang=False");
    }

    // The same review: a project class named Control, declared with its project's name, is that class, not VB's Control.
    // VB6 and main read `a(0).P * 7000` early, error 6; round 11 had read it late.
    [AvaloniaFact]
    public async Task A_project_class_named_Control_reads_early_in_an_array()
    {
        var actual = await PropertyAssignmentTests.RunBindingProbe($"""
            Dim a(0) As PQ.Control
            Set a(0) = New PQ.Control
            {Report("a(0)", "a(0).P * 7000")}
            """, withClass: true, projectName: "PQ", className: "Control");
        actual.Should().Equal("a(0)=error 6");
    }

    public static TheoryData<string, string, string, bool> FormLookups
    {
        get
        {
            var rows = new TheoryData<string, string, string, bool>();
            foreach (var tag in new[] { "\"10\"", "10" })
            {
                foreach (var type in new[] { "Object", "Variant", "Form", "Form1", "Function" })
                {
                    rows.Add(type, "!", tag, type is "Form1" or "Function");
                    rows.Add(type, ".", tag, type is "Form1" or "Function");
                }
                rows.Add("Variable", "!", tag, true);
                rows.Add("Default instance", "!", tag, true);
            }
            return rows;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(FormLookups))]
    public async Task Bang_and_dot_use_the_form_receivers_declaration(string form, string separator, string tag, bool early)
    {
        var setup = form switch
        {
            "Variable" => $"Dim g As Form1\nSet g = Form1\n{Report(form, "g!Label1.Tag < v")}",
            "Default instance" => Report(form, "Form1!Label1.Tag < v"),
            "Function" => "Probe GF()",
            _ => "Probe Form1",
        };
        var type = form is "Function" or "Variable" or "Default instance" ? "Form1" : form;
        var actual = await PropertyAssignmentTests.RunBindingProbe($"Form1.Label1.Tag = {tag}\n{setup}", procedures: $"""
            Private Sub Probe(q As {type})
                {Report(form, $"q{separator}Label1.Tag < v")}
            End Sub
            Private Function GF() As Form1
                Set GF = Form1
            End Function
            """);
        actual.Should().Equal($"{form}={early}");
    }

    private sealed class Capture(List<Vb6Value> values) : IBasicStandardLibrary
    {
        public void DebugPrint(Vb6Value value) => values.Add(value);
        public Task<MessageBoxResult> MsgBox(string text, string? caption, MessageBoxButtons buttons, MessageBoxIcon icon) =>
            Task.FromResult(default(MessageBoxResult));
        public Task<string?> InputBox(string text, string? caption, string? defaultText) => Task.FromResult<string?>(null);
    }

    // The two probes of the 2026-12-21 and 2026-12-22 pages: early-bound reads give "True else", late-bound "False match".
    private static string Binding(string expression) => $"""
        Dim v, less, chosen
        v = 9
        On Error Resume Next
        less = ({expression} < v)
        Select Case {expression}
            Case Is > 9: chosen = "match"
            Case Else: chosen = "else"
        End Select
        If Err.Number = 0 Then Debug.Print CStr(less) & " " & chosen Else Debug.Print "error " & CStr(Err.Number)
        """;

    private static string Bound(bool early) => early ? "True else" : "False match";

    // #7624 row 5, and Label's Tag beside it on the oracle page (2026-12-21 18:07Z, vb6.exe SP6, native and p-code).
    [AvaloniaTheory]
    [InlineData("Form1.Combo1, \"List\", 3, 0")]
    [InlineData("Form1.List1, \"List\", 3, 0")]
    [InlineData("Form1.Label1, \"Tag\", 3")]
    public async Task CallByName_with_call_type_3_reads_a_control_late(string arguments)
    {
        var actual = await PropertyAssignmentTests.RunBindingProbe($"""
            Form1.Combo1.AddItem "10"
            Form1.List1.AddItem "10"
            Form1.Label1.Tag = "10"
            {Binding($"CallByName({arguments})")}
            """);
        actual.Should().Equal(Bound(early: false));
    }

    // #7677's comment (2026-12-22, vb6.exe SP6, native and p-code): 3 reads as VbGet does.
    [AvaloniaTheory]
    [InlineData("VbGet")]
    [InlineData("3")]
    public async Task CallByName_reads_a_class_field_late(string callType)
    {
        var actual = await PropertyAssignmentTests.RunBindingProbe($"""
            Dim c As Class1
            Set c = New Class1
            c.N = 5
            {Report("field", $"CallByName(c, \"N\", {callType}) * 7000")}
            """, withClass: true);
        actual.Should().Equal("field=35000");
    }

    // #7624 rows 6 and 7 (2026-12-21 18:07Z, vb6.exe SP6, native and p-code). The scalar Form1 field and the nested Label
    // field are cells of Member_reads_follow_the_declaration, forms 24 and 29.
    [AvaloniaTheory]
    [InlineData("lb As Label", "lb", "Form1.Controls(\"Label1\")", ".Tag", "Label", true)]
    [InlineData("cb As ComboBox", "cb", "Form1.Controls(\"Combo1\")", ".List(0)", "ComboBox", true)]
    [InlineData("c As Control", "c", "Form1.Label1", ".Tag", "Label", false)]
    [InlineData("vc(0) As VB.Control", "vc(0)", "Form1.Label1", ".Tag", "Label", false)]
    [InlineData("vl(0) As VB.Label", "vl(0)", "Form1.Controls(\"Label1\")", ".Tag", "Label", true)]
    public async Task A_control_class_field_of_a_Type_binds_by_its_declaration(
        string declaration, string field, string source, string member, string typeName, bool early)
    {
        foreach (var tag in new[] { "\"10\"", "10" })
        {
            var actual = await PropertyAssignmentTests.RunBindingProbe($"""
                Form1.Label1.Tag = {tag}
                Form1.Combo1.AddItem "10"
                Dim hl As HL
                Set hl.{field} = {source}
                Debug.Print TypeName(hl.{field})
                {Binding($"hl.{field}{member}")}
                """, declarations: $"Private Type HL\n{declaration}\nEnd Type");
            actual.Should().Equal([typeName, Bound(early)], "Tag = {0}", tag);
        }
    }

    // a-type-field-that-holds-an-object.md, "Fields of every other control class, and of a form" (2026-12-22, #3924).
    [AvaloniaTheory]
    [InlineData("CheckBox")]
    [InlineData("CommandButton")]
    [InlineData("Data")]
    [InlineData("DirListBox")]
    [InlineData("DriveListBox")]
    [InlineData("FileListBox")]
    [InlineData("Frame")]
    [InlineData("HScrollBar")]
    [InlineData("Image")]
    [InlineData("Line")]
    [InlineData("ListBox")]
    [InlineData("Menu")]
    [InlineData("OptionButton")]
    [InlineData("PictureBox")]
    [InlineData("Shape")]
    [InlineData("Timer")]
    [InlineData("VScrollBar")]
    [InlineData("VB.CheckBox")]
    [InlineData("StdFont")]
    public async Task A_Type_field_refuses_an_object_of_another_class(string type)
    {
        var actual = await PropertyAssignmentTests.RunBindingProbe("""
            Dim hl As HL, o As Object
            On Error Resume Next
            Set o = Form1.Label1
            Set hl.x = o
            Debug.Print Err.Number & " " & (hl.x Is Nothing)
            Err.Clear
            Set o = New Collection
            Set hl.x = o
            Debug.Print Err.Number & " " & (hl.x Is Nothing)
            Err.Clear
            Set o = Form1
            Set hl.x = o
            Debug.Print Err.Number & " " & (hl.x Is Nothing)
            """, declarations: $"Private Type HL\nx As {type}\nEnd Type");
        actual.Should().Equal("13 True", "13 True", "13 True");
    }

    // The same section: what the field takes, and that it reads early.
    [AvaloniaTheory]
    [InlineData("CheckBox")]
    [InlineData("CommandButton")]
    [InlineData("ListBox")]
    [InlineData("PictureBox")]
    [InlineData("Timer")]
    [InlineData("VB.CheckBox")]
    public async Task A_control_class_field_of_a_Type_holds_a_control_added_at_run_time(string type)
    {
        var name = type.Replace("VB.", "");
        var actual = await PropertyAssignmentTests.RunBindingProbe($"""
            Dim hl As HL
            Set hl.x = Form1.Controls.Add("VB.{name}", "Added")
            hl.x.Tag = "10"
            Debug.Print TypeName(hl.x)
            {Binding("hl.x.Tag")}
            """, declarations: $"Private Type HL\nx As {type}\nEnd Type");
        actual.Should().Equal(name, Bound(early: true));
    }

    // The same section, for a form: As Form1 takes only its own form, and As VB.Form any form.
    [AvaloniaTheory]
    [InlineData("x As Form1", "x")]
    [InlineData("x As VB.Form", "x")]
    [InlineData("x(0) As VB.Form", "x(0)")]
    public async Task A_form_field_of_a_Type_refuses_what_is_not_a_form(string declaration, string field)
    {
        var actual = await PropertyAssignmentTests.RunBindingProbe($"""
            Dim hl As HL, o As Object
            On Error Resume Next
            Set hl.{field} = Form1
            Set o = New StdFont
            Set hl.{field} = o
            Debug.Print Err.Number & " " & TypeName(hl.{field})
            Err.Clear
            Set o = New Collection
            Set hl.{field} = o
            Debug.Print Err.Number & " " & TypeName(hl.{field})
            Err.Clear
            Set o = Form1.Label1
            Set hl.{field} = o
            Debug.Print Err.Number & " " & TypeName(hl.{field})
            """, declarations: $"Private Type HL\n{declaration}\nEnd Type");
        actual.Should().Equal("13 Form1", "13 Form1", "13 Form1");
    }

    [AvaloniaFact]
    public async Task An_OLE_field_of_a_Type_still_refuses()
    {
        var run = () => PropertyAssignmentTests.RunBindingProbe(
            "Dim hl As HL\nDebug.Print \"ran\"", declarations: "Private Type HL\nx As OLE\nEnd Type");

        await run.Should().ThrowAsync<Exception>().WithMessage("*#3924*");
    }

    // #7677 item 1 (2026-12-22 04:1xZ, vb6.exe SP6, native and p-code).
    [AvaloniaTheory]
    [InlineData("Form", "Label1", false)]
    [InlineData("Form", "AliasLabel", false)]
    [InlineData("Form", "AL", false)]
    [InlineData("Form1", "AliasLabel", true)]
    [InlineData("Form1", "AL", true)]
    [InlineData("Form1", "ALO", false)]
    public async Task A_forms_own_member_binds_by_the_reference_it_is_read_through(string declaredAs, string member, bool early)
    {
        foreach (var tag in new[] { "\"10\"", "10" })
        {
            var actual = await PropertyAssignmentTests.RunBindingProbe($"""
                Form1.Label1.Tag = {tag}
                Set Form1.AliasLabel = Form1.Label1
                Dim f As {declaredAs}
                Set f = Form1
                {Binding($"f.{member}.Tag")}
                """, formCode: """
                Public AliasLabel As Label
                Public Property Get AL() As Label
                    Set AL = Label1
                End Property
                Public Property Get ALO() As Object
                    Set ALO = Label1
                End Property
                """);
            actual.Should().Equal([Bound(early)], "Tag = {0}", tag);
        }
    }

    // #7617, listed on #7677 too (2026-12-22 08:3xZ, vb6.exe SP6, native and p-code).
    [AvaloniaTheory]
    [InlineData("\"10\"", false)]
    [InlineData("10", false)]
    [InlineData("\"10\"", true)]
    [InlineData("10", true)]
    public async Task A_bang_on_a_forms_Controls_in_a_chain_reads_late(string tag, bool inForm)
    {
        var form = inForm ? "Me" : "Form1";
        var actual = await PropertyAssignmentTests.RunBindingProbe(
            $"{form}.Label1.Tag = {tag}\n{Binding($"{form}.Controls!Label1.Tag")}", inForm: inForm);
        actual.Should().Equal(Bound(early: false));
    }
}
