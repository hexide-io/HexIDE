using Antlr4.Runtime.Tree;

namespace HexIDE.VbLspServer.Tests;

// Forms accepted by VB6 in https://github.com/hexide-io/HexIDE/issues/7133.
public class CorpusSyntaxTests
{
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
    public void Measured_corpus_forms_have_no_diagnostics(string statement)
    {
        VbDiagnosticsProvider.GetDiagnostics("Sub Main()\n" + statement + "\nEnd Sub\n")
            .Should().BeEmpty();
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
