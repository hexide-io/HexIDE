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

    // Oracle PRs #6957 and #6959, rounds four to seven. The measured compile errors are semantic.
    [Theory]
    [InlineData(".Dd(1) = 0.5 To 2 Step 0.5")]
    [InlineData(".Dd(1) = 1 To CLng(\"x\")")]
    [InlineData(".Ii(1) = 1 To 3")]
    [InlineData(".Ii(1) = 1 To CLng(\"x\")")]
    [InlineData(".Ii(Ix()) = 1 To 3")]
    [InlineData(".Bb(1) = 1 To 3")]
    [InlineData(".Vv(1) = 1 To 3")]
    [InlineData(".Vv(1) = 1 To CLng(\"x\")")]
    [InlineData(".Ss(1) = 1 To 3")]
    [InlineData(".Vh(1) = 1 To 3")]
    [InlineData(".X& = 1 To 3")]
    [InlineData(".A&(1) = 1 To 3")]
    [InlineData(".Col!k = 1 To 3")]
    [InlineData(".Sgl(1) = 1 To 3")]
    [InlineData(".Cur(1) = 1 To 3")]
    [InlineData(".Dat(1) = 1 To 3")]
    [InlineData(".Bol(1) = 1 To 3")]
    [InlineData(".Dd(Ix()) = 1 To 3")]
    [InlineData(".Vv(Ix()) = 1 To 3")]
    [InlineData(".X% = 1 To 3")]
    [InlineData(".A%(1) = 1 To 3")]
    [InlineData(".Arr(1) = 1 To 3")]
    [InlineData(".Arr(Ix()).X = 1 To 3")]
    [InlineData(".Vh& = 1 To 3")]
    [InlineData(".Vv&(1) = 1 To 3")]
    [InlineData(".Ii%(1) = 1 To 3")]
    [InlineData(".FSa(1) = 1 To 3")]
    [InlineData(".Oa(1) = 1 To 3")]
    public void With_relative_For_accepts_measured_counter_syntax(string header)
    {
        VbDiagnosticsProvider.GetDiagnostics($"""
            Sub Main()
                With p
                    For {header}
                    Next
                End With
            End Sub
            """).Should().BeEmpty();
    }

    // Oracle PR #6959, round eight, including names that the interpreter rejects as a different field.
    [Theory]
    [InlineData(".X", ".X")]
    [InlineData(".X", ".X", true)]
    [InlineData(".In1.X", ".In1.X")]
    [InlineData(".A(1)", ".A(1)")]
    [InlineData(".X", "p.X")]
    [InlineData(".X", "q.X")]
    [InlineData(".A(1)", ".A(2)")]
    [InlineData(".A(1)", ".A(Ix())")]
    [InlineData(".In1.X", "r.X")]
    [InlineData(".X", ".Vh")]
    [InlineData(".In1.X", ".X")]
    [InlineData(".In1.X", ".In1")]
    [InlineData(".X", "r.X")]
    [InlineData(".D", "r.D")]
    public void With_relative_For_accepts_a_name_on_Next(string counter, string next, bool nested = false)
    {
        VbDiagnosticsProvider.GetDiagnostics($"""
            Sub Main()
                With p
                    {(nested ? "With .In1" : "")}
                    For {counter} = 1 To 3
                    Next {next}
                    {(nested ? "End With" : "")}
                End With
            End Sub
            """).Should().BeEmpty();
    }
}
