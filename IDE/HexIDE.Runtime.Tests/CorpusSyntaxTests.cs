using System.IO;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Corpus forms and expected behavior from https://github.com/hexide-io/HexIDE/issues/7133.
public class CorpusSyntaxTests : BaseVBTestFixture
{
    // VB6 SP6 native and p-code measurements: https://github.com/hexide-io/HexIDE/pull/7206
    [Fact]
    public async Task DoEvents_with_an_Integer_character_runs_as_a_statement()
    {
        await Run("""
            Option Explicit

            Sub Main()
                On Error Resume Next
                DoEvents%
                Debug.Print Err.Number
            End Sub
            Main
            """);

        AssertDebugLog([new Vb6Value(0L)]);
    }

    [Theory]
    [InlineData("Chr$ (13) + Chr$(10)")]
    [InlineData("If a = 0 Then Chr$ (13) + Chr$(10)")]
    public async Task Chr_as_a_statement_takes_the_whole_sum_as_its_argument(string statement)
    {
        await Run($$"""
            Option Explicit

            Sub Main()
                Dim a As Integer
                a = 0
                On Error Resume Next
                {{statement}}
                Debug.Print Err.Number
            End Sub
            Main
            """);

        AssertDebugLog([new Vb6Value(13L)]);
    }

    [Fact]
    public async Task Chr_as_a_statement_can_be_the_only_statement_in_a_block_If_arm()
    {
        await Run("""
            Option Explicit

            Sub Main()
                Dim a As Integer
                a = 0
                On Error Resume Next
                If a = 1 Then
                    Chr$ (13) + Chr$(10)
                Else
                    Debug.Print "Else"
                End If
                Debug.Print Err.Number
            End Sub
            Main
            """);

        AssertDebugLog(["Else", new Vb6Value(0L)]);
    }

    // The probe's own layout: a single-line If holding the call, as a block If's first arm, with the block's Else below.
    // VB6 built it and ran on past the block without running the Else arm.
    [Fact]
    public async Task Chr_as_a_statement_in_a_single_line_If_inside_a_block_If_arm()
    {
        await Run("""
            Option Explicit

            Sub Main()
                Dim a As Integer
                a = 0
                On Error Resume Next
                If a = 0 Then
                    If a = 1 Then Chr$ (13) + Chr$(10)
                Else
                    Debug.Print "never"
                End If
                Debug.Print "after"
            End Sub
            Main
            """);

        AssertDebugLog(["after"]);
    }

    // The suffixed-keyword call alternative must leave the statements that already began with these keywords alone.
    [Theory]
    [InlineData("Date$ = \"01-01-2000\"")]
    [InlineData("Time$ = \"12:00:00\"")]
    [InlineData("Mid$(s, 1, 1) = \"x\"")]
    [InlineData("Mid$ (s, 1, 1) = \"x\"")]
    [InlineData("Error 5")]
    [InlineData("Seek #1, 1")]
    [InlineData("Input #1, s")]
    public void Statements_beginning_with_a_suffixable_keyword_still_parse(string statement)
    {
        var parse = () => new SyntaxChecker().Run($$"""
            Sub Main()
                Dim s As String
                {{statement}}
            End Sub
            """);

        parse.Should().NotThrow();
    }

    [Theory]
    [InlineData("Debug.Print c![a-b]", 1)]
    [InlineData("Debug.Print c![a.b]", 2)]
    [InlineData("Debug.Print c![a b]", 3)]
    [InlineData("With c\nDebug.Print ![a-b]\nEnd With", 1)]
    [InlineData("With c\nDebug.Print ![a.b]\nEnd With", 2)]
    [InlineData("Debug.Print c _\n    ! _\n    [a-b]", 1)]
    public async Task Bang_passes_the_bracketed_key_verbatim(string statement, int item)
    {
        await Run($$"""
            Option Explicit

            Sub Main()
                Dim c As New Collection
                On Error Resume Next
                c.Add 1, "a-b"
                c.Add 2, "a.b"
                c.Add 3, "a b"
                {{statement}}
                Debug.Print Err.Number
            End Sub
            Main
            """);

        AssertDebugLog([item, new Vb6Value(0L)]);
    }

