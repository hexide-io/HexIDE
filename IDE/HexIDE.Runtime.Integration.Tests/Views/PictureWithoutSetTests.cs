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
            foreach (var control in new[] { "Picture1", "Image1", "Command1" })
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
    [InlineData("Text1.DragIcon = I$", "Text1.DragIcon.Type", ">3")]
    [InlineData("Dim v\nSet v = I$\nText1.DragIcon = v", "Text1.DragIcon.Type", ">3")]
    [InlineData("Dim v\nSet v = I$\nSet Text1.DragIcon = v", "Text1.DragIcon.Type", ">3")]
    [InlineData("On Error Resume Next\nPicture1.DragIcon = B$", "Err.Number & \"|\" & Picture1.DragIcon.Type", ">380|0")]
    [InlineData("Me.Icon = I$", "Me.Icon.Type", ">3")]
    [InlineData("Me.MouseIcon = I$", "Me.MouseIcon.Type", ">3")]
    public void Whatever_it_comes_from(string statements, string read, string expected)
    {
        var run = InForm($"{statements}\nDebug.Print \">\" & ({read})");

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(expected);
    }

    // Each of these takes it, too, and Nx() is asked once (measured, #9011).
    [AvaloniaTheory]
    [InlineData("Img(0).Picture = B$", "Img(0).Picture.Type", ">1|0")]
    [InlineData("Dim i\ni = 1\nImg(i).Picture = B$", "Img(1).Picture.Type", ">1|0")]
    [InlineData("Img(Nx()).Picture = B$", "Img(1).Picture.Type", ">1|1")]
    [InlineData("Me.Img(Nx()).Picture = B$", "Img(1).Picture.Type", ">1|1")]
    [InlineData("Form1.Img(1).Picture = B$", "Img(1).Picture.Type", ">1|0")]
    [InlineData("Set Image1.Picture = B$\nImg(1).Picture = Image1", "Img(1).Picture.Type", ">1|0")]
    [InlineData("Set Img(1).Picture = B$\nImg(1).Picture = Nothing", "Img(1).Picture.Type", ">0|0")]
    [InlineData("With Img(1)\n.Picture = B$\nEnd With", "Img(1).Picture.Type", ">1|0")]
    [InlineData("With Me\n.Img(1).Picture = B$\nEnd With", "Img(1).Picture.Type", ">1|0")]
    [InlineData("Me.Controls(\"Image1\").Picture = B$", "Image1.Picture.Type", ">1|0")]
    [InlineData("Controls(\"Image1\").Picture = B$", "Image1.Picture.Type", ">1|0")]
    [InlineData("Dim o As Object\nSet o = Img\no(1).Picture = B$", "Img(1).Picture.Type", ">1|0")]
    [InlineData("On Error Resume Next\nImg(9).Picture = B$", "Err.Number", ">340|0")]
    [InlineData("Img(Nx()).DragIcon = I$", "Img(1).DragIcon.Type", ">3|1")]
    [InlineData("Me.Arr(1).DragIcon = I$", "Arr(1).DragIcon.Type", ">3|0")]
    [InlineData("Arr(1).DragIcon = I$", "Arr(1).DragIcon.Type", ">3|0")]
    [InlineData("Controls(\"Text1\").DragIcon = I$", "Text1.DragIcon.Type", ">3|0")]
    [InlineData("On Error Resume Next\nArr(1).DragIcon = B$", "Err.Number & Arr(1).DragIcon.Type", ">3800|0")]
    public void An_element_of_an_array_and_one_of_Controls(string statements, string read, string expected)
    {
        var run = InForm($"{statements}\nDebug.Print \">\" & ({read}) & \"|\" & calls",
            "Private calls As Integer\nPrivate Function Nx() As Integer\ncalls = calls + 1\nNx = 1\nEnd Function\n");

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
    public void A_Picture_of_the_programs_own_keeps_its_own_way(string statement, string form)
    {
        var run = InForm($"On Error Resume Next\n{statement}\nDebug.Print \">after\"", form);

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Contain("Handle");
        Printed(run).Should().BeEmpty();
    }

    // A property of the program's own gets the picture itself (measured, #8946).
    [AvaloniaTheory]
    [InlineData("Public Property Let Picture(v)\nDebug.Print \">\" & TypeName(v)\nEnd Property\n", ">Picture")]
    [InlineData("Public Property Let Picture(ByVal v As StdPicture)\nDebug.Print \">\" & TypeName(v)\nEnd Property\n", ">Picture")]
    public void A_property_of_the_programs_own_gets_the_picture(string form, string expected)
    {
        var run = InForm("Form1.Picture = B$", form);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(expected);
    }

    // VB6 runs a Function or a Property Get As Variant before it reads the picture's value (measured, #8946).
    [AvaloniaTheory]
    [InlineData("x.Picture = B$", "Private Function x()\nDebug.Print \">called\"\nSet x = Picture1\nEnd Function\n")]
    [InlineData("Me.x.Picture = B$", "Public Property Get x()\nDebug.Print \">called\"\nSet x = Picture1\nEnd Property\n")]
    public void What_returns_the_control_is_called_first(string statement, string form)
    {
        var run = InForm($"On Error Resume Next\n{statement}\nDebug.Print \">after\"", form);

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Contain("Handle");
        Printed(run).Should().Equal(">called");
    }

    [AvaloniaTheory]
    [InlineData("Picture1.Tag = B$")]
    [InlineData("Me.Image1.Tag = B$")]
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

    /// <summary>A UserControl can have a Picture of its own, which gets the picture itself (#8946), and <c>Controls(i)</c> works out its i once.</summary>
    [AvaloniaTheory]
    [InlineData("Badge1", "ByVal p As Variant", "let Picture")]
    [InlineData("o", "ByVal p As Variant", "let Picture")]
    [InlineData("Controls(At(0))", "ByVal p As Variant", "at let Picture")]
    [InlineData("Me.Controls(At(0))", "ByVal p As Variant", "at let Picture")]
    [InlineData("Badge1", "ByVal p As Object", "let Picture")]
    [InlineData("o", "ByVal p As Object", "let Picture")]
    [InlineData("Controls(At(0))", "ByVal p As Object", "at let Picture")]
    [InlineData("Me.Controls(At(0))", "p", "at let Picture")]
    public void A_UserControls_own_Picture_gets_the_picture(string receiver, string parameter, string expected)
    {
        using var run = new UserControlKeyTests.Run("", controlName: "Badge", blocks: UserControlKeyTests.Block("P.Badge", "Badge1", 0),
            formCode: $"Private Function At(n)\nDebug.Print \"at\"\nAt = n\nEnd Function\nPrivate Sub Form_Load()\nDim o As Object\nSet o = Badge1\n{receiver}.Picture = LoadPicture()\nEnd Sub\n",
            controlCode: $"Public Property Let Picture({parameter})\nDebug.Print \"let \" & TypeName(p)\nEnd Property\n");
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        string.Join(' ', run.Lib.Printed.Select(printed => printed.Value)).Should().Be(expected);
    }
}
