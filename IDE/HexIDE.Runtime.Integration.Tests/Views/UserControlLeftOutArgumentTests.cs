using System.Linq;
using Avalonia.Headless.XUnit;

namespace HexIDE.Runtime.Integration.Tests.Views;

public partial class UserControlKeyTests
{
    // Of a placed UserControl's Move and ZOrder, which are the form's, no argument may be one left out further up. VB6 SP6, native and p-code (#7995).
    [AvaloniaTheory]
    [InlineData("Move 0, v")]
    [InlineData("ZOrder v")]
    [InlineData("TabStop = v")]
    public void An_argument_left_out_further_up(string statement)
    {
        using var run = new Run("", blocks: Block("P.Dial", "Uc1", 0), controlCode: "", formCode: $"""
            Private Sub Form_Load()
                T
                T CVErr(5)
            End Sub
            Private Sub T(Optional v)
                On Error Resume Next
                Uc1.{statement}
                Debug.Print CStr(Err.Number)
            End Sub
            """);

        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("13", "13");
    }
}