    [Fact]
    public async Task Binary_file_statements_use_the_file_number_from_a_Type_field()
    {
        var file = Path.GetTempFileName();
        try
        {
            await Run($$"""
                Option Explicit
                Private Type TF
                    n As Integer
                End Type

                Sub Main()
                    Dim t As TF, b As Byte
                    On Error Resume Next
                    t.n = FreeFile
                    Open "{{file}}" For Binary As #t.n
                    Debug.Print Err.Number
                    b = 42
                    Put #t.n, 1, b
                    Debug.Print Err.Number
                    b = 0
                    Get #t.n, 1, b
                    Debug.Print Err.Number
                    Debug.Print b
                    Close #t.n
                    Debug.Print Err.Number
                End Sub
                Main
                """);

            var noError = new Vb6Value(0L);
            AssertDebugLog([noError, noError, noError, new Vb6Value((byte)42), noError]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task For_uses_a_Type_field_as_its_counter()
    {
        await Run("""
            Option Explicit
            Private Type TL
                n As Long
            End Type

            Sub Main()
                Dim t As TL
                On Error Resume Next
                For t.n = 1 To 3
                    Debug.Print t.n
                Next
                Debug.Print t.n
                Debug.Print Err.Number
            End Sub
            Main
            """);

        AssertDebugLog([new Vb6Value(1L), new Vb6Value(2L), new Vb6Value(3L), new Vb6Value(4L), new Vb6Value(0L)]);
    }

    // VB6 SP6 native and p-code measurements, 2026-12-16: https://github.com/hexide-io/HexIDE/pull/7224
    [Theory]
    [InlineData("UserSub%", "UserSub", 0)]
    [InlineData("UserFunction$ 1", "UserFunction", 1)]
    [InlineData("UserFunction% 1", "UserFunction", 1)]
    [InlineData("UserLong& 1", "UserLong", 1)]
    [InlineData("Chr$ (13)", "Chr", 13)]
    // Oracle PR #7227, c17 and c18: a Function declared with a character takes another one as a statement.
    [InlineData("FT& 1", "FT", 1)]
    [InlineData("FT% 1", "FT", 1)]
    public async Task A_type_character_on_a_procedure_statement_does_not_change_the_call(string statement, string name, int argument)
    {
        await Run($$"""
            Option Explicit

            Private Sub UserSub()
                Debug.Print "UserSub"
                Debug.Print 0
            End Sub

            Private Function UserFunction(ByVal n As Integer) As String
                Debug.Print "UserFunction"
                Debug.Print n
            End Function

            Private Function UserLong(ByVal n As Integer) As Long
                Debug.Print "UserLong"
                Debug.Print n
            End Function

            Private Function Chr(ByVal n As Integer) As String
                Debug.Print "Chr"
                Debug.Print n
            End Function

            Private Function FT%(ByVal n As Integer)
                Debug.Print "FT"
                Debug.Print n
            End Function

            Sub Main()
                {{statement}}
            End Sub
            Main
            """);

        AssertDebugLog([name, argument]);
    }

    [Theory]
    [InlineData("DoEvents&")]
    [InlineData("UCase$ \"a\"")]
    [InlineData("Trim$ (\" a \")")]
    [InlineData("Left$ \"abc\", 1")]
    public async Task An_intrinsic_statement_with_a_type_character_runs(string statement)
    {
        await Run($$"""
            Sub Main()
                On Error Resume Next
                {{statement}}
                Debug.Print Err.Number
            End Sub
            Main
            """);

        AssertDebugLog([new Vb6Value(0L)]);
    }

    [Theory]
    [InlineData("Left$ (\"abc\", 1)")]
    [InlineData("Mid$ (s, 1)")]
    [InlineData("Mid$ s, 1")]
    [InlineData("Len& \"a\"")]
    [InlineData("Len& (\"a\")")]
    [InlineData("Len \"a\"")]
    [InlineData("Len (\"a\")")]
    public async Task Rejected_intrinsic_statements_report_syntax_error(string statement)
    {
        var run = () => Run($$"""
            Sub Main()
                Dim s As String
                On Error Resume Next
                {{statement}}
            End Sub
            Main
            """);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message
            .Should().Be("Compile error:\n\nSyntax error");
    }

    [Theory]
    [InlineData("Date$", "")]
    [InlineData("Time$", "")]
    [InlineData("UserSub% (1, 2)", "Private Sub UserSub(a As Integer, b As Integer)\nEnd Sub")]
    [InlineData("UCase$", "Private Property Get UCase() As String\nEnd Property")]
    [InlineData("UCase$ \"a\"", "Private Declare Function UCase Lib \"example.dll\" (ByVal s As String) As String")]
    public async Task Unmeasured_typed_statement_calls_still_refuse(string statement, string declaration)
    {
        var run = () => Run($$"""
            {{declaration}}
            Sub Main()
                {{statement}}
            End Sub
            Main
            """);

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7209*");
    }

    [Fact]
    public async Task A_type_character_on_a_global_library_member_is_still_refused()
    {
        var library = new RuntimeLibrary("Probe", "{11111111-1111-1111-1111-111111111111}", "1.0",
            [new("Globals", () => throw new InvalidOperationException("The library should not be loaded"), ["Trim"], true)],
            new Dictionary<string, IReadOnlyDictionary<string, long>>());
        var interpreter = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, """
            Sub Main()
                Trim$ (" a ")
            End Sub
            """);
        interpreter.SetAppInfo(new AppInfo(ControlLibraries: [library]));

        var run = () => interpreter.RunStartupSubMain();
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7209*");
    }

    [Theory]
    [InlineData("a+b")]
    [InlineData("a/b")]
    [InlineData("a*b")]
    [InlineData("a\\b")]
    [InlineData("a^b")]
    [InlineData("a&b")]
    [InlineData("a=b")]
    [InlineData("a<b")]
    [InlineData("a>b")]
    [InlineData("a,b")]
    [InlineData("a;b")]
    [InlineData("a(b")]
    [InlineData("a)b")]
    [InlineData("a!b")]
    [InlineData("a$b")]
    [InlineData("a%b")]
    [InlineData("a@b")]
    [InlineData("a{b")]
    [InlineData("a}b")]
    [InlineData("a:b")]
    [InlineData("a/b", true)]
    // #7225: VB6 SP6 native and p-code measurements for direct reads: https://github.com/hexide-io/HexIDE/pull/7224
    [InlineData("a'b")]
    [InlineData("a\"b")]
    [InlineData("a?b")]
    [InlineData("a`b")]
    [InlineData("a|b")]
    [InlineData("a~b")]
    [InlineData("a'b", true)]
    [InlineData("a\"b", true)]
    [InlineData("a?b", true)]
    [InlineData("a`b", true)]
    [InlineData("a|b", true)]
    [InlineData("a~b", true)]
    public async Task Bang_reads_the_item_for_a_key_holding_punctuation(string key, bool withRelative = false)
    {
        var literal = key.Replace("\"", "\"\"");
        var read = withRelative ? $"With c\nDebug.Print ![{key}]\nEnd With" : $"Debug.Print c![{key}]";
        await Run($$"""
            Sub Main()
                Dim c As New Collection
                On Error Resume Next
                c.Add "found", "{{literal}}"
                {{read}}
                Debug.Print Err.Number
            End Sub
            Main
            """);

        AssertDebugLog(["found", new Vb6Value(0L)]);
    }

    [Fact]
    public async Task An_opening_bracket_inside_a_bang_key_is_a_syntax_error()
    {
        var run = () => Run("""
            Sub Main()
                Dim c As New Collection
                c.Add "found", "a[b"
                Debug.Print c![a[b]
            End Sub
            Main
            """);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message
            .Should().Be("Compile error:\n\nSyntax error");
    }

    // VB6 SP6 native and p-code, b6 and b7: https://github.com/hexide-io/HexIDE/pull/7682
    [Theory]
    [InlineData("a\"]\"b")]
    [InlineData("a]b")]
    public async Task A_closing_bracket_ends_the_bang_key(string key)
    {
        var literal = key.Replace("\"", "\"\"");
        var run = () => Run($$"""
            Sub Main()
                Dim c As New Collection
                c.Add "found", "{{literal}}"
                Debug.Print c![{{key}}]
            End Sub
            Main
            """);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.ReplaceLineEndings("\n")
            .Should().Be("Compile error:\n\nSyntax error");
    }

    private const string HolderProperty = """
        Private number As Integer

        Public Property Get n() As Integer
            n = number
        End Property

        Public Property Let n(ByVal value As Integer)
            number = value
        End Property
        """;

    private const string HolderField = "Public n As Integer";

    private static string BinaryFileStatements(string file, string number) => $$"""
        Open "{{file}}" For Binary As #{{number}}
        Debug.Print Err.Number
        b = 42
        Put #{{number}}, 1, b
        Debug.Print Err.Number
        b = 0
        Get #{{number}}, 1, b
        Debug.Print Err.Number
        Debug.Print b
        Close #{{number}}
        Debug.Print Err.Number
        Put #{{number}}, 1, b
        Debug.Print Err.Number
        """;

    [Theory]
    [InlineData(HolderProperty)]
    [InlineData(HolderField)]
    public async Task Binary_file_statements_read_the_file_number_from_a_class_member(string holder)
    {
        var file = Path.GetTempFileName();
        try
        {
            await RunClasses($$"""
                Option Explicit

                Sub Main()
                    Dim h As New Holder, b As Byte
                    h.n = FreeFile
                    On Error Resume Next
                    {{BinaryFileStatements(file, "h.n")}}
                End Sub
                Main
                """, ("Holder", holder));

            var noError = new Vb6Value(0L);
            AssertDebugLog([noError, noError, noError, new Vb6Value((byte)42), noError, new Vb6Value(52L)]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData("n As Integer", "With t", ".n", "End With")]
    [InlineData("i As Inner", "", "t.i.n", "")]
    public async Task Binary_file_statements_read_a_With_relative_or_nested_Type_field(
        string field, string startWith, string number, string endWith)
    {
        var file = Path.GetTempFileName();
        try
        {
            await Run($$"""
                Option Explicit
                Private Type Inner
                    n As Integer
                End Type
                Private Type Outer
                    {{field}}
                End Type

                Sub Main()
                    Dim t As Outer, b As Byte
                    {{startWith}}
                    {{number}} = FreeFile
                    On Error Resume Next
                    {{BinaryFileStatements(file, number)}}
                    {{endWith}}
                End Sub
                Main
                """);

            var noError = new Vb6Value(0L);
            AssertDebugLog([noError, noError, noError, new Vb6Value((byte)42), noError, new Vb6Value(52L)]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData("n As Object")]
    [InlineData("n(1) As Integer")]
    [InlineData("n As Inner")]
    public async Task An_object_array_or_Type_field_still_refuses_as_a_file_number(string field)
    {
        var run = () => Run($$"""
            Private Type Inner
                i As Integer
            End Type
            Private Type Outer
                {{field}}
            End Type

            Sub Main()
                Dim t As Outer
                Close #t.n
            End Sub
            Main
            """);

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7209*");
    }

    [Theory]
    [InlineData(HolderProperty, "Next")]
    [InlineData(HolderField, "Next")]
    [InlineData(HolderField, "Next h.n")]
    public async Task For_rejects_a_class_member_before_evaluating_its_bounds(string holder, string next)
    {
        var run = () => RunClasses($$"""
            Option Explicit

            Private Function Bound() As Integer
                Debug.Print "header"
                Bound = 1
            End Function

            Sub Main()
                Dim h As New Holder
                On Error Resume Next
                For h.n = Bound() To 3
                {{next}}
            End Sub
            Main
            """, ("Holder", holder));

        var error = (await run.Should().ThrowAsync<VBCompileErrorException>()).Which;
        error.Message.Should().Be("Compile error:\n\nVariable required - can't assign to this expression");
        error.Line.Should().Be(11);
        AssertDebugLog([]);
    }

    [Fact]
    public async Task A_matching_qualified_Next_steps_the_original_Type_field()
    {
        await Run("""
            Option Explicit
            Private Type TL
                n As Long
            End Type

            Sub Main()
                Dim t As TL
                For t.n = 1 To 3
                    Debug.Print t.n
                Next T.N
                Debug.Print t.n
            End Sub
            Main
            """);

        AssertDebugLog([new Vb6Value(1L), new Vb6Value(2L), new Vb6Value(3L), new Vb6Value(4L)]);
    }

    [Theory]
    [InlineData("n As Object")]
    [InlineData("n(1) As Integer")]
    [InlineData("n As Inner")]
    [InlineData("n As String * 4")]
    public async Task Unsupported_fields_still_refuse_as_qualified_For_counters(string field)
    {
        var run = () => Run($$"""
            Private Type Inner
                i As Integer
            End Type
            Private Type Outer
                {{field}}
            End Type

            Sub Main()
                Dim t As Outer
                For t.n = 1 To 3
                Next
            End Sub
            Main
            """);

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7209*");
    }

    [Theory]
    [InlineData("t.m")]
    [InlineData("u.n")]
    public async Task A_Next_naming_a_different_qualified_counter_is_refused(string next)
    {
        var run = () => Run($$"""
            Private Type TL
                n As Long
                m As Long
            End Type

            Sub Main()
                Dim t As TL, u As TL
                For t.n = 1 To 3
                Next {{next}}
            End Sub
            Main
            """);

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7209*");
    }

    [Fact]
    public async Task Calls_without_parentheses_take_With_relative_arguments()
    {
        await RunClasses("""
            Private Sub ShowPair(ByVal x As Integer, ByVal y As Integer)
                Debug.Print x
                Debug.Print y
            End Sub

            Sub Main()
                Dim Picture1 As New Position
                Picture1.Left = 3
                Picture1.Top = 4
                With Picture1
                    ShowPair .Left, .Top
                    .Move .Left + 10, .Top
                End With
                Debug.Print Picture1.Left
                Debug.Print Picture1.Top
            End Sub
            Main
            """, ("Position", """
            Public Left As Integer
            Public Top As Integer

            Public Sub Move(ByVal x As Integer, ByVal y As Integer)
                Left = x
                Top = y
            End Sub
            """));

        AssertDebugLog([3, 4, 13, 4]);
    }

    [Fact]
    public async Task Bang_reads_bracketed_Collection_keys()
    {
        await Run("""
            Sub Main()
                Dim rs As New Collection, x As String
                rs.Add "first", "Two Words"
                rs.Add "second", "Item #"
                Debug.Print rs![Two Words]
                x = rs![Item #]
                Debug.Print x
                With rs
                    x = ![Two Words]
                    Debug.Print x
                End With
            End Sub
            Main
            """);

        AssertDebugLog(["first", "second", "first"]);
    }

    [Fact]
    public async Task Open_and_Get_use_the_file_number_from_an_array_element()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(file, [42, 73]);
            await Run($$"""
                Sub Main()
                    Dim arr(0) As Integer, b As Byte, f As String
                    f = "{{file}}"
                    arr(0) = 7
                    Open f For Binary As #arr(0)
                    Get #7, 1, b
                    Debug.Print b
                    Get #arr(0), , b
                    Debug.Print b
                    Close #7
                End Sub
                Main
                """);

            AssertDebugLog([new Vb6Value((byte)42), new Vb6Value((byte)73)]);

            var run = () => Run($$"""
                Sub Main()
                    Dim handle As Integer
                    Open "{{file}}" For Binary As #handle(0)
                End Sub
                Main
                """);
            await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#handle(0)*#7133*");
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Sequential_file_statements_use_file_numbers_from_array_elements()
    {
        // #7133 uses the sequential file semantics measured in docs/vb6-fidelity-oracle:
        // sequential-files.md, write--and-input.md, width.md and lof-loc-seek-and-the-input-function.md.
        var file = Path.GetTempFileName();
        try
        {
            await Run($$"""
                Sub Main()
                    Dim h(1) As Integer, line As String, field As String, n As Integer
                    h(0) = 7
                    h(1) = 8
                    Open "{{file}}" For Output As #h(0)
                    Width #h(0), 5
                    Print #h(0), "ab"; "cd"; "ef"
                    Write #h(0), "abcdefghij", 123
                    Close #h(0)

                    Open "{{file}}" For Input As #h(1)
                    Line Input #h(1), line
                    Debug.Print line
                    Line Input #h(1), line
                    Debug.Print line
                    Input #h(1), field, n
                    Debug.Print field
                    Debug.Print n
                    Seek #h(1), 1
                    Line Input #h(1), line
                    Debug.Print line
                    Close #h(1)
                End Sub
                Main
                """);

            AssertDebugLog(["abcd", "ef", "abcdefghij", 123, "abcd"]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Binary_file_statements_use_file_numbers_from_array_elements()
    {
        // #7133 uses the existing record and lock semantics measured in
        // docs/vb6-fidelity-oracle/random-and-binary-files-get-put-and-len.md and lock-and-unlock.md.
        var file = Path.GetTempFileName();
        try
        {
            await Run($$"""
                Sub Main()
                    Dim h(1) As Integer, b As Byte
                    h(0) = 7
                    h(1) = 8
                    Open "{{file}}" For Binary Shared As #h(0)
                    Open "{{file}}" For Binary Shared As #h(1)
                    b = 42
                    Put #h(0), 1, b
                    b = 0
                    Get #h(0), 1, b
                    Debug.Print b

                    Lock #h(0), 1
                    On Error Resume Next
                    Get #h(1), 1, b
                    Debug.Print Err.Number
                    On Error GoTo 0
                    Unlock #h(0), 1
                    b = 0
                    Get #h(1), 1, b
                    Debug.Print b
                    Close #h(0), #h(1)

                    Open "{{file}}" For Binary Shared As #h(0)
                    Open "{{file}}" For Binary Shared As #h(1)
                    Close
                End Sub
                Main
                """);

            AssertDebugLog([new Vb6Value((byte)42), new Vb6Value(70L), new Vb6Value((byte)42)]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Type_field_can_end_in_an_underscore()
    {
        await Run("""
            Private Type T: name_ As Long: End Type

            Sub Main()
                Dim item As T
                item.name_ = 42
                Debug.Print item.name_
            End Sub
            Main
            """);

        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Fact]
    public async Task Loop_followed_by_a_digit_is_a_variable_name()
    {
        await Run("""
            Sub Main()
                Dim Loop1 As Integer
                Loop1 = 0
                Debug.Print Loop1
                For Loop1 = 1 To 3
                    Debug.Print Loop1
                Next
            End Sub
            Main
            """);

        AssertDebugLog([0, 1, 2, 3]);
    }

    [Fact]
    public async Task With_can_write_a_PropertyBag_value()
    {
        await Run("""
            Sub Main()
                Dim PropBag As New PropertyBag
                With PropBag
                    .WriteProperty "x", 0
                    Debug.Print .ReadProperty("x", 42)
                End With
            End Sub
            Main
            """);

        AssertDebugLog([0]);
    }
}
