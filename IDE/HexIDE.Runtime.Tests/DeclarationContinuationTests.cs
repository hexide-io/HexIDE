using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 measurements and controls: https://github.com/hexide-io/HexIDE/issues/6603.
public class DeclarationContinuationTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("ByVal n As Long) _\nAs Long")]
    [InlineData("ByVal n As Long) _\n    As Long")]
    [InlineData("ByVal _\nn As Long) As Long")]
    public Task ContinuedFunctionRuns(string signature) => RunForm($"""
        Private Function Twice({signature}
            Twice = n * 2
        End Function

        Private Sub Form_Load()
            SaveResult CStr(Twice(21))
        End Sub
        """, "42");

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    public Task ContinuedDeclareLoadsWithoutCallingTheLibrary(string indent) => RunForm($"""
        Private Declare Function ProcId Lib "kernel32" _
        {indent}Alias "GetCurrentProcessId" () As Long

        Private Sub Form_Load()
            SaveResult "declared"
        End Sub
        """, "declared");

    [Fact]
    public async Task ContinuedCallArgumentsKeepTheirValues()
    {
        const string code = """
            Private Function Sum3(ByVal a As Long, ByVal b As Long, ByVal c As Long) As Long
                Sum3 = a + b + c
            End Function

            Private Sub Form_Load()
                SaveResult CStr(Sum3(1, _
            2, 3))
            End Sub
            """;

        await RunForm(code.ReplaceLineEndings("\n").Replace(" _\n", " "));
        var singleLine = debug.Should().ContainSingle().Subject;
        debug.Clear();
        await RunForm(code);

        AssertDebugLog([singleLine]);
    }

    [Theory]
    [InlineData("Private Function Twice(ByVal n As Long) _\nAs Long\nEnd Function")]
    [InlineData("Private Declare Function ProcId Lib \"kernel32\" _\nAlias \"GetCurrentProcessId\" () As Long")]
    [InlineData("Private Declare Function ProcId _\nLib \"kernel32\" () As Long")]
    // These rows check the grammar's whitespace handling only.
    [InlineData("Private Sub P(Optional _\nByVal n As Long = 1)\nEnd Sub")]
    [InlineData("Private Sub P( _\nOptional ByVal n As Long = 1)\nEnd Sub")]
    [InlineData("Private Sub P()\nIf (True) _\nThen\nEnd If\nEnd Sub")]
    public void ContinuationBeforeAKeywordParses(string code)
    {
        var parse = () => new SyntaxChecker().Run(code);

        parse.Should().NotThrow();
    }

    private async Task RunForm(string code, string expected)
    {
        await RunForm(code);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    private async Task RunForm(string code)
    {
        var form = new VBWindowContext(new MockStdLib(debug));
        form.SetCode(code + "\n" + """
            Private Sub SaveResult(ByVal result As String)
                Debug.Print result
            End Sub
            """, "Form1");
        (await form.StartAsync()).Should().BeTrue();
    }
}
