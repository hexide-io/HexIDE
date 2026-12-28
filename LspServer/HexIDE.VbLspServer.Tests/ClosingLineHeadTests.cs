using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

/// <summary>A number or a label at the head of a block's closing line, or a number alone above it, is no mistake (#8739): VB6 SP6 compiles each of these.</summary>
public class ClosingLineHeadTests
{
    [Theory]
    [InlineData("For g = 1 To 3\nr = r & g\n{0}Next")]
    [InlineData("For g = 1 To 3\nr = r & g\n{0}Next g")]
    [InlineData("Do\nn = n + 1\n{0}Loop Until n = 3")]
    [InlineData("Do While n < 3\nn = n + 1\n{0}Loop")]
    [InlineData("While n < 3\nn = n + 1\n{0}Wend")]
    [InlineData("If n = 0 Then\nr = \"a\"\n{0}End If")]
    [InlineData("If n = 0 Then\nr = \"a\"\n{0}Else\nr = \"b\"\nEnd If")]
    [InlineData("If n = 0 Then\nr = \"a\"\n{0}ElseIf n = 1 Then\nr = \"b\"\nEnd If")]
    [InlineData("Select Case n\nCase 0\nr = \"a\"\n{0}Case 2\nr = \"b\"\nEnd Select")]
    [InlineData("Select Case n\nCase 0\nr = \"a\"\n{0}End Select")]
    [InlineData("With o\nr = \"a\"\n{0}End With")]
    public void It_has_no_diagnostic(string lines)
    {
        foreach (var head in new[] { "10 ", "10: ", "10\n", "10:\n", "Skip: ", "10 Skip: ", "10\nSkip: " })
            VbDiagnosticsProvider.GetDiagnostics($"Sub P()\nDim r As String, g As Integer, n As Integer, o As New Collection\n{lines.Replace("{0}", head)}\nEnd Sub\n")
                .Should().BeEmpty("VB6 compiles it with {0} there", head);
    }
}
