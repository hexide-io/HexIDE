using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

// VB6 SP6 measurements: https://github.com/hexide-io/HexIDE/issues/6603.
public class DeclarationContinuationGrammarTests
{
    [Theory]
    [InlineData("Private Function Twice(ByVal n As Long) _\nAs Long\nEnd Function")]
    [InlineData("Private Declare Function ProcId Lib \"kernel32\" _\nAlias \"GetCurrentProcessId\" () As Long")]
    public void ContinuedDeclarationProducesNoDiagnostic(string code)
    {
        VbDiagnosticsProvider.GetDiagnostics(code).Should().BeEmpty();
    }

    // Preserve HexIDE's existing parse of qualified names and explicit member calls.
    [Theory]
    [InlineData("Dim items As VBA _\n.Collection")]
    [InlineData("Dim items As VBA. _\nCollection")]
    [InlineData("Call items _\n.Add(3)")]
    public void ContinuedMemberSeparatorKeepsItsParse(string statement)
    {
        VbDiagnosticsProvider.GetDiagnostics($"Sub Main()\n{statement}\nEnd Sub").Should().BeEmpty();
    }
}
