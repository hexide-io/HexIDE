using Avalonia.Headless.XUnit;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// ReDim of a Variant that holds a control, and of an untyped parameter given one (#7913): it's sized, and the control goes on being
/// one (measured). A parameter given the control itself is #8106.
/// </summary>
public class RedimOfAControlParameterTests
{
    [AvaloniaTheory]
    [InlineData("Dim v\nSet v = Text1\nP v")]
    [InlineData("Dim v\nSet v = Text1\nReDim v(3)\nDebug.Print \">\" & TypeName(v)")]
    public void Is_sized(string call)
    {
        var run = MDIChildRuntimeTests.Run("Load Form1\nForm1.Go", """
            Begin VB.TextBox Text1
               Height = 300
               Text = "still"
               Width = 900
            End
            """, ordinaryForm: true, form1Events: $"""
            Private Sub P(a)
            ReDim a(3)
            Debug.Print ">" & TypeName(a)
            End Sub
            Public Sub Go()
            {call}
            Debug.Print ">" & Text1.Text
            End Sub

            """);

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith('>')).Should().Equal(">Variant()", ">still");
    }
}
