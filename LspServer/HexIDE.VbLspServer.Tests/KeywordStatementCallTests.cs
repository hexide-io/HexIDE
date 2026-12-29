using Antlr4.Runtime.Tree;
using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

// VB6 SP6 /make and run measurements: https://github.com/hexide-io/HexIDE/issues/6602.
public class KeywordStatementCallTests
{
    private const string FormHeader = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption = "Form1"
        End
        Attribute VB_Name = "Form1"

        """;

    [Theory]
    [InlineData("Private Sub Access()\nEnd Sub\n", "Access")]
    [InlineData("", "Text \"text ran\"")]
    [InlineData("Private Sub Beep(ByVal Hz As Long, ByVal Ms As Long)\nEnd Sub\n", "Beep 440, 50")]
    [InlineData("Private Declare Function Beep Lib \"kernel32\" (ByVal Freq As Long, ByVal Ms As Long) As Long\n", "Beep 440, 50")]
    public void KeywordWithAProcedure_ParsesAsAnOrdinaryCall(string declaration, string statement)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(
            declaration + $"Private Sub Form_Load()\n    {statement}\nEnd Sub\n");
        diagnostics.Should().BeEmpty();
        tree.Should().NotBeNull();
        Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_iCS_B_ProcedureCall).Should().ContainSingle();
    }

    // Names of VB6's libraries that a program may give a procedure of its own (#8845). With the arguments that VB6's own statement takes, a line keeps its rule.
    [Theory]
    [InlineData("AppActivate", "1, 2")]
    [InlineData("Beep", "")]
    [InlineData("ChDir", "1")]
    [InlineData("ChDrive", "1")]
    [InlineData("DeleteSetting", "1, 2, 3")]
    [InlineData("FileCopy", "1, 2")]
    [InlineData("Kill", "1")]
    [InlineData("Load", "1")]
    [InlineData("MkDir", "1")]
    [InlineData("Randomize", "1")]
    [InlineData("Reset", "")]
    [InlineData("RmDir", "1")]
    [InlineData("SavePicture", "1, 2")]
    [InlineData("SaveSetting", "1, 2, 3, 4")]
    [InlineData("SendKeys", "1, 2")]
    [InlineData("SetAttr", "1, 2")]
    [InlineData("Unload", "1")]
    public void A_library_statements_name_with_other_arguments_is_a_call(string name, string its)
    {
        foreach (var (arguments, calls) in new[] { (its, 0), ("1, 2, 3, 4, 5", 1), ("1, , 3", 1), (name is "Beep" or "Reset" or "Randomize" ? "b:=2, a:=1" : "", 1) })
        {
            var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree($"Sub {name}(Optional a, Optional b, Optional c)\nEnd Sub\nSub Main()\n{name} {arguments}\nIf True Then {name} {arguments}\nEnd Sub\n");
            diagnostics.Should().BeEmpty(arguments);
            tree.Should().NotBeNull();
            Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_iCS_B_ProcedureCall).Should().HaveCount(calls * 2, arguments);
        }
    }

    [Fact]
    public void BeginLabelAndTarget_KeepTheFormHeader()
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(FormHeader + """
            Private Sub Form_Load()
                Dim n As Integer
            Begin:
                n = n + 1
                If n < 3 Then GoTo Begin
            End Sub
            """);
        diagnostics.Should().BeEmpty();
        tree.Should().NotBeNull();
        Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_lineLabel).Should().ContainSingle().Which.GetText().Should().Be("Begin:");
        Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_goToStmt).Cast<VisualBasic6Parser.GoToStmtContext>()
            .Should().ContainSingle().Which.valueStmt().GetText().Should().Be("Begin");
    }

    [Fact]
    public void BeginFormHeader_KeepsItsRule() =>
        AssertRule(FormHeader, VisualBasic6Parser.RULE_controlProperties, "Begin VB.Form Form1\nCaption = \"Form1\"\nEnd");

    [Theory]
    [InlineData("Open \"input.txt\" For Input Access Read As #1", VisualBasic6Parser.RULE_openStmt)]
    [InlineData("Line Input #1, s", VisualBasic6Parser.RULE_lineInputStmt)]
    [InlineData("Error 7", VisualBasic6Parser.RULE_errorStmt)]
    [InlineData("Print #1, s", VisualBasic6Parser.RULE_printStmt)]
    [InlineData("Beep", VisualBasic6Parser.RULE_beepStmt)]
    public void ExistingStatement_KeepsItsRule(string statement, int rule)
    {
        AssertRule("Option Compare Text\nSub Main()\n" + statement + "\nEnd Sub\n",
            rule, statement, VisualBasic6Parser.RULE_moduleOption);
    }

    [Theory]
    [InlineData("$")]
    [InlineData("")]
    public void RaiseEvent_ParsesWithOrWithoutTheMeasuredSuffix(string suffix)
    {
        var statement = $"RaiseEvent Error{suffix}(7)";
        AssertRule("Public Event Error(ByVal Number As Long)\nPublic Sub Fire()\n" + statement + "\nEnd Sub\n",
            VisualBasic6Parser.RULE_raiseEventStmt, statement);
    }

    private static void AssertRule(string code, int rule, string text, int? additionalRule = null)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(code);
        diagnostics.Should().BeEmpty();
        tree.Should().NotBeNull();
        static string WithoutSpaces(string source) => source.Replace(" ", "").ReplaceLineEndings("");
        WithoutSpaces(Trees.FindAllRuleNodes(tree!, rule).Should().ContainSingle().Subject.GetText())
            .Should().Be(WithoutSpaces(text));
        if (additionalRule is { } expected)
            Trees.FindAllRuleNodes(tree!, expected).Should().ContainSingle();
    }

    // At a line's start and with a colon they're labels in VB6, all but Randomize (#8845).
    [Theory]
    [InlineData("AppActivate", 1)]
    [InlineData("Beep", 1)]
    [InlineData("ChDir", 1)]
    [InlineData("ChDrive", 1)]
    [InlineData("DeleteSetting", 1)]
    [InlineData("FileCopy", 1)]
    [InlineData("Kill", 1)]
    [InlineData("Load", 1)]
    [InlineData("MkDir", 1)]
    [InlineData("Randomize", 0)]
    [InlineData("Reset", 1)]
    [InlineData("RmDir", 1)]
    [InlineData("SavePicture", 1)]
    [InlineData("SaveSetting", 1)]
    [InlineData("SendKeys", 1)]
    [InlineData("SetAttr", 1)]
    [InlineData("Unload", 1)]
    public void A_library_statements_name_with_a_colon_is_a_label(string name, int labels)
    {
        foreach (var body in new[] { $"{name}:\nx = 1", $"{name}: x = 1" })
        {
            var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree($"Sub Main()\nGoTo {name}\n{body}\nEnd Sub\n");
            diagnostics.Should().BeEmpty(body);
            Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_lineLabel).Should().HaveCount(labels, body);
        }
    }
}
