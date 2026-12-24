using HexIDE.Integration.Tests;
using static HexIDE.Runtime.Integration.Tests.Views.PictureThroughAFormTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A picture given to a control without <c>Set</c> (#7928): VB6 SP6, native and p-code, in
/// docs/vb6-fidelity-oracle/a-picture-assigned-without-set.md.
/// </summary>
public class PictureWithoutSetTests
{
    private static MDIChildRuntimeTests.Result InForm(string statements, string form = "") =>
        Run(statements.Replace("B$", PictureFile("x24.bmp")).Replace("I$", PictureFile("x.ico")), inForm: true, form: form);

    public static TheoryData<string, string> EveryName
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var control in new[] { "Picture1", "Image1" })
            {
                foreach (var form in new[] { "", "Me.", "Form1.", "f." })
                    data.Add(control, $"Dim f As Form1\nSet f = Me\n{form}{control}.Picture = B$");
                data.Add(control, $"With Me\n.{control}.Picture = B$\nEnd With");
                data.Add(control, $"With {control}\n.Picture = B$\nEnd With");
                data.Add(control, $"Dim c As Control\nSet c = {control}\nc.Picture = B$");
                data.Add(control, $"Dim o As Object\nSet o = {control}\no.Picture = B$");
                data.Add(control, $"Dim v\nSet v = {control}\nv.Picture = B$");
            }
            return data;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(EveryName))]
    public void A_picture_is_taken_as_with_Set(string control, string statement)
    {
        var run = InForm($"{statement}\nDebug.Print \">\" & {control}.Picture.Type & \"|\" & ({control}.Picture.Width > 0)");

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">1|True");
    }

    [AvaloniaTheory]
    [InlineData("Dim p As Object\nSet p = B$\nPicture1.Picture = p", "Picture1.Picture Is p", ">True")]
    [InlineData("Dim p As Object\nSet p = B$\nImage1.Picture = p", "Image1.Picture Is p", ">True")]
    [InlineData("Dim p As Object\nSet p = B$\nMe.Image1.Picture = p", "Image1.Picture Is p", ">True")]
    [InlineData("Set Picture2.Picture = B$\nPicture1.Picture = Picture2.Picture", "Picture1.Picture.Type", ">1")]
    [InlineData("Set Picture2.Picture = B$\nPicture1.Picture = Picture2", "Picture1.Picture.Type", ">1")]
    [InlineData("Set Image1.Picture = B$\nMe.Picture1.Picture = Image1", "Picture1.Picture.Type", ">1")]
    [InlineData("Picture1.Picture = B$\nPicture1.Picture = LoadPicture()", "Picture1.Picture.Type", ">0")]
    [InlineData("Picture1.Picture = B$\nMe.Picture1.Picture = LoadPicture(\"\")", "Picture1.Picture.Type", ">0")]
    [InlineData("Set Image1.Picture = B$\nImage1.Picture = Nothing", "Image1.Picture.Type", ">0")]
    [InlineData("Picture1.DragIcon = I$", "Picture1.DragIcon.Type", ">3")]
    [InlineData("Me.Image1.DragIcon = I$", "Image1.DragIcon.Type", ">3")]
    [InlineData("On Error Resume Next\nPicture1.DragIcon = B$", "Err.Number & \"|\" & Picture1.DragIcon.Type", ">380|0")]
    [InlineData("Me.Icon = I$", "Me.Icon.Type", ">3")]
    [InlineData("Me.MouseIcon = I$", "Me.MouseIcon.Type", ">3")]
    public void Whatever_it_comes_from(string statements, string read, string expected)
    {
        var run = InForm($"{statements}\nDebug.Print \">\" & ({read})");

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(expected);
    }

    [AvaloniaFact]
    public void A_form_that_isnt_loaded_is_loaded_first()
    {
        var run = Run($"Debug.Print \">\" & Forms.Count\nForm1.Picture1.Picture = {PictureFile("x24.bmp")}\nDebug.Print \">\" & Forms.Count & Form1.Picture1.Picture.Type",
            load: false);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">0", ">11");
    }

    [AvaloniaTheory]
    [InlineData("Set Me.held = Picture1\nMe.held.Picture = B$", "Public held As Control\n")]
    [InlineData("Set Me.other = Me\nMe.other.Picture1.Picture = B$", "Public other As Form1\n")]
    public void Through_a_forms_variable(string statements, string form)
    {
        var run = InForm($"{statements}\nDebug.Print \">\" & Picture1.Picture.Type", form);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">1");
    }

    // The name before is what decides, not the last one: each of these is a Picture of the program's own, and VB6 gives it the Handle,
    // which HexIDE doesn't have. The control of that name keeps what it holds.
    [AvaloniaTheory]
    [InlineData("Dim t As Mine\nt.Picture = B$", "Private Type Mine\nPicture As Variant\nEnd Type\n")]
    [InlineData("Me.Picture = B$", "Public Picture As Variant\n")]
    [InlineData("Form1.Picture = B$", "Public Property Let Picture(v)\nDebug.Print \">let\"\nEnd Property\n")]
    [InlineData("Me.Picture1x.Picture = B$", "Public Property Get Picture1x()\nDebug.Print \">get\"\nSet Picture1x = Picture1\nEnd Property\n")]
    [InlineData("x.Picture = B$", "Private Function x()\nDebug.Print \">called\"\nSet x = Picture1\nEnd Function\n")]
    public void A_Picture_of_the_programs_own_keeps_its_own_way(string statement, string form)
    {
        var run = InForm($"On Error Resume Next\n{statement}\nDebug.Print \">after\"", form);

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Contain("Handle");
        Printed(run).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("Picture1.Tag = B$")]
    [InlineData("Me.Image1.Tag = B$")]
    [InlineData("Command1.Picture = B$")]
    [InlineData("Me.Command1.Picture = B$")]
    [InlineData("Text1.DragIcon = I$")]
    public void Another_property_or_another_control_is_still_refused(string statement)
    {
        var run = InForm($"On Error Resume Next\n{statement}\nDebug.Print \">after\"");

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>();
        Printed(run).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("Picture1.Picture = Label1.Font")]
    [InlineData("Me.Image1.Picture = Label1.Font")]
    public void A_Font_isnt_a_picture(string statement)
    {
        var run = InForm($"On Error Resume Next\nSet Picture1.Picture = B$\nSet Image1.Picture = B$\n{statement}\nDebug.Print \">\" & Picture1.Picture.Type & Image1.Picture.Type");

        // Refused by name, or an error the program can trap, and never a changed picture.
        if (run.Errors.Count == 0)
            Printed(run).Should().Equal(">11");
        else
            Printed(run).Should().BeEmpty();
    }
}
