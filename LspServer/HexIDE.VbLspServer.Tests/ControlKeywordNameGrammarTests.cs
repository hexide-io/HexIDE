using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

public class ControlKeywordNameGrammarTests
{
    [Theory]
    [InlineData("Circle")] // VB6 SP6 builds this form with no load log: https://github.com/hexide-io/HexIDE/issues/6543.
    [InlineData("Scale")] // #6543 extends the graphics keyword rule to the whole token group.
    [InlineData("PSet")]
    [InlineData("mnuRound")]
    public void MenuName_ParsesInTheFormPrefix(string name)
    {
        var source = $"""
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.Menu mnuShapes
                  Caption         =   "&Shapes"
                  Begin VB.Menu {name}
                     Caption         =   "&Round"
                  End
               End
            End
            Attribute VB_Name = "Form1"
            """ + "\n";

        VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(source).Diagnostics.Should().BeEmpty();
    }
}
