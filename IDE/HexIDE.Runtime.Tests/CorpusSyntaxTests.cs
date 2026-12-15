using System.IO;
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

    [Theory]
    [InlineData("Len& \"a\"")]
    [InlineData("UserSub%")]
    [InlineData("UserFunction$ 1")]
    [InlineData("DoEvents&")]
    public async Task Unmeasured_type_characters_on_call_statements_are_refused(string statement)
    {
        var run = () => Run($$"""
            Option Explicit

            Private Sub UserSub()
            End Sub

            Private Function UserFunction(ByVal n As Integer) As String
                UserFunction = "x"
            End Function

            Sub Main()
                On Error Resume Next
                {{statement}}
            End Sub
            Main
            """);

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7209*");
    }

    [Fact]
    public async Task A_user_function_shadowing_Chr_is_refused_as_a_typed_statement()
    {
        var run = () => Run("""
            Option Explicit

            Private Function Chr(ByVal n As Integer) As String
                Chr = "x"
            End Function

            Sub Main()
                Chr$ (13)
            End Sub
            Main
            """);

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7209*");
    }

    [Theory]
    [InlineData("Debug.Print c![a+b]")]
    [InlineData("With c\nDebug.Print ![a/b]\nEnd With")]
    public async Task Other_punctuation_in_a_bang_key_is_refused(string statement)
    {
        var run = () => Run($$"""
            Option Explicit

            Sub Main()
                Dim c As New Collection
                {{statement}}
            End Sub
            Main
            """);

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7209*");
    }

    [Theory]
    [InlineData("Close #holder.n")]
    [InlineData("For holder.n = 1 To 3\nNext")]
    public async Task A_class_property_is_refused_as_a_file_number_or_counter(string statement)
    {
        var run = () => RunClasses($$"""
            Option Explicit

            Sub Main()
                Dim holder As New FileHolder
                {{statement}}
            End Sub
            Main
            """, ("FileHolder", """
            Public Property Get n() As Integer
                Err.Raise 5
            End Property
            """));

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7209*");
    }

    [Fact]
    public async Task A_control_property_is_refused_as_a_file_number()
    {
        context.AllocVariable(rootEnv, "field", new Vb6Value(new Avalonia.Controls.TextBox()));
        var run = () => Run("""
            Sub Main()
                Close #field.Width
            End Sub
            Main
            """);

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7209*");
    }

    [Fact]
    public async Task A_With_relative_member_is_refused_as_a_file_number()
    {
        var run = () => Run("""
            Option Explicit
            Private Type TF
                n As Integer
            End Type

            Sub Main()
                Dim t As TF
                With t
                    Close #.n
                End With
            End Sub
            Main
            """);

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7209*");
    }

    [Fact]
    public void A_qualified_member_after_Next_remains_a_syntax_error()
    {
        var parse = () => new SyntaxChecker().Run("""
            Sub Main()
                For t.n = 1 To 3
                Next t.n
            End Sub
            """);

        parse.Should().Throw<VBCompileErrorException>().WithMessage("*Syntax error*");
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
