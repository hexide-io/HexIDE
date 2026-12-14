using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class ControlKeywordNameTests
{
    // VB6 SP6 builds this form with no load log: https://github.com/hexide-io/HexIDE/issues/6543.
    internal const string FormWithCircleMenu = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.Menu mnuShapes
              Caption         =   "&Shapes"
              Begin VB.Menu Circle
                 Caption         =   "&Round"
              End
           End
        End
        Attribute VB_Name = "Form1"
        """;

    [Theory]
    [InlineData("Circle")]
    [InlineData("Scale")] // #6543 extends the graphics keyword rule to the whole token group.
    [InlineData("PSet")]
    [InlineData("mnuRound")]
    public void MenuName_ParsesInTheFormPrefix(string name)
    {
        var source = FormWithCircleMenu.Replace("VB.Menu Circle", $"VB.Menu {name}") + "\n";
        new SyntaxChecker().Run(source);
    }
}
