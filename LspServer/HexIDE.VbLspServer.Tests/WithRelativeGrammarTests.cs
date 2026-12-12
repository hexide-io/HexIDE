using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

public class WithRelativeGrammarTests
{
    // VB6 SP6 /make and run, https://github.com/hexide-io/HexIDE/issues/6604.
    [Theory]
    [InlineData("For .X = 1 To 3\n        total = total + .X\n    Next")]
    [InlineData(".Picture1.Move .Text1.Left, .Text1.Top + 400")]
    [InlineData("!Text1.Text = \"bang\"")]
    public void With_relative_statements_have_no_syntax_diagnostic(string statement)
    {
        VbDiagnosticsProvider.GetDiagnostics($"""
            Private Sub Form_Load()
                With Me
                    {statement}
                End With
            End Sub
            """).Should().BeEmpty();
    }

    // With-relative counter syntax in https://github.com/hexide-io/HexIDE/issues/6804.
    [Theory]
    [InlineData(".A(1)")]
    [InlineData(".In1.X")]
    [InlineData(".Arr(2).X")]
    public void With_relative_For_accepts_a_member_chain(string counter)
    {
        VbDiagnosticsProvider.GetDiagnostics($"""
            Sub Main()
                With p
                    For {counter} = 1 To 3
                    Next
                End With
            End Sub
            """).Should().BeEmpty();
    }
}
