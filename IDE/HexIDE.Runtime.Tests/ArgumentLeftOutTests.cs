using System.Globalization;
using System.Text;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// An <c>Optional</c> Variant that the caller left out is an Error value, and does what one does (#7995): the oracle's "An argument left out,
/// wherever a program can use it". VB6's own rows, each beside <c>CVErr(5)</c>.
/// </summary>
public class ArgumentLeftOutTests : BaseVBTestFixture
{
    private static string TestData(string name) => File.ReadAllText(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "ArgumentLeftOut", name));

    private static string[][] Rows() => TestData("rows.txt").ReplaceLineEndings("\n").Split('\n')
        .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Each_row_answers_as_in_VB6(bool error5)
    {
        // Where a row is marked, HexIDE still differs, and it has to: once it comes right, take the mark away.
        var rows = Rows();
        rows.Length.Should().BeGreaterThan(380);
        var wrong = new List<string>();
        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
            foreach (var part in rows.Chunk(40))
            {
                var program = new StringBuilder();
                for (var i = 0; i < part.Length; i++)
                    program.Append($"""
                        Private Sub R{i}(Optional v)
                            Dim r, c As New Collection, a(3), o As Object
                            c.Add "first"
                        {(part[i][0].StartsWith("expr") ? "    On Error Resume Next\n    r = " + part[i][1] + "\n    Say \"\", Err.Number, r"
                            : "    On Error GoTo Bad\n    " + part[i][1] + "\n    Say \"\", 0, r\n    Exit Sub\nBad:\n    Say \"\", Err.Number, r")}
                        End Sub

                        """);
                debug.Clear();
                program.Append(string.Concat(Enumerable.Range(0, part.Length).Select(i => $"R{i}{(error5 ? " CVErr(5)" : "")}\n")));
                await RunModulesAndClasses(program.ToString(), [("Module2", TestData("helpers.bas"))], [("K1", TestData("K1.cls"))]);
                debug.Should().HaveCount(part.Length);
                foreach (var (row, given) in part.Zip(debug, (row, given) => (row, ((string)given.Value!).TrimStart())))
                    if (row[error5 ? 3 : 2] is var expected && (expected == given) == row[0].EndsWith(error5 ? "!e" : "!v"))
                        wrong.Add($"{row[1]}: {expected} in VB6, {given} here");
            }

        string.Join("\n", wrong).Should().BeEmpty();
    }

    // The rows from here on are hexide-vb6's of 2026-12-26, VB6 SP6, native and p-code alike.
    [Theory]
    [InlineData("v = w", "True")]
    [InlineData("v <> w", "False")]
    [InlineData("v < w", "False")]
    [InlineData("v = CVErr(448)", "False")]
    [InlineData("v = CVErr(5)", "False")]
    [InlineData("v < CVErr(5)", "True")]
    [InlineData("CVErr(5) < v", "False")]
    [InlineData("v > CVErr(5)", "False")]
    [InlineData("CVErr(5) = CVErr(5)", "True")]
    [InlineData("CVErr(5) < CVErr(6)", "True")]
    [InlineData("v = 5", "13")]
    [InlineData("v = \"\"", "13")]
    [InlineData("v = Null", "13")]
    [InlineData("v = Empty", "13")]
    [InlineData("v Is Nothing", "424")]
    [InlineData("v + w", "13")]
    [InlineData("v & w", "13")]
    public async Task Beside_a_second_one(string expression, string expected)
    {
        await Run($"T\nSub T(Optional v, Optional w)\nDim r\nOn Error Resume Next\nr = {expression}\nIf Err.Number Then Debug.Print CStr(Err.Number) Else Debug.Print CStr(r)\nEnd Sub");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("w", "that Case", "that Case")]
    [InlineData("CVErr(448)", "Case Else", "Case Else")]
    [InlineData("CVErr(5)", "Case Else", "Case Else")]
    [InlineData("Is < CVErr(5)", "that Case", "that Case")]
    [InlineData("5", "that Case 13", "13")]
    [InlineData("\"\"", "that Case 13", "13")]
    [InlineData("Null", "that Case 13", "13")]
    public async Task In_Select_Case(string arm, string goingOn, string handled)
    {
        const string select = "Dim s As String\nSelect Case v\nCase {0}\ns = \"that Case\"\nCase Else\ns = \"Case Else\"\nEnd Select\n";
        await Run($"""
            A
            B
            Sub A(Optional v, Optional w)
            On Error Resume Next
            {string.Format(CultureInfo.InvariantCulture, select, arm)}
            If Err.Number Then s = s & " " & Err.Number
            Debug.Print s
            End Sub
            Sub B(Optional v, Optional w)
            On Error GoTo Bad
            {string.Format(CultureInfo.InvariantCulture, select, arm)}
            Debug.Print s
            Exit Sub
            Bad:
            Debug.Print CStr(Err.Number)
            End Sub
            """);

        AssertDebugLog([new Vb6Value(goingOn), new Vb6Value(handled)]);
    }

    [Fact]
    public async Task A_blank_in_a_ParamArray_is_one_too()
    {
        await Run("""
            Show 1, , 3
            Sub Show(ParamArray p())
            Dim r
            Debug.Print IsMissing(p(1)) & TypeName(p(1)) & VarType(p(1)) & IsError(p(1)) & UBound(p) & CStr(p(1)) & IsMissing(p)
            On Error Resume Next
            r = p(1) & ""
            Debug.Print CStr(Err.Number)
            Err.Clear
            r = (p(1) = 5)
            Debug.Print CStr(Err.Number)
            End Sub
            """);

        AssertDebugLog([new Vb6Value("TrueError10True2Error 448False"), new Vb6Value("13"), new Vb6Value("13")]);
    }

    // A type of a library that HexIDE can't read is an object's here, as in a Dim.
    [Theory]
    [InlineData("MSFlexGrid")]
    [InlineData("ADODB.Recordset")]
    [InlineData("Scripting.Dictionary")]
    [InlineData("Slider")]
    [InlineData("Collection")]
    [InlineData("Object")]
    [InlineData("StdFont")]
    [InlineData("TextBox")]
    public async Task An_object_left_out_is_Nothing(string type)
    {
        await Run($"T\nSub T(Optional v As {type})\nIf v Is Nothing Then Debug.Print \"nothing\"\nDebug.Print IsMissing(v)\nDebug.Print TypeName(v)\nEnd Sub");

        AssertDebugLog(["nothing", new Vb6Value(false), "Nothing"]);
    }

    [Theory]
    [InlineData("v")]
    [InlineData("CVErr(1)")]
    public async Task On_GoTo_and_On_GoSub(string selector)
    {
        foreach (var way in (string[])["GoTo", "GoSub"])
            await Run($"T\nSub T(Optional v)\nOn Error Resume Next\nOn {selector} {way} 10, 20\nDebug.Print CStr(Err.Number)\nExit Sub\n10 Debug.Print \"ten\"\nExit Sub\n20 Debug.Print \"twenty\"\nEnd Sub");

        AssertDebugLog(["13", "13"]);
    }

    // A handler's typed parameter can't take it: the RaiseEvent raises 13, and the handler doesn't run.
    [Theory]
    [InlineData("v", "Error True True 13|0|0|13|13")]
    [InlineData("CVErr(5)", "Error False True 13|0|0|13|13")]
    public async Task An_event_hands_it_on(string given, string expected)
    {
        await RunClasses($"""
            Dim o As New Sink
            Set o.S = New Source
            o.S.Go
            """, ("Source", $"""
            Public Event E(x)
            Public Event V(ByVal x As Variant)
            Public Event L(ByVal x As Long)
            Public Event S(ByVal x As String)
            Public Sub Go(Optional v)
            On Error Resume Next
            RaiseEvent E({given})
            Debug.Print CStr(Err.Number)
            Err.Clear
            RaiseEvent V({given})
            Debug.Print CStr(Err.Number)
            Err.Clear
            RaiseEvent L({given})
            Debug.Print CStr(Err.Number)
            Err.Clear
            RaiseEvent S({given})
            Debug.Print CStr(Err.Number)
            End Sub
            """), ("Sink", """
            Public WithEvents S As Source
            Private Sub S_E(x)
            Dim r
            r = TypeName(x) & " " & IsMissing(x) & " " & IsError(x)
            On Error Resume Next
            r = r & " " & (x & "")
            Debug.Print r & " " & Err.Number
            Err.Clear
            End Sub
            Private Sub S_L(ByVal x As Long)
            Debug.Print "ran"
            End Sub
            Private Sub S_S(ByVal x As String)
            Debug.Print "ran"
            End Sub
            """));

        string.Join('|', debug.Select(value => (string)value.Value!)).Should().Be(expected);
    }

    // What's left of three settings, a and b in the section s1 and c in s2, with the argument left out, an Error value, Null and Empty. A section left
    // out deletes all of them, in VB6 too.
    [Theory]
    [InlineData("DeleteSetting \"app\", v", "0 ???", "13 abc", "94 abc", "5 abc")]
    [InlineData("DeleteSetting \"app\", \"s1\", v", "0 ??c", "13 abc", "94 abc", "5 abc")]
    [InlineData("DeleteSetting \"app\", v, \"k1\"", "5 abc", "13 abc", "94 abc", "5 abc")]
    [InlineData("DeleteSetting \"app\", v, v", "0 ???", "13 abc", "94 abc", "5 abc")]
    [InlineData("DeleteSetting \"app\", \"\", v", "5 abc", "5 abc", "5 abc", "5 abc")]
    [InlineData("DeleteSetting v", "13 abc", "13 abc", "94 abc", "5 abc")]
    [InlineData("DeleteSetting \"app\", \"\"", "5 abc", "5 abc", "5 abc", "5 abc")]
    [InlineData("DeleteSetting \"app\", \"s1\", \"\"", "5 abc", "5 abc", "5 abc", "5 abc")]
    [InlineData("DeleteSetting \"app\"", "0 ???", "0 ???", "0 ???", "0 ???")]
    [InlineData("DeleteSetting appname:=\"app\", section:=v", "0 ???", "13 abc", "94 abc", "5 abc")]
    [InlineData("DeleteSetting \"app\", \"none\"", "5 abc", "5 abc", "5 abc", "5 abc")]
    [InlineData("DeleteSetting \"app\", \"s1\", \"none\"", "5 abc", "5 abc", "5 abc", "5 abc")]
    public async Task What_DeleteSetting_deletes(string statement, string leftOut, string error5, string isNull, string isEmpty)
    {
        await Run($"""
            T
            T CVErr(5)
            T Null
            T Empty
            Sub T(Optional v)
            Dim n
            SaveSetting "app", "s1", "k1", "a"
            SaveSetting "app", "s1", "k2", "b"
            SaveSetting "app", "s2", "k1", "c"
            On Error Resume Next
            {statement}
            n = Err.Number
            Debug.Print n & " " & GetSetting("app", "s1", "k1", "?") & GetSetting("app", "s1", "k2", "?") & GetSetting("app", "s2", "k1", "?")
            End Sub
            """);

        AssertDebugLog([new Vb6Value(leftOut), new Vb6Value(error5), new Vb6Value(isNull), new Vb6Value(isEmpty)]);
    }

    // As if nothing were written there, but for the prompt and a MsgBox's buttons. An error is before any box.
    [Theory]
    [InlineData("MsgBox v", "13")]
    [InlineData("MsgBox v & \"\"", "13")]
    [InlineData("MsgBox \"a\", v", "13")]
    [InlineData("MsgBox \"a\", , v", "MsgBox a |  | Ok")]
    [InlineData("MsgBox \"a\", , CVErr(5)", "13")]
    [InlineData("MsgBox \"a\", , , v, 1", "5")]
    [InlineData("MsgBox \"a\", , , \"h.hlp\", v", "5")]
    [InlineData("MsgBox CVErr(5)", "13")]
    [InlineData("r = InputBox(v)", "13")]
    [InlineData("r = InputBox(CVErr(5))", "13")]
    [InlineData("r = InputBox(\"a\", v)", "InputBox a |  | ")]
    [InlineData("r = InputBox(\"a\", , v)", "InputBox a |  | ")]
    [InlineData("r = InputBox(\"a\", , , v, 3000)", "InputBox a |  | ")]
    [InlineData("r = InputBox(\"a\", , , 3000, v)", "InputBox a |  | ")]
    [InlineData("r = InputBox(\"a\", v, v, v, v)", "InputBox a |  | ")]
    [InlineData("r = InputBox(\"a\", , , , , v, 1)", "5")]
    // And what else isn't text or a number.
    [InlineData("MsgBox Null", "94")]
    [InlineData("MsgBox Empty", "MsgBox  |  | Ok")]
    [InlineData("MsgBox \"a\", Null", "94")]
    [InlineData("MsgBox \"a\", , Null", "94")]
    [InlineData("MsgBox \"a\", , , Null, 1", "94")]
    [InlineData("MsgBox \"a\", , , \"h.hlp\", Null", "94")]
    [InlineData("MsgBox \"a\", , , CVErr(5), 1", "13")]
    [InlineData("MsgBox \"a\", , , \"h.hlp\", CVErr(5)", "13")]
    [InlineData("MsgBox \"a\", , , Empty, 1", "MsgBox a |  | Ok")]
    [InlineData("r = InputBox(Null)", "94")]
    [InlineData("r = InputBox(Empty)", "InputBox  |  | ")]
    [InlineData("r = InputBox(\"a\", Null)", "94")]
    [InlineData("r = InputBox(\"a\", , Null)", "94")]
    [InlineData("r = InputBox(\"a\", , Empty)", "InputBox a |  | ")]
    [InlineData("r = InputBox(\"a\", , , Null, 3000)", "94")]
    [InlineData("r = InputBox(\"a\", , , 3000, Null)", "94")]
    [InlineData("r = InputBox(\"a\", , , CVErr(5), 3000)", "13")]
    [InlineData("r = InputBox(\"a\", , , Empty, 3000)", "InputBox a |  | ")]
    [InlineData("r = InputBox(\"a\", , , , , Null, 1)", "94")]
    public async Task In_a_box(string statement, string expected)
    {
        await Run($"T\nSub T(Optional v)\nDim r\nOn Error Resume Next\n{statement}\nIf Err.Number Then Debug.Print CStr(Err.Number)\nEnd Sub");

        string.Join('|', dialogs.Concat(debug.Select(value => (string)value.Value!))).Should().Be(expected);
    }

    // HexIDE doesn't read these libraries. Their Enums are known by their names, and are a Long 0, as in VB6 (measured for ADODB.CursorTypeEnum).
    [Theory]
    [InlineData("ADODB.CursorTypeEnum")]
    [InlineData("CursorTypeEnum")]
    [InlineData("MSComDlg.FileOpenConstants")]
    [InlineData("SomeLib.WhateverConstants")]
    public async Task An_Enum_of_an_unread_library_is_0(string type)
    {
        await Run($"""
            T
            Sub T(Optional m As {type}, Optional ByVal n As {type})
                Debug.Print IsMissing(m) & TypeName(m) & VarType(m) & "x" & m & (m = 0) & IsObject(m)
                If Not m Is Nothing Then m.Open
                Pass m
                m = 3
                n = "4"
                Debug.Print m & TypeName(m) & n & TypeName(n) & (m Is Nothing)
            End Sub
            Sub Pass(Optional m As {type})
                Debug.Print TypeName(m) & m + 1
            End Sub
            """);

        AssertDebugLog(["FalseLong3x0TrueFalse", "Long1", "3Long4LongFalse"]);
    }

    // Any other name can be a class's or an Enum's. It's Nothing where an object is asked for, and stands for no value otherwise. Each of these ran before
    // #7995 and has to go on.
    [Theory]
    [InlineData("Excel.XlDirection")]
    [InlineData("ADODB.Connection")]
    [InlineData("Whatever")]
    public async Task A_type_of_an_unread_library_can_be_either(string type)
    {
        await Run($"""
            T
            U
            Sub T(Optional m As {type}, Optional ByVal n As {type})
                Dim x, o As Object
                Debug.Print IsMissing(m) & TypeName(m) & IsObject(m) & (m Is Nothing)
                x = m
                Debug.Print TypeName(x) & "x" & m & "x" & (m = 0)
                If m Then Debug.Print "True"
                Set o = m
                Debug.Print TypeName(o) & Number(n) & (m + 1)
                Pass m
                PassByVal m
                m = 3
                n = "4"
                Debug.Print m & TypeName(m) & n & TypeName(n)
            End Sub
            Sub U(Optional m As {type})
                Set m = New Collection
                Debug.Print TypeName(m) & m.Count & (m Is Nothing)
                Set m = Nothing
                Debug.Print TypeName(m)
            End Sub
            Sub Pass(Optional m As {type})
                Debug.Print "x" & m & (m Is Nothing)
            End Sub
            Sub PassByVal(ByVal m As {type})
                Debug.Print "x" & m & (m Is Nothing)
            End Sub
            Function Number(ByVal n As Long) As Long
                Number = n
            End Function
            """);

        AssertDebugLog(["FalseNothingTrueTrue", "EmptyxxTrue", "Nothing01", "xTrue", "xTrue", "3Integer4String", "Collection0False", "Nothing"]);
    }

    // Once it's set it's an ordinary object, read through nothing in particular.
    [Fact]
    public async Task A_class_put_into_one_has_its_members()
    {
        await RunClasses("T\nSub T(Optional m As Whatever)\nSet m = New K1\nm.Go\nDebug.Print m.P\nm.P = 6\nDebug.Print m.P\nEnd Sub",
            ("K1", "Public P As Integer\nPublic Sub Go()\nP = 5\nEnd Sub"));

        AssertDebugLog([5, 6]);
    }

    // One that the caller gave, and that is Nothing, is an object that isn't there.
    [Fact]
    public async Task Given_as_Nothing_it_has_no_value()
    {
        await Run("""
            T Nothing
            Sub T(Optional m As ADODB.Connection)
                On Error Resume Next
                Debug.Print "x" & m
                Debug.Print Err.Number
                Err.Clear
                m.Open
                Debug.Print Err.Number
            End Sub
            """);

        AssertDebugLog([new Vb6Value(91L), new Vb6Value(91L)]);
    }
}
