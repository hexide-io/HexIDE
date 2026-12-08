// SPDX-License-Identifier: MIT
using System.Text;
using Antlr4.Runtime.Tree;

namespace HexIDE.VbLspServer.Tests;

// VB6 SP6, native and p-code, on ANSI code page 1252. See https://github.com/hexide-io/HexIDE/pull/6612.
public class IdentifierLetterTests
{
    public static TheoryData<char> Windows1252Letters
    {
        get
        {
            var encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
            var rows = new TheoryData<char>();
            foreach (var letter in encoding.GetString(Enumerable.Range(0x80, 0x80).Select(value => (byte)value).ToArray()))
            {
                if (char.IsLetter(letter))
                    rows.Add(letter);
            }

            return rows;
        }
    }

    [Fact]
    public void ASubNamedMañanaCanBeCalled()
    {
        VbDiagnosticsProvider.GetDiagnostics("Sub Mañana()\nEnd Sub\nSub Main()\nMañana\nEnd Sub\n")
            .Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Windows1252Letters))]
    public void AWindows1252LetterMayStartAName(char letter)
    {
        var name = $"{letter}ax";
        VbDiagnosticsProvider.GetDiagnostics($"Sub Probe()\nDim {name} As Long\n{name} = 5\nDebug.Print {name}\nEnd Sub\n")
            .Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Windows1252Letters))]
    public void AWindows1252LetterMayFollowAnotherLetter(char letter)
    {
        var name = $"a{letter}x";
        VbDiagnosticsProvider.GetDiagnostics($"Sub Probe()\nDim {name} As Long\n{name} = 5\nDebug.Print {name}\nEnd Sub\n")
            .Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Windows1252Letters))]
    public void RemFollowedByAWindows1252LetterIsAnIdentifier(char letter)
    {
        var name = $"Rem{letter}x";
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(
            $"Sub Probe()\nDim {name} As Long\n{name} = 5\nDebug.Print {name}\nEnd Sub\n");
        diagnostics.Should().BeEmpty();
        // A skipped comment can produce no diagnostic while swallowing the assignment.
        Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_letStmt).Cast<VisualBasic6Parser.LetStmtContext>()
            .Should().ContainSingle().Which.implicitCallStmt_InStmt().GetText().Should().Be(name);
    }

    [Theory]
    [InlineData("Rem ñ")]
    [InlineData("Rem a remark: x = 2")]
    public void RemFollowedBySpaceStillStartsAComment(string comment)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(
            $"Sub Probe()\nDim x As Long\nx = 1\n{comment}\nEnd Sub\n");
        diagnostics.Should().BeEmpty();
        Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_letStmt).Should().ContainSingle();
    }
}
