using Avalonia.Headless.XUnit;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A control with no property lines runs with its defaults, as VB6 SP6 has it, native and p-code (#8275):
/// docs/vb6-fidelity-oracle/a-control-block-with-no-lines.md.
/// </summary>
public class EmptyControlBlockTests
{
    [AvaloniaTheory]
    [InlineData("Begin VB.Timer Timer1\nEnd", "1 Timer1")]
    [InlineData("Begin VB.Label Label1\nEnd", "1 Label1")]
    [InlineData("Begin VB.TextBox Text1\nEnd", "1 Text1")]
    [InlineData("Begin VB.Frame Frame1\nBegin VB.Label Label1\nEnd\nEnd", "2 Frame1 Label1")]
    [InlineData("Begin VB.Label Label1\n\nEnd", "1 Label1")]
    [InlineData("Begin VB.Label Label1\n'nothing\nEnd", "1 Label1")]
    public void It_is_on_the_running_form(string blocks, string expected)
    {
        var run = MDIChildRuntimeTests.Run("Load Form1\nForm1.Go", blocks, ordinaryForm: true,
            form1Events: "Public Sub Go()\nDim c, s\ns = Controls.Count\nFor Each c In Controls\ns = s & \" \" & c.Name\nNext\nDebug.Print \">\" & s\nEnd Sub\n");

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith('>')).Should().Equal(">" + expected);
    }
}
