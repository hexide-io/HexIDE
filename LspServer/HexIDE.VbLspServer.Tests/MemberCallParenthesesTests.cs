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

    // Measured on VB6 SP6 in native code and p-code. https://github.com/hexide-io/HexIDE/issues/5866
    [Theory]
    [InlineData("Module2.Bar .Objs(0).Value", "Module2", "Bar", ".Objs(0).Value")]
    [InlineData("Module2.Bar .Objs(0).Child.X", "Module2", "Bar", ".Objs(0).Child.X")]
    [InlineData("Module2.Foo .Objs(0).Child.X, 1", "Module2", "Foo", ".Objs(0).Child.X", "1")]
    [InlineData("Module2.Bar .Objs(0).Value ' a comment", "Module2", "Bar", ".Objs(0).Value")]
    [InlineData("Module2.Bar .Objs(0).Value: Module2.Bar 9", "Module2", "Bar", ".Objs(0).Value", null, "9")]
    [InlineData("Bar .Objs(0).Child.X", null, "Bar", ".Objs(0).Child.X")]
    [InlineData("Bar .Objs(0).Value", null, "Bar", ".Objs(0).Value")]
    [InlineData("Module2.Foo .Objs(0).Value, 1", "Module2", "Foo", ".Objs(0).Value", "1")]
    [InlineData("Module2.Bar .Items(0)", "Module2", "Bar", ".Items(0)")]
    [InlineData("Module2.Bar .Objs(0).Child.Items(1)", "Module2", "Bar", ".Objs(0).Child.Items(1)")]
    [InlineData("Module2.Foo .Objs(0).Child.Items(1), 1", "Module2", "Foo", ".Objs(0).Child.Items(1)", "1")]
    [InlineData("Module2.Bar .Objs(0).Fn(2)", "Module2", "Bar", ".Objs(0).Fn(2)")]
    [InlineData("Module2.Bar .Objs(0).Value + 1", "Module2", "Bar", ".Objs(0).Value + 1")]
    [InlineData("Module2.Bar .Objs(0).Value = 7", "Module2", "Bar", ".Objs(0).Value = 7")]
    [InlineData("y.Child.M .Objs(0).Value", "y.Child", "M", ".Objs(0).Value")]
    [InlineData("P.Module2.Bar .Objs(0).Value", "P.Module2", "Bar", ".Objs(0).Value")]
    [InlineData("Module2.Bar (.Objs(0).Value)", "Module2", "Bar", "(.Objs(0).Value)")]
    [InlineData("y.M .Objs(0).Value", "y", "M", ".Objs(0).Value")]
    public void Statement_call_keeps_single_and_longer_With_relative_arguments(string statement, string? receiver,
        string name, string argument, string? secondArgument = null, string? followingArgument = null)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree($"""
            Sub Test()
                With x
                    {statement}
                End With
            End Sub
            """);
        diagnostics.Should().BeEmpty();
        var statements = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_implicitCallStmt_InBlock)
            .Cast<VisualBasic6Parser.ImplicitCallStmt_InBlockContext>().ToArray();
        statements.Should().HaveCount(followingArgument == null ? 1 : 2);

        VisualBasic6Parser.ArgsCallContext args;
        if (receiver != null)
        {
            args = AssertQualifiedCall(statements[0], receiver, name);
        }
        else
        {
            var call = statements[0].iCS_B_ProcedureCall();
            call.Should().NotBeNull();
            call.certainIdentifier().GetText().Should().Be(name);
            args = call.argsCall();
        }

        string[] expected = secondArgument == null ? [argument] : [argument, secondArgument];
        args.argCall().Select(arg => arg.GetText()).Should().Equal(expected);

        if (followingArgument != null)
        {
            var followingArgs = AssertQualifiedCall(statements[1], "Module2", "Bar");
            followingArgs.argCall().Select(arg => arg.GetText()).Should().Equal(followingArgument);
        }
    }

    [Fact]
    public void Explicit_member_call_keeps_its_With_relative_argument()
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree("""
            Sub Test()
                With x
                    Call Module2.Bar(.Objs(0).Value)
                End With
            End Sub
            """);
        diagnostics.Should().BeEmpty();
        var call = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_eCS_MemberProcedureCall)
            .Cast<VisualBasic6Parser.ECS_MemberProcedureCallContext>().Should().ContainSingle().Subject;
        call.implicitCallStmt_InStmt().GetText().Should().Be("Module2");
        call.ambiguousIdentifier().GetText().Should().Be("Bar");
        call.argsCall().argCall().Select(arg => arg.GetText()).Should().Equal(".Objs(0).Value");
    }

    private static VisualBasic6Parser.ArgsCallContext AssertQualifiedCall(
        VisualBasic6Parser.ImplicitCallStmt_InBlockContext statement, string receiver, string name)
    {
        var call = statement.iCS_B_MemberProcedureCall();
        call.Should().NotBeNull();
        call.implicitCallStmt_InStmt().GetText().Should().Be(receiver);
        call.ambiguousIdentifier().GetText().Should().Be(name);
        return call.argsCall();
    }
}
