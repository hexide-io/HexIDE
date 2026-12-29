using System.IO;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A control's object property set through its form (#7858), and LoadPicture of no file (#7942). VB6 SP6, native and p-code:
/// docs/vb6-fidelity-oracle/with-new-default-instances-and-set-through-members.md and loadpicture-file-kinds-and-file-errors.md.
/// </summary>
public class PictureThroughAFormTests
{
    private const string Controls = """
        Begin VB.PictureBox Picture1
           Height = 600
           Width = 600
        End
        Begin VB.PictureBox Picture2
           Height = 600
           Left = 700
           Width = 600
        End
        Begin VB.Image Image1
           Height = 600
           Left = 1400
           Width = 600
        End
        Begin VB.CommandButton Command1
           Height = 375
           Left = 2100
           Width = 600
        End
        Begin VB.Label Label1
           Height = 255
           Top = 700
           Width = 600
        End
        Begin VB.TextBox Text1
           Height = 285
           Left = 700
           Top = 700
           Width = 600
        End
        Begin VB.Image Img
           Height = 300
           Index = 0
           Top = 1100
           Width = 300
        End
        Begin VB.Image Img
           Height = 300
           Index = 1
           Left = 400
           Top = 1100
           Width = 300
        End
        Begin VB.Label Arr
           Height = 255
           Index = 1
           Left = 1400
           Top = 700
           Width = 600
        End
        """;

