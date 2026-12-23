using Antlr4.Runtime.Tree;

namespace HexIDE.VbLspServer.Tests;

// Forms accepted by VB6 in https://github.com/hexide-io/HexIDE/issues/7133.
public class CorpusSyntaxTests
{
    // VB6 SP6 native and p-code measurements: https://github.com/hexide-io/HexIDE/pull/7206
    [Theory]
    [InlineData("DoEvents%", "DoEvents", "%", "")]
    [InlineData("Chr$ (13) + Chr$(10)", "Chr", "$", "(13) + Chr$(10)")]
    [InlineData("If a = 0 Then Chr$ (13) + Chr$(10)", "Chr", "$", "(13) + Chr$(10)")]
    [InlineData("If a = 1 Then\nChr$ (13) + Chr$(10)\nElse\nDebug.Print 1\nEnd If", "Chr", "$", "(13) + Chr$(10)")]
    [InlineData("If a = 0 Then\nIf a = 1 Then Chr$ (13) + Chr$(10)\nElse\nDebug.Print 1\nEnd If", "Chr", "$", "(13) + Chr$(10)")]
    [InlineData("Show (13) + Chr$(10)", "Show", "", "(13) + Chr$(10)")]
    public void Calls_keep_the_whole_argument_expression(string statement, string name, string hint, string argument)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree("Sub Main()\n" + statement + "\nEnd Sub\n");
        diagnostics.Should().BeEmpty();
        var call = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_iCS_B_ProcedureCall)
            .Cast<VisualBasic6Parser.ICS_B_ProcedureCallContext>().Single();
        call.certainIdentifier().GetText().Should().Be(name);
        Trees.FindAllRuleNodes(call, VisualBasic6Parser.RULE_typeHint)
            .OfType<VisualBasic6Parser.TypeHintContext>()
            .Where(node => node.Parent == call).Select(node => node.GetText())
            .Should().Equal(hint.Length == 0 ? [] : [hint]);
        var arguments = call.argsCall()?.argCall() ?? [];
        arguments.Select(arg => arg.valueStmt().GetText())
            .Should().Equal(argument.Length == 0 ? [] : [argument]);
    }

    [Theory]
    [InlineData("Debug.Print c![a-b]", "[a-b]")]
    [InlineData("Debug.Print c![a.b]", "[a.b]")]
    [InlineData("Debug.Print c![a b]", "[a b]")]
    [InlineData("With c\nDebug.Print ![a-b]\nEnd With", "[a-b]")]
    [InlineData("With c\nDebug.Print ![a.b]\nEnd With", "[a.b]")]
    [InlineData("Debug.Print c _\n    ! _\n    [a-b]", "[a-b]")]
    [InlineData("Debug.Print c![a\tb]", "[a\tb]")] // b8 builds in VB6 SP6: https://github.com/hexide-io/HexIDE/pull/7682
    public void Bang_keeps_the_whole_bracketed_key(string statement, string key)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree("Sub Main()\n" + statement + "\nEnd Sub\n");
        diagnostics.Should().BeEmpty();
        var bang = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_dictionaryCallStmt)
            .Cast<VisualBasic6Parser.DictionaryCallStmtContext>().Single();
        bang.ambiguousIdentifier().GetText().Should().Be(key);
    }

    [Theory]
    [InlineData("Open f For Binary As #t.n")]
    [InlineData("Put #t.n, 1, b")]
    [InlineData("Get #t.n, 1, b")]
    [InlineData("Close #t.n")]
    [InlineData("Input #t.n, field")]
    [InlineData("Line Input #t.n, line")]
    [InlineData("Lock #t.n, 1")]
    [InlineData("Print #t.n, \"abc\"")]
    [InlineData("Seek #t.n, 1")]
    [InlineData("Unlock #t.n, 1")]
    [InlineData("Width #t.n, 5")]
    [InlineData("Write #t.n, \"abc\"")]
    public void File_statements_keep_the_whole_Type_member_file_number(string statement)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree("Sub Main()\n" + statement + "\nEnd Sub\n");
        diagnostics.Should().BeEmpty();
        var number = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_fileNumber)
            .Cast<VisualBasic6Parser.FileNumberContext>().Single();
        number.GetText().Should().Be("#t.n");
    }

    [Fact]
    public void Print_keeps_bare_array_and_Type_file_numbers_out_of_its_output_lists()
    {
        const string source = """
            Sub Main()
                Print #f, "bare"
                Print #arr(0), "array"
                Print #t.n, "member"
            End Sub
            """;
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(source);
        diagnostics.Should().BeEmpty();
        Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_fileNumber).Select(node => node.GetText())
            .Should().Equal("#f", "#arr(0)", "#t.n");
        Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_outputList).Select(node => node.GetText())
            .Should().Equal("\"bare\"", "\"array\"", "\"member\"");
    }

    [Theory]
    [InlineData("For t.n = 1 To 3\nNext", "t.n")]
    [InlineData("For i = 1 To 3\nNext i", "i")]
    [InlineData("With t\nFor .n = 1 To 3\nNext\nEnd With", ".n")]
    public void For_keeps_the_counter_separate_from_its_bounds(string statement, string counter)
    {
        var source = "Sub Main()\n" + statement + "\nEnd Sub\n";
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(source);
        diagnostics.Should().BeEmpty();
        var loop = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_forNextStmt)
            .Cast<VisualBasic6Parser.ForNextStmtContext>().Single();
        loop.GetChild(2).GetText().Should().Be(counter);
        loop.valueStmt().Select(bound => bound.GetText()).Should().Equal("1", "3");
        VbInlayHintProvider.GetHints(tree, source).Select(hint => hint.Label).Should().Contain("' For " + counter);
    }

    // VB6 SP6 native and p-code measurements, 2026-12-16: https://github.com/hexide-io/HexIDE/pull/7224
    [Fact]
    public void A_matching_qualified_member_after_Next_has_no_diagnostics()
    {
        VbDiagnosticsProvider.GetDiagnostics("""
            Sub Main()
                For t.n = 1 To 3
                Next t.n
            End Sub
            """).Should().BeEmpty();
    }

    [Theory]
    [InlineData("Debug.Print rs![Two Words]")]
    [InlineData("x = rs![Item #]")]
    [InlineData("With rs\nx = ![Two Words]\nEnd With")]
    [InlineData("Open f For Binary As #arr(0)")]
    [InlineData("Get #arr(0), , b")]
    [InlineData("Close #h(0), #h(1)")]
    [InlineData("Input #h(1), field, n")]
    [InlineData("Line Input #h(1), line")]
    [InlineData("Lock #h(0), 1")]
    [InlineData("Put #h(0), 1, b")]
    [InlineData("Seek #h(1), 1")]
    [InlineData("Unlock #h(0), 1")]
    [InlineData("Width #h(0), 5")]
    [InlineData("Write #h(0), \"abcdefghij\", 123")]
    [InlineData("Open f For Binary As #propertyHolder.n")]
    [InlineData("Open f For Binary As #fieldHolder.n")]
    [InlineData("Open f For Binary As #t.MaxLength")]
    [InlineData("With t\nOpen f For Binary As #.n\nEnd With")]
    [InlineData("Open f For Binary As #t.i.n")]
    [InlineData("Debug.Print c![a+b]")]
    [InlineData("Debug.Print c![a/b]")]
    [InlineData("Debug.Print c![a*b]")]
    [InlineData("Debug.Print c![a\\b]")]
    [InlineData("Debug.Print c![a^b]")]
    [InlineData("Debug.Print c![a&b]")]
    [InlineData("Debug.Print c![a=b]")]
    [InlineData("Debug.Print c![a<b]")]
    [InlineData("Debug.Print c![a>b]")]
    [InlineData("Debug.Print c![a,b]")]
    [InlineData("Debug.Print c![a;b]")]
    [InlineData("Debug.Print c![a(b]")]
    [InlineData("Debug.Print c![a)b]")]
    [InlineData("Debug.Print c![a!b]")]
    [InlineData("Debug.Print c![a$b]")]
    [InlineData("Debug.Print c![a%b]")]
    [InlineData("Debug.Print c![a@b]")]
    [InlineData("Debug.Print c![a{b]")]
    [InlineData("Debug.Print c![a}b]")]
    [InlineData("Debug.Print c![a:b]")]
    [InlineData("With c\nDebug.Print ![a/b]\nEnd With")]
    // #7225: VB6 SP6 native and p-code measurements for direct reads: https://github.com/hexide-io/HexIDE/pull/7224
    [InlineData("Debug.Print c![a'b]")]
    [InlineData("Debug.Print c![a\"b]")]
    [InlineData("Debug.Print c![a?b]")]
    [InlineData("Debug.Print c![a`b]")]
    [InlineData("Debug.Print c![a|b]")]
    [InlineData("Debug.Print c![a~b]")]
    [InlineData("With c\nDebug.Print ![a'b]\nEnd With")]
    [InlineData("With c\nDebug.Print ![a\"b]\nEnd With")]
    [InlineData("With c\nDebug.Print ![a?b]\nEnd With")]
    [InlineData("With c\nDebug.Print ![a`b]\nEnd With")]
    [InlineData("With c\nDebug.Print ![a|b]\nEnd With")]
    [InlineData("With c\nDebug.Print ![a~b]\nEnd With")]
    public void Measured_corpus_forms_have_no_diagnostics(string statement)
    {
        VbDiagnosticsProvider.GetDiagnostics("Sub Main()\n" + statement + "\nEnd Sub\n")
            .Should().BeEmpty();
    }

    [Fact]
    public void An_opening_bracket_inside_a_bang_key_has_a_syntax_diagnostic()
    {
        VbDiagnosticsProvider.GetDiagnostics("""
            Sub Main()
                Debug.Print c![a[b]
            End Sub
            """).Should().ContainSingle(diagnostic => diagnostic.Severity == 1 && diagnostic.Range.Start.Line == 1);
    }

    // VB6 SP6 native and p-code, b6 and b7: https://github.com/hexide-io/HexIDE/pull/7682
    [Theory]
    [InlineData("a\"]\"b")]
    [InlineData("a]b")]
    public void A_closing_bracket_ends_the_bang_key(string key)
    {
        VbDiagnosticsProvider.GetDiagnostics($"Sub Main()\n    Debug.Print c![{key}]\nEnd Sub\n")
            .Should().Contain(diagnostic => diagnostic.Severity == 1 && diagnostic.Range.Start.Line == 1);
    }

    [Fact]
    public void A_bracketed_Enum_member_keeps_its_punctuation()
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree("""
            Public Enum Options
                [a!b] = 1
            End Enum
            """);
        diagnostics.Should().BeEmpty();
        var member = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_enumerationStmt_Constant)
            .Cast<VisualBasic6Parser.EnumerationStmt_ConstantContext>().Single();
        member.ambiguousIdentifier().GetText().Should().Be("[a!b]");
    }

    [Fact]
    public void Print_keeps_the_array_file_number_out_of_its_output_list()
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(
            """
            Sub Main()
                Print #h(0), "ab"; "cd"; "ef"
            End Sub
            """);
        diagnostics.Should().BeEmpty();
        var list = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_outputList)
            .Cast<VisualBasic6Parser.OutputListContext>().Single();
        list.outputList_Expression().Select(item => item.GetText())
            .Should().Equal("\"ab\"", "\"cd\"", "\"ef\"");
    }

    [Theory]
    [InlineData("""
        Dim h(1) As Integer, line As String, field As String, n As Integer
        h(0) = 7
        h(1) = 8
        Open f For Output As #h(0)
        Width #h(0), 5
        Print #h(0), "ab"; "cd"; "ef"
        Write #h(0), "abcdefghij", 123
        Close #h(0)
        Open f For Input As #h(1)
        Line Input #h(1), line
        Debug.Print line
        Line Input #h(1), line
        Debug.Print line
        Input #h(1), field, n
        Debug.Print field
        Debug.Print n
        Seek #h(1), 1
        Line Input #h(1), line
        Debug.Print line
        Close #h(1)
        """)]
    [InlineData("""
        Dim h(0) As Integer, b As Byte
        h(0) = 7
        Open f For Binary As #h(0)
        b = 42
        Put #h(0), 1, b
        Get #h(0), 1, b
        Debug.Print b
        Close #h(0)
        """)]
    public void Programs_using_array_file_numbers_have_no_diagnostics(string body)
    {
        VbDiagnosticsProvider.GetDiagnostics("Sub Main()\n" + body + "\nEnd Sub\n")
            .Should().BeEmpty();
    }
}
