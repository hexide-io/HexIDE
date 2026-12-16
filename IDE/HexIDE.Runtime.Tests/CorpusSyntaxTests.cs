using System.IO;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Corpus forms and expected behavior from https://github.com/hexide-io/HexIDE/issues/7133.
public class CorpusSyntaxTests : BaseVBTestFixture
{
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