    internal static string PictureFile(string name) => $"LoadPicture({LoadPictureFileTests.Literal(Path.Join(RepoTree.Root(), "IDE",
        "HexIDE.Runtime.Integration.Tests", "TestData", "SavePicture", name))})";

    // Main runs the statements, or the form does.
    internal static MDIChildRuntimeTests.Result Run(string statements, bool inForm = false, string form = "", string more = "", bool load = true)
    {
        var main = inForm ? "Form1.Go" : statements;
        var events = form + (inForm ? $"\nPublic Sub Go()\n{statements}\nEnd Sub\n" : "");
        return MDIChildRuntimeTests.Run($"Dim f As Form1\nSet f = Form1\n{(load ? "Load Form1\n" : "")}{main}", Controls + "\n" + more,
            ordinaryForm: true, form1Events: events);
    }

    internal static IEnumerable<string> Printed(MDIChildRuntimeTests.Result run) => run.Log.Where(line => line.StartsWith('>'));

    public static TheoryData<string> FromAModule => ["Form1.", "f.", "Forms(0).", "Form1.Controls(\"Label1\").Parent."];

    [AvaloniaTheory]
    [MemberData(nameof(FromAModule))]
    public void Set_through_the_form_does_what_Set_by_the_controls_name_does(string form)
    {
        var run = Run($"""
            Set {form}Label1.Font = Form1.Text1.Font
            Form1.Text1.Font.Bold = True
            Form1.Text1.Font.Size = 9
            Debug.Print ">" & Form1.Label1.Font.Bold & Form1.Label1.Font.Size
            Set {form}Picture1.Picture = {PictureFile("x24.bmp")}
            Set {form}Image1.Picture = {PictureFile("x.ico")}
            Set {form}Picture1.DragIcon = {PictureFile("x.ico")}
            Debug.Print ">" & Form1.Picture1.Picture.Type & Form1.Image1.Picture.Type & Form1.Picture1.DragIcon.Type
            """);

        run.Errors.Should().BeEmpty();
        // MS Sans Serif has no 9 and reads 8.25 (a-fonts-fontsize-fontbold-and-the-rest.md), through Font.Size too (#7585).
        Printed(run).Should().Equal(">True8.25", ">133");
    }

    [AvaloniaFact]
    public void Set_through_a_form_that_isnt_loaded_loads_it()
    {
        var run = Run("""
            Dim p As Object
            Set p = LoadPicture("")
            Debug.Print ">" & Forms.Count
            Set Form1.Picture1.Picture = p
            Debug.Print ">" & Forms.Count & (Form1.Picture1.Picture Is p)
            """, load: false);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">0", ">1True");
    }

    // The controls that take their own members do the same through the form as by name, which today is to refuse, each in its own words.
    [AvaloniaTheory]
    [InlineData("StatusBar1.Font = Text1.Font", "StatusBar1.Font.Bold", "StatusBar Font is not implemented (#4882)")]
    [InlineData("ListView1.Font = Text1.Font", "ListView1.Font.Bold", "ListView.Font assignment is unmeasured")]
    [InlineData("ListView1.Icons = ImageList1", "(ListView1.Icons Is ImageList1)", "ListView empty or non-16-pixel ImageList binding")]
    [InlineData("TreeView1.Font = Text1.Font", "TreeView1.Font.Bold", "not implemented")]
    [InlineData("TreeView1.ImageList = ImageList1", "(TreeView1.ImageList Is ImageList1)", "not implemented")]
    [InlineData("Toolbar1.ImageList = ImageList1", "(Toolbar1.ImageList Is ImageList1)", "35613")]
    public void A_common_control_through_the_form_is_the_same(string assignment, string read, string refusal)
    {
        const string more = """
            Begin MSComctlLib.StatusBar StatusBar1
               Align = 2
               Height = 300
               Width = 4560
            End
            Begin MSComctlLib.ListView ListView1
               Height = 600
               Top = 1000
               Width = 600
            End
            Begin MSComctlLib.TreeView TreeView1
               Height = 600
               Left = 700
               Top = 1000
               Width = 600
            End
            Begin MSComctlLib.Toolbar Toolbar1
               Align = 1
               Height = 420
               Width = 4560
            End
            Begin MSComctlLib.ImageList ImageList1
               Left = 1400
               Top = 1000
            End
            """;
        string[] Ran(string set)
        {
            var run = Run($"Text1.Font.Bold = True\n{set}\nDebug.Print \">\" & {read}", inForm: true, more: more);
            return [.. Printed(run), .. run.Errors.Select(error => error.Message)];
        }

        var direct = Ran("Set " + assignment);

        direct.Should().ContainSingle().Which.Should().Contain(refusal);
        Ran("Set Me." + assignment).Should().Equal(direct);
        Ran("Set Form1." + assignment).Should().Equal(direct);
    }

    // Every member of a control taken out of its form's Controls is 735, whatever it's given.
    [AvaloniaTheory]
    [InlineData("Set c.Picture = Form1.Label1.Font")]
    [InlineData("Set c.Picture = B$")]
    [InlineData("Set c.DragIcon = I$")]
    [InlineData("Set c.Font = Form1.Text1.Font")]
    [InlineData("Set c.Container = Form1.Picture1")]
    public void A_removed_control_is_735(string statement)
    {
        var run = Run($"""
            Dim c As Control
            Set c = Form1.Controls.Add("VB.PictureBox", "Extra")
            Form1.Controls.Remove "Extra"
            On Error Resume Next
            {statement.Replace("B$", PictureFile("x24.bmp")).Replace("I$", PictureFile("x.ico"))}
            Debug.Print ">" & Err.Number
            """);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">735");
    }

    // An SSTab makes its own copy of a control's picture, by whichever name it's reached (measured, #4297).
    [AvaloniaTheory]
    [InlineData("Set SSTab1.Picture = Picture1")]
    [InlineData("Set Me.SSTab1.Picture = Picture1")]
    [InlineData("Set Form1.SSTab1.Picture = Picture1")]
    public void An_SSTab_copies_a_controls_picture(string statement)
    {
        var run = Run($"""
            Set Picture1.Picture = {PictureFile("x24.bmp")}
            {statement}
            Debug.Print ">" & SSTab1.Picture.Type & (SSTab1.TabPicture(0) Is Picture1.Picture)
            """, inForm: true, more: """
            Begin TabDlg.SSTab SSTab1
               Height = 900
               Left = 2100
               Top = 1000
               Width = 2000
               _ExtentX = 3528
               _ExtentY = 1588
            End
            """);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">1False");
    }

    // A field of the program's own that's called Picture is like any other.
    [AvaloniaFact]
    public void A_types_field_named_Picture_takes_its_own_type()
    {
        var run = Run("""
            Dim r As Row
            r.Picture = Label1.Font
            Debug.Print ">" & (r.Picture = Label1.Font.Name) & Len(r.Picture)
            r.Picture = "x"
            Debug.Print ">" & r.Picture
            """, inForm: true, form: "Private Type Row\nPicture As String\nEnd Type");

        run.Errors.Should().BeEmpty();
        Printed(run).Should().HaveCount(2).And.HaveElementAt(1, ">x").And.Subject.First().Should().StartWith(">True").And.NotBe(">True0");
    }

    [AvaloniaTheory]
    [InlineData("Set Me.Label1.Font = Text1.Font")]
    [InlineData("With Me\nSet .Label1.Font = Text1.Font\nEnd With")]
    [InlineData("Set Me.Controls(\"Label1\").Font = Text1.Font")]
    public void Set_through_the_form_in_its_own_code(string statement)
    {
        var run = Run($"Text1.Font.Bold = True\n{statement}\nDebug.Print \">\" & Label1.Font.Bold", inForm: true);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">True");
    }

    [AvaloniaFact]
    public void An_arrays_element_is_read_once()
    {
        var run = Run("""
            Set Form1.Arr(Form1.One()).Font = Form1.Text1.Font
            Form1.Text1.Font.Bold = True
            Debug.Print ">" & Form1.Arr(1).Font.Bold
            """, form: """
            Public Function One() As Integer
                Debug.Print ">read"
                One = 1
            End Function
            """);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">read", ">True");
    }

    [AvaloniaTheory]
    [InlineData("Picture1", "Form1.")]
    [InlineData("Picture1", "Forms(0).")]
    [InlineData("Image1", "Form1.")]
    [InlineData("Image1", "Forms(0).")]
    public void Something_else_is_13_and_the_picture_stays(string control, string form)
    {
        var run = Run($"""
            Set Form1.{control}.Picture = {PictureFile("x24.bmp")}
            On Error Resume Next
            Set {form}{control}.Picture = Form1.Label1.Font
            Debug.Print ">" & Err.Number & "|" & Form1.{control}.Picture.Type
            """);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">13|1");
    }

    // An index in the way there is as it was: read once where the Set goes ahead, and not at all where the value stops it first.
    [AvaloniaFact]
    public void A_value_that_isnt_an_object_stops_it_before_the_index()
    {
        var run = Run("""
            On Error Resume Next
            Dim v As Variant
            Set Arr(One()).DragIcon = 5
            Debug.Print ">" & Err.Number
            Err.Clear
            Set Form1.Arr(One()).DragIcon = v
            Debug.Print ">" & Err.Number
            """, inForm: true, form: """
            Private Function One() As Integer
                Debug.Print ">read"
                One = 1
            End Function
            """);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">424", ">424");
    }

    // Every way of naming the control.
    public static TheoryData<string, string> EveryWay
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var control in new[] { "Picture1", "Image1" })
            {
                foreach (var form in new[] { "", "Me.", "Form1.", "Me.Controls(\"Label1\").Parent." })
                    data.Add(control, $"Set {form}{control}.Picture = P$");
                data.Add(control, $"Set Me.Controls(\"{control}\").Picture = P$");
                data.Add(control, $"With Me\nSet .{control}.Picture = P$\nEnd With");
                data.Add(control, $"With {control}\nSet .Picture = P$\nEnd With");
                data.Add(control, $"Dim c As Control\nSet c = {control}\nSet c.Picture = P$");
                data.Add(control, $"Dim o As Object\nSet o = {control}\nSet o.Picture = P$");
            }
            return data;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(EveryWay))]
    public void A_picture_is_set(string control, string statement)
    {
        var run = Run($"""
            {statement.Replace("P$", PictureFile("x24.bmp"))}
            Debug.Print ">" & {control}.Picture.Type & "|" & {control}.Picture.Width
            """, inForm: true);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal($">1|{Width("x24.bmp")}");
    }

    private static string Width(string file)
    {
        var run = Run($"Dim p As Object\nSet p = {PictureFile(file)}\nDebug.Print \">\" & p.Width");
        return Printed(run).Single()[1..];
    }

    [AvaloniaTheory]
    [InlineData("Dim p As Object\nSet p = B$\nSet Form1.Picture1.Picture = p", "Picture1.Picture Is p", ">True")]
    [InlineData("Dim p As Object\nSet p = B$\nSet Me.Image1.Picture = p", "Image1.Picture Is p", ">True")]
    [InlineData("Set Picture2.Picture = B$\nSet Me.Picture1.Picture = Picture2.Picture", "Picture1.Picture.Type", ">1")]
    [InlineData("Set Me.Picture1.Picture = B$\nSet Me.Picture1.Picture = LoadPicture()", "Picture1.Picture.Type", ">0")]
    [InlineData("Set Me.Picture1.DragIcon = I$", "Picture1.DragIcon.Type", ">3")]
    [InlineData("Set Form1.Image1.DragIcon = I$", "Image1.DragIcon.Type", ">3")]
    [InlineData("On Error Resume Next\nSet Me.Picture1.DragIcon = B$", "Err.Number & \"|\" & Picture1.DragIcon.Type", ">380|0")]
    [InlineData("Set Me.Icon = I$", "Me.Icon.Type", ">3")]
    [InlineData("Set Form1.MouseIcon = I$", "Me.MouseIcon.Type", ">3")]
    public void Whatever_the_picture_comes_from(string statements, string read, string expected)
    {
        var run = Run($"{statements.Replace("B$", PictureFile("x24.bmp")).Replace("I$", PictureFile("x.ico"))}\nDebug.Print \">\" & ({read})", inForm: true);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(expected);
    }

    // Each names no file, and #7942's page has VB6's answer for it: an empty picture, and no error.
    [AvaloniaTheory]
    [InlineData("LoadPicture")]
    [InlineData("LoadPicture()")]
    [InlineData("LoadPicture(\"\")")]
    [InlineData("LoadPicture(vbNullString)")]
    [InlineData("LoadPicture(vbNullChar)")]
    [InlineData("LoadPicture(Empty)")]
    [InlineData("LoadPicture(v)")]
    [InlineData("LoadPicture(s)")]
    [InlineData("LoadPicture(\"\", 0)")]
    [InlineData("LoadPicture(\"\", 1, 2)")]
    [InlineData("LoadPicture(, 0)")]
    public void LoadPicture_of_no_file_clears_a_picture(string call)
    {
        var run = Run($"""
            Dim v As Variant, s As String, q As Object
            Set Picture1.Picture = {PictureFile("x24.bmp")}
            Set Image1.Picture = {PictureFile("x24.bmp")}
            Set Picture1.Picture = {call}
            Set Image1.Picture = {call}
            Set q = {call}
            Debug.Print ">" & Picture1.Picture.Type & "|" & Image1.Picture.Type & "|" & VarType(q) & "|" & IsNumeric(q)
            """, inForm: true);

        run.Errors.Should().BeEmpty();
        // VarType and IsNumeric read its handle, 0, as they do for LoadPicture() (measured, #7699 and #7858).
        Printed(run).Should().Equal(">0|0|3|True");
    }

    [AvaloniaTheory]
    [InlineData("LoadPicture(Null)")]
    [InlineData("LoadPicture(Nothing)")]
    public void LoadPicture_of_what_isnt_a_name_is_13(string call)
    {
        var run = Run($"""
            On Error Resume Next
            Set Picture1.Picture = {PictureFile("x24.bmp")}
            Set Picture1.Picture = {call}
            Debug.Print ">" & Err.Number & "|" & Picture1.Picture.Type
            """, inForm: true);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">13|1");
    }

    // What opens a file and what checked its name must see the same one, so a name isn't cut short at a null character.
    [AvaloniaFact]
    public void LoadPicture_of_a_name_with_a_null_character_in_it_is_refused()
    {
        var run = Run($"On Error Resume Next\nSet Picture1.Picture = {PictureFile("x24.bmp")[..^1]} & vbNullChar & \".bogus\")\nDebug.Print \">after\"", inForm: true);

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Contain("null character");
        Printed(run).Should().BeEmpty();
    }

    // Measured (#9011).
    [AvaloniaTheory]
    [InlineData("Empty")]
    [InlineData("Null")]
    [InlineData("v")]
    public void A_DragIcon_given_what_is_no_object(string value)
    {
        var run = Run($"On Error Resume Next\nDim v As Variant\nSet Picture1.DragIcon = {value}\nDebug.Print \">\" & Err.Number", inForm: true);

        run.Errors.Should().BeEmpty();
        Printed(run).Should().Equal(">424");
    }

    // A picture where a number is wanted is its Handle, which HexIDE doesn't have.
    [AvaloniaTheory]
    [InlineData("Dim n As Long\nn = B$")]
    [InlineData("Label1.Tag = B$")]
    [InlineData("Me.Label1.Caption = B$")]
    public void Anywhere_else_it_is_still_refused(string statement)
    {
        var run = Run($"On Error Resume Next\n{statement.Replace("B$", PictureFile("x24.bmp"))}\nDebug.Print \">after\"", inForm: true);

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Contain("Handle");
        Printed(run).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("Set Label1.Container = Picture1")]
    [InlineData("Set Form1.Label1.Container = Form1.Picture1")]
    [InlineData("Set Me.Controls(\"Text1\").Container = Picture1")]
    public void Moving_a_control_to_another_container_is_refused(string statement)
    {
        var run = Run($"On Error Resume Next\n{statement}\nDebug.Print \">after\"", inForm: true);

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Contain("#7857");
        Printed(run).Should().BeEmpty();
    }

    // Not implemented yet, and never a value that isn't there.
    [AvaloniaTheory]
    [InlineData("Set Form1.Picture1.MouseIcon = I$", "#7123")]
    [InlineData("Set Text1.MouseIcon = I$", "#7123")]
    public void A_property_that_isnt_there_is_refused(string statement, string reason)
    {
        var run = Run($"On Error Resume Next\n{statement.Replace("B$", PictureFile("x24.bmp")).Replace("I$", PictureFile("x.ico"))}\nDebug.Print \">after\"", inForm: true);

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Contain(reason);
        Printed(run).Should().BeEmpty();
    }
}
