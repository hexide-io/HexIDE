namespace HexIDE.Runtime.Tests;

/// <summary>
/// The name of a Function or a Property Get without a type, or As Variant, in its own code (#8985). VB6 SP6, native and p-code: whatever it
/// holds, it answers as a local Variant does that holds the same. So each answer here is compared with that local's.
/// docs/vb6-fidelity-oracle/a-functions-own-name-is-a-variant.md
/// </summary>
public class OwnNameIsAVariantTests : BaseVBTestFixture
{
    private static readonly string[] Expressions =
    [
        "@ = \"\"", "@ = \"5\"", "@ > \"10\"", "@ < \"abc\"", "@ = 5", "@ > 4.5", "\"5\" = @", "\"10\" < @", "@ = s", "@ = i", "@ = v", "@ = True", "@ Like \"5*\"",
        "@ * 10000", "@ + 1", "@ + \"1\"", "@ & 1", "-@", "Not @", "@ And 3", "@ \\ 2", "@ ^ 2", "TypeName(@)", "VarType(@)", "Len(@)", "LenB(@)", "IsNumeric(@)",
        "Abs(@)", "CStr(@)", "IIf(@ = \"5\", 1, 2)", "(@) = \"5\"", "InStr(@, 5)", "Array(@)(0) = \"5\"",
    ];

    private static string Body(string name, string value) => $"""
        Dim r As Variant, s As String, i As Integer, v As Variant
        s = "5": i = 5: v = 5
        On Error Resume Next
        {name} = {value}
        {string.Join("\n", Expressions.Select(expression => $"r = Empty: r = {expression.Replace("@", name)}: P r"))}
        r = 0: If {name} = "" Then r = 1
        P r
        Select Case {name}
        Case "": r = "none"
        Case "5": r = "five"
        Case Is > "10": r = "above"
        Case Else: r = "else"
        End Select
        P r

        """;

    private const string Printing = """
        Public Sub P(r As Variant)
        Dim n As Long
        n = Err.Number
        If n <> 0 Then
        Debug.Print "error " & n
        ElseIf IsNull(r) Then
        Debug.Print "Null"
        Else
        Debug.Print TypeName(r) & ":" & r
        End If
        Err.Clear
        End Sub

        """;

    [Theory]
    [InlineData("0")]
    [InlineData("5")]
    [InlineData("12345&")]
    [InlineData("2.5")]
    [InlineData("\"5\"")]
    [InlineData("\"abc\"")]
    [InlineData("\"\"")]
    [InlineData("True")]
    [InlineData("#1/2/2000#")]
    [InlineData("Empty")]
    [InlineData("Null")]
    [InlineData("CByte(7)")]
    [InlineData("CCur(1.5)")]
    [InlineData("CDec(3)")]
    public async Task It_answers_as_a_local_Variant_does(string value)
    {
        var module = "Attribute VB_Name = \"M\"\n" + Printing
            + $"Private Sub Local_()\nDim x As Variant\n{Body("x", value)}End Sub\n"
            + $"Private Function Untyped()\n{Body("Untyped", value)}End Function\n"
            + $"Private Function Typed() As Variant\n{Body("Typed", value)}End Function\n"
            + $"Private Property Get Got()\n{Body("Got", value)}End Property\n"
            + "Sub Main()\nDim r As Variant, k As New K1\nLocal_\nr = Untyped()\nr = Typed()\nr = Got\nr = k.Own()\nEnd Sub\n";

        await RunModulesAndClasses("M.Main", [("M", module)], [("K1", $"Public Function Own()\n{Body("Own", value)}End Function\n")]);

        var answers = debug.Select(line => $"{line.Value}").Chunk(Expressions.Length + 2).ToArray();
        answers.Should().HaveCount(5);
        foreach (var own in answers[1..])
            own.Should().Equal(answers[0]);
    }

    // The same as numbers and texts of VB6's own.
    [Theory]
    [InlineData("Find = 0", "Find = \"\"", "False")]
    [InlineData("Find = 5", "Find > \"10\"", "True")]
    [InlineData("Find = 5", "Find * 10000", "50000")]
    [InlineData("Find = 12345", "Len(Find)", "5")]
    public async Task A_result_that_is_tested(string store, string expression, string expected)
    {
        await Run($"Debug.Print Find\nPrivate Function Find()\n{store}\nFind = CStr({expression})\nEnd Function\n");

        debug.Select(line => $"{line.Value}").Should().Equal(expected);
    }

    // A result declared as an array isn't one Variant.
    [Fact]
    public async Task An_array_result_keeps_its_elements()
    {
        await Run("Debug.Print Both()(1)\nPrivate Function Both() As Variant()\nDim a(1) As Variant\na(1) = 7\nBoth = a\nDebug.Print UBound(Both)\nEnd Function\n");

        debug.Select(line => $"{line.Value}").Should().Equal("1", "7");
    }
}
