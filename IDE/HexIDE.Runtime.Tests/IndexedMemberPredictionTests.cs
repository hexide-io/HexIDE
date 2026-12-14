using Antlr4.Runtime.Atn;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A member name with <c>(</c> right after it is the member's call or index (#6961). SLL predicts without the caller's
/// context, so where a later operator kept the bare-member reading alive it took that reading, and the whole module was
/// parsed again in LL before F5 could start. <c>UdtArrayTests</c> runs ReDim of a member array, where the member stays bare.
/// </summary>
public class IndexedMemberPredictionTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("x = f(a.b(i), g(1) + 1)")]
    [InlineData("x = f(a.b(i), g + 1)")]
    [InlineData("x = f(a.b(i), g(a.b(i)) + 1)")]
    [InlineData("cnt = Val(Mid$(Lst.List(i), InStr(Lst.List(i), \":\") + 1))")]
    [InlineData("If Len(Trim$(Text0.Text)) = 0 Or InStr(1, UCase$(txt.Text), \"X0\") > 0 And Not obj.Items(i).Visible Then\n        cnt = cnt + 1\n    End If")]
    [InlineData("ReDim a.b(5)")]
    [InlineData("ReDim Preserve a.b(1 To n)")]
    [InlineData("With a\n        ReDim .b(5)\n    End With")]
    public void The_module_parses_on_the_SLL_path(string statement)
    {
        var vb = new BasicInterpreter(new MockStdLib(debug, written, dialogs), context, new ExecutionEnvironment(),
            "Sub X1()\n    " + statement + "\nEnd Sub\n");

        vb.ModuleParsePredictionMode.Should().Be(PredictionMode.SLL);
    }
}
