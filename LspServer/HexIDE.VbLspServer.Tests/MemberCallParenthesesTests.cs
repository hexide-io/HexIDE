using Antlr4.Runtime.Tree;
using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

public class MemberCallParenthesesTests
{
    [Theory]
    [InlineData("Form2.Show(0)", "(0)")]
    [InlineData("Text1.Move(100)", "(100)")]
    [InlineData("Form2.Show (0)", "(0)")]
    [InlineData("Text1.Move 100", "100")]
    public void Member_statement_keeps_its_argument_expression(string statement, string argument)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree($"Sub Test()\n{statement}\nEnd Sub\n");
        diagnostics.Should().BeEmpty();
        var call = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_iCS_B_MemberProcedureCall)
            .Cast<VisualBasic6Parser.ICS_B_MemberProcedureCallContext>().Should().ContainSingle().Subject;
        call.argsCall().argCall().Should().ContainSingle().Which.valueStmt().GetText()
            .Should().Be(argument);
    }

    // All four forms build in VB6 SP6, native and p-code. https://github.com/hexide-io/HexIDE/issues/5832
    [Theory]
    [InlineData("Module2.Foo", ".Objs(0).Value")]
    [InlineData("Foo", ".Items(0)")]
    [InlineData("Module2.Foo", ".Items(0)")]
    [InlineData("Foo", ".Objs(0).Value")]
    public void Statement_call_keeps_its_With_relative_argument(string callee, string argument)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree($"""
            Sub Test()
                With x
                    {callee} {argument}, 1
                End With
            End Sub
            """);
        diagnostics.Should().BeEmpty();
        var statement = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_implicitCallStmt_InBlock)
            .Cast<VisualBasic6Parser.ImplicitCallStmt_InBlockContext>().Should().ContainSingle().Subject;

        VisualBasic6Parser.ArgsCallContext args;
        if (callee == "Module2.Foo")
        {
            var call = statement.iCS_B_MemberProcedureCall();
            call.Should().NotBeNull();
            call.implicitCallStmt_InStmt().GetText().Should().Be("Module2");
            call.ambiguousIdentifier().GetText().Should().Be("Foo");
            args = call.argsCall();
        }
        else
        {
            var call = statement.iCS_B_ProcedureCall();
            call.Should().NotBeNull();
            call.certainIdentifier().GetText().Should().Be("Foo");
            args = call.argsCall();
        }

        args.argCall().Select(arg => arg.GetText()).Should().Equal(argument, "1");
    }
}
