using Avalonia.Headless.XUnit;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// <c>ActiveForm</c> by its bare name in the MDI form's own code, as its menu commands write it (#9026, #9027). VB6 SP6 runs each of these
/// lines: the oracle's "Me("Text1"), a form's default member".
/// </summary>
public class MDIActiveFormTests
{
    [AvaloniaTheory]
    [InlineData("ActiveForm.Caption = \"n\": Debug.Print ActiveForm.Caption", "n")]
    [InlineData("ActiveForm.Tag = \"yes\": Debug.Print ActiveForm.Tag", "yes")]
    [InlineData("ActiveForm.Text1.Text = \"c\": Debug.Print ActiveForm.Text1.Text", "c")]
    [InlineData("ActiveForm.Text1 = \"c\": Debug.Print ActiveForm.Text1", "c")]
    [InlineData("ActiveForm.Text1.SelStart = 0: Debug.Print ActiveForm.Text1.SelStart", " 0 ")]
    [InlineData("Set ActiveForm.Text1.Font = Me.ActiveForm.Font: Debug.Print TypeName(ActiveForm.Text1.Font)", "Font")]
    [InlineData("ActiveForm(\"Text1\").Text = \"x\": Debug.Print ActiveForm(\"Text1\").Text", "x")]
    [InlineData("Debug.Print ActiveForm(\"Text1\").Name", "Text1")]
    [InlineData("Debug.Print Me(0).Name & Me.Count", "mnuFile1")]
    [InlineData("Dim f As Form: Set f = Me: Debug.Print f(\"mnuFile\").Caption", "&File")]
    public void It_is_the_child_on_either_side_of_an_assignment(string line, string printed)
    {
        var run = MDIChildRuntimeTests.Run("MDIForm1.Show\nForm2.Show\nMDIForm1.Go", mdiEvents: $"Public Sub Go()\n{line}\nEnd Sub",
            mdiBlocks: "Begin VB.Menu mnuFile\nCaption = \"&File\"\nEnd", form2Blocks: "Begin VB.TextBox Text1\nEnd");

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain(printed);
    }
}
