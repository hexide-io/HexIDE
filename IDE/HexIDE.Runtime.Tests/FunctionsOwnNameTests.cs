using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Inside a function its name with arguments is a call, and its result is reached by the name alone, whatever the result already holds (#8453).
/// Measured on VB6 SP6, native and p-code alike, on 2026-12-24. Each function sets its result first, and counts its calls in <c>n</c>.
/// </summary>
public class FunctionsOwnNameTests : BaseVBTestFixture
{
    private const string Helpers = """

        Function Total(ByVal a As Variant) As Long
            Dim v As Variant
            For Each v In a: Total = Total + v: Next
        End Function
        Sub Show(a As Variant)
            a = 99
        End Sub
        """;

    [Theory]
    // A Variant holding an array: three calls and an array, where an item of its own result is an Integer.
    [InlineData("Debug.Print TypeName(F(2)), calls", "Function F(ByVal n As Long) As Variant\ncalls = calls + 1\nF = Array(5, 6, 7)\nIf n > 0 Then F = F(n - 1)\nEnd Function", "Variant()|3")]
    [InlineData("Debug.Print Total(F(2)), calls", "Function F(ByVal n As Long) As Variant\ncalls = calls + 1\nF = Array(5, 6, n)\nIf n > 0 Then F = Array(Total(F(n - 1)))\nEnd Function", "11|3")]
    // An argument passed by reference is the call's result, and not an element of this one's.
    [InlineData("Debug.Print Total(F(1)), calls", "Function F(ByVal n As Long) As Variant\ncalls = calls + 1\nF = Array(5, 6, 7)\nIf n > 0 Then Show F(n - 1)\nEnd Function", "18|2")]
    [InlineData("Debug.Print F(3).Count, calls", "Function F(ByVal n As Long) As Collection\nDim c As Collection\ncalls = calls + 1\nSet F = New Collection\nF.Add n\nIf n > 0 Then\nSet c = F(n - 1)\nF.Add c\nEnd If\nEnd Function", "2|4")]
    [InlineData("Debug.Print F(3).Count, calls", "Function F(ByVal n As Long) As Object\nDim c As Collection\ncalls = calls + 1\nSet F = New Collection\nF.Add n\nIf n > 0 Then\nSet c = F(n - 1)\nF.Add c\nEnd If\nEnd Function", "2|4")]
    [InlineData("Debug.Print F(3).Count, calls", "Property Get F(ByVal n As Long) As Collection\nDim c As Collection\ncalls = calls + 1\nSet F = New Collection\nF.Add n\nIf n > 0 Then\nSet c = F(n - 1)\nF.Add c\nEnd If\nEnd Property", "2|4")]
    // Every file below a folder, as such a function is usually written.
    [InlineData("Debug.Print F(3).Count, calls", "Function F(ByVal n As Long) As Collection\nDim v As Variant\ncalls = calls + 1\nSet F = New Collection\nF.Add n\nIf n > 0 Then\nFor Each v In F(n - 1)\nF.Add v\nNext\nEnd If\nEnd Function", "4|4")]
    [InlineData("Dim b() As Long: b = F(2): Debug.Print b(0), calls", "Function F(ByVal n As Long) As Long()\nDim a(1) As Long, b() As Long\ncalls = calls + 1\na(0) = n + 1\nF = a\nIf n > 0 Then\nb = F(n - 1)\na(0) = a(0) + b(0)\nF = a\nEnd If\nEnd Function", "6|3")]
    // No parameters: it's called again, and item 1 of that taken.
    [InlineData("Debug.Print F(1), calls", "Function F() As Collection\nDim v As Variant\ncalls = calls + 1\nSet F = New Collection\nF.Add calls * 10\nIf calls < 2 Then\nv = F(1)\nF.Add v\nSet F = New Collection\nF.Add v\nEnd If\nEnd Function", "20|2")]
    // The name alone is the result, and a String or a number has nothing to index.
    [InlineData("Debug.Print F().Count, calls", "Function F() As Collection\ncalls = calls + 1\nSet F = New Collection\nF.Add 4\nF.Add 5 + F.Item(1)\nEnd Function", "2|1")]
    [InlineData("Debug.Print F(3), calls", "Function F(ByVal n As Long) As String\ncalls = calls + 1\nF = \"a\"\nIf n > 0 Then F = F & F(n - 1)\nEnd Function", "aaaa|4")]
    public async Task With_arguments_it_calls(string main, string function, string expected)
    {
        await Run($"Dim calls As Long\nGo\nSub Go()\n{main.Replace("Debug.Print ", "Say ")}\nEnd Sub\nSub Say(a, b)\nDebug.Print a & \"|\" & b\nEnd Sub\n{function}\n{Helpers}");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    private static string[] Lines => File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "FunctionsOwnName", "rows.txt"));

    public static TheoryData<string, string, string> Rows()
    {
        var rows = new TheoryData<string, string, string>();
        foreach (var line in Lines)
            if (line.Length > 0 && line[0] != '#' && line.Split('\t') is [var call, var function, var expected])
                rows.Add(call, function, expected);
        return rows;
    }

    // Measured on 2026-12-25 and 26, as p-code: what F gives in the end, and how often it ran.
    [Theory]
    [MemberData(nameof(Rows))]
    public async Task Each_use_of_the_name_is_the_call_or_the_result_as_in_VB6(string call, string function, string expected)
    {
        await RunRow(call, function);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    // Named through the project or the module it's a call, with arguments or without, and only the bare name is the result (measured,
    // 2026-12-26). Without a module's name the function is found all the same.
    [Theory]
    [InlineData("Fact(n - 1)", "120|5")]
    [InlineData("Module1.Fact(n - 1)", "120|5")]
    [InlineData("Project1.Fact(n - 1)", "120|5")]
    [InlineData("Project1.Module1.Fact(n - 1)", "120|5")]
    public async Task A_qualified_name_calls_it_too(string again, string expected)
    {
        await Run($"""
            Public gN As Long
            Debug.Print Fact(5) & "|" & gN
            Function Fact(ByVal n As Long) As Long
                gN = gN + 1
                Fact = 1
                If n > 1 Then Fact = n * {again}
            End Function
            """);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("F", "7|1")]
    [InlineData("F()", "7|10")]
    [InlineData("Module1.F", "7|10")]
    [InlineData("Module1.F()", "7|10")]
    [InlineData("Project1.F", "7|10")]
    [InlineData("Project1.F()", "7|10")]
    [InlineData("Project1.Module1.F()", "7|10")]
    public async Task Without_arguments_only_the_bare_name_is_the_result(string read, string expected)
    {
        await Run($"""
            Public gN As Long
            Debug.Print F() & "|" & gN
            Function F() As Long
                Dim x As Long
                gN = gN + 1
                F = 7
                If gN < 10 Then x = {read}
            End Function
            """);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    private async Task RunRow(string call, string function)
    {
        await Run($"""
            Public gN As Long, x As Variant
            Go
            Sub Go()
                Dim r As Variant
                On Error Resume Next
                If True Then
                    {call}
                End If
                Debug.Print "err " & Err.Number & " " & Sh(r) & " calls " & gN
            End Sub
            Private Function Sh(v As Variant) As String
                Dim i As Long
                On Error Resume Next
                If IsArray(v) Then
                    Sh = TypeName(v) & ":"
                    For i = LBound(v) To UBound(v): Sh = Sh & Sh(v(i)) & ",": Next
                ElseIf IsObject(v) Then
                    Sh = TypeName(v): If TypeName(v) = "Collection" Then Sh = Sh & v.Count & ":": For i = 1 To v.Count: Sh = Sh & Sh(v(i)) & ",": Next
                Else
                    Sh = TypeName(v) & " " & v
                End If
            End Function
            {function.Replace("\\n", "\n")}
            """);
    }

    [Fact]
    public async Task So_does_a_classs_own()
    {
        await RunClasses("""
            Go
            Sub Go()
                Dim t As New Tree
                Debug.Print t.Below(3).Count
            End Sub
            """, ("Tree", """
            Public Function Below(ByVal n As Long) As Collection
                Dim v As Variant
                Set Below = New Collection
                Below.Add n
                If n > 0 Then
                    For Each v In Below(n - 1)
                        Below.Add v
                    Next
                End If
            End Function
            """));

        AssertDebugLog([new Vb6Value(4L)]);
    }
}
