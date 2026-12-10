using System.Collections.Generic;
using System.IO;
using System.Threading;
using Avalonia.Threading;
using HexIDE.Integration.Tests;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/pull/6477 (R1–R20).
public class FormMouseIconTests
{
    [AvaloniaFact]
    public void Untouched_MouseIcon_is_an_empty_picture()
    {
        var run = RunForm("""
            Debug.Print TypeName(MouseIcon) & "|" & MouseIcon.Type & "|" & MouseIcon.Handle & "|" & (MouseIcon Is Nothing)
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Picture|0|0|False");
    }

    [AvaloniaTheory]
    [InlineData("MouseIcon")]
    [InlineData("Me.MouseIcon")]
    [InlineData("f.MouseIcon")]
    public void Set_accepts_LoadPicture_without_a_file(string target)
    {
        var run = RunForm($"""
            Dim f As Form1
            Set f = Me
            Set {target} = LoadPicture()
            Debug.Print {target}.Type & "|" & {target}.Handle
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0|0");
    }

    [AvaloniaTheory]
    [InlineData("MouseIcon")]
    [InlineData("o.MouseIcon")]
    public void Set_keeps_the_icon_picture_reference(string target)
    {
        var run = RunForm($"""
            Dim p As Picture, o As Object
            Set p = LoadPicture($ICON$)
            Set o = Me
            Set {target} = p
            Debug.Print ({target} Is p) & "|" & {target}.Type & "|" & MousePointer
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("True|3|0");
    }

    // https://github.com/hexide-io/HexIDE/pull/6524 (A6 used a colour cursor).
    [AvaloniaFact]
    public void Set_keeps_the_cursor_picture_reference()
    {
        using var files = new LoadPictureFileTests.Pictures();
        var path = files.Write("image.cur", LoadPictureFileTests.Cursor("32:1"));
        var run = RunForm($"""
            Dim p As Picture
            Set p = LoadPicture({LoadPictureFileTests.Literal(path)})
            Set MouseIcon = p
            Debug.Print (MouseIcon Is p) & "|" & MouseIcon.Type
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("True|3");
    }

    // #6525 round 2, using C1INV from oracle PR #6642.
    [AvaloniaFact]
    public void Set_keeps_an_inverting_cursor_as_MouseIcon()
    {
        var run = RunForm($"""
            Dim p As Picture
            Set p = LoadPicture({LoadPictureFileTests.Literal(PicturePath("c1inv.cur"))})
            Set MouseIcon = p
            MousePointer = 99
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Width & "|" & MouseIcon.Height
            Debug.Print MouseIcon Is p
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("3|847|847", "True");
    }

    [AvaloniaTheory]
    [InlineData("Set Me.MouseIcon")]
    [InlineData("MouseIcon")]
    public void Nothing_becomes_an_empty_picture(string assignment)
    {
        var run = RunForm($"""
            Set MouseIcon = LoadPicture($ICON$)
            {assignment} = Nothing
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Handle & "|" & (MouseIcon Is Nothing)
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0|0|False");
    }

    [AvaloniaTheory]
    [InlineData("MouseIcon")]
    [InlineData("Me.MouseIcon")]
    [InlineData("f.MouseIcon")]
    [InlineData("o.MouseIcon")]
    public void Let_accepts_an_icon_picture(string target)
    {
        var run = RunForm($"""
            Dim f As Form1, o As Object
            Set f = Me
            Set o = Me
            {target} = LoadPicture($ICON$)
            Debug.Print {target}.Type & "|" & {target}.Width
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("3|847");
    }

    [AvaloniaFact]
    public void Let_Nothing_does_not_read_a_default_member()
    {
        var run = RunForm("MouseIcon = Nothing: Debug.Print MouseIcon.Type & \"|\" & MouseIcon.Handle");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0|0");
    }

    [AvaloniaFact]
    public void A_bitmap_raises_380_and_keeps_the_icon()
    {
        var run = RunForm("""
            Dim p As Picture, q As Picture
            Set p = LoadPicture($ICON$)
            Set q = LoadPicture($BITMAP$)
            Set MouseIcon = p
            On Error Resume Next
            Set MouseIcon = q
            Debug.Print Err.Number & "|" & Err.Description
            Debug.Print MouseIcon Is p
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("380|Invalid property value", "True");
    }

    [AvaloniaTheory]
    [InlineData("c")]
    [InlineData("Me")]
    public void A_Collection_or_form_raises_13_and_keeps_the_icon(string value)
    {
        var run = RunForm($"""
            Dim c As New Collection
            Set MouseIcon = LoadPicture($ICON$)
            On Error Resume Next
            Set MouseIcon = {value}
            Debug.Print Err.Number & "|" & Err.Description
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Width
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("13|Type mismatch", "3|847");
    }

    [AvaloniaFact]
    public void Clearing_MouseIcon_keeps_MousePointer_at_99()
    {
        var run = RunForm("""
            MousePointer = 99
            Debug.Print CStr(MousePointer)
            Set MouseIcon = LoadPicture()
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Handle & "|" & MousePointer
            Set MouseIcon = Nothing
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Handle & "|" & MousePointer
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("99", "0|0|99", "0|0|99");
    }

    [AvaloniaFact]
    public void Set_on_a_new_form_runs_Form_Load_first()
    {
        var run = RunForm("""
            Dim k As Form2, p As Picture
            Set p = LoadPicture($ICON$)
            Set k = New Form2
            Debug.Print "new"
            Set k.MouseIcon = p
            Debug.Print (k.MouseIcon Is p) & "|" & k.MouseIcon.Type & "|" & k.MouseIcon.Width
            """, form2Body: "Debug.Print \"loaded\"");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("new", "loaded", "True|3|847");
    }

    [AvaloniaFact]
    public void Reading_from_a_new_form_runs_Form_Load_first()
    {
        var run = RunForm("""
            Dim k As Form2, p As Picture
            Set k = New Form2
            Debug.Print "new"
            Set p = k.MouseIcon
            Debug.Print p.Type & "|" & p.Handle
            """, form2Body: "Debug.Print \"loaded\"");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("new", "loaded", "0|0");
    }

    [AvaloniaFact]
    public void Form_Load_can_set_its_own_MouseIcon() =>
        RunForm("Set MouseIcon = LoadPicture()").Errors.Should().BeEmpty();

    [AvaloniaFact]
    public void A_saved_MouseIcon_can_be_replaced_by_the_program_without_changing_the_saved_record()
    {
        var record = PictureRecord(File.ReadAllBytes(PicturePath("x.ico")));
        var run = RunForm("Set MouseIcon = LoadPicture(): Debug.Print MouseIcon.Type & \"|\" & MouseIcon.Handle",
            savedMouseIcon: true, savedRecord: record);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0|0");
        var (text, companion) = new FormSerializer().Serialize(run.Form, "Form1.frm");
        text.Should().MatchRegex("""(?m)^ +MouseIcon *= *"Form1\.frx":0000\r?$""");
        companion.Should().Equal(record);
    }

    // VB6 SP6 native/p-code: https://github.com/hexide-io/HexIDE/pull/6524 (S1, S3).
    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("128:1,96:1,64:1,48:1,32:1")]
    public void A_saved_MouseIcon_reads_as_one_icon_picture(string? cursor)
    {
        var run = RunForm("""
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Width & "|" & MouseIcon.Height
            Debug.Print MouseIcon Is MouseIcon
            """, savedMouseIcon: true, savedImage: cursor is null ? null : LoadPictureFileTests.Cursor(cursor));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("3|847|847", "True");
    }

    // S2 was measured in #6524: https://github.com/hexide-io/HexIDE/pull/6524.
    [AvaloniaFact]
    public void A_saved_colour_cursor_reads_as_one_icon_picture()
    {
        var run = RunForm("""
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Width & "|" & MouseIcon.Height
            Debug.Print MouseIcon Is MouseIcon
            """, savedMouseIcon: true, savedImage: LoadPictureFileTests.Cursor("32:4"));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("3|847|847", "True");
    }

    [AvaloniaFact]
    public void A_saved_inverting_cursor_reads_as_one_icon_picture()
    {
        var run = RunForm("""
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Width & "|" & MouseIcon.Height
            Debug.Print MouseIcon Is MouseIcon
            """, savedMouseIcon: true, savedImage: SavePictureTests.Fixture("c1inv.cur"));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("3|847|847", "True");
    }

    [AvaloniaFact]
    public void A_saved_MousePointer_reads_99_before_any_MouseIcon_assignment()
    {
        var run = RunForm("Debug.Print CStr(MousePointer)", savedMouseIcon: true);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("99");
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reading_a_saved_MouseIcon_before_assignment_stays_refused(bool missingCompanion) =>
        RunForm("Debug.Print MouseIcon.Type", savedMouseIcon: true, missingCompanion: missingCompanion, savedRecord: [1, 0, 0, 0, 1])
            .Errors.Should().ContainSingle()
            .Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Be("Reading Form1's saved MouseIcon is not implemented before the program sets it (#6489)");

    [AvaloniaFact]
    public void A_saved_bitmap_record_stays_refused() =>
        RunForm("Debug.Print MouseIcon.Type", savedMouseIcon: true, savedImage: File.ReadAllBytes(PicturePath("x24.bmp")))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("#6489");

    // Oracle PR #6524 measured these on a Form only. An MDIForm's MouseIcon was measured for an empty picture, an icon,
    // a bitmap and Nothing (oracle PR #6569), so its saved read and the other assignments stay refused (#5313).
    [AvaloniaFact]
    public void An_MDI_forms_saved_MouseIcon_stays_refused() =>
        RunForm("Debug.Print MouseIcon.Type", savedMouseIcon: true, mdi: true)
            .Errors.Should().ContainSingle()
            .Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Be("Reading Form1's saved MouseIcon is not implemented before the program sets it (#6489)");

    [AvaloniaTheory]
    [InlineData("MouseIcon = \"abc\"")]
    [InlineData("Dim v As Variant: v = 5: MouseIcon = v")]
    public void An_MDI_forms_unmeasured_MouseIcon_assignment_stays_refused(string assignment) =>
        RunForm(assignment, mdi: true)
            .Errors.Should().ContainSingle()
            .Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Be("This Form.MouseIcon assignment is unmeasured (#6489)");

    // VB6 SP6 native/p-code: https://github.com/hexide-io/HexIDE/pull/6524 (V1, V2).
    [AvaloniaTheory]
    [InlineData("Set MouseIcon")]
    [InlineData("MouseIcon")]
    public void A_PictureBox_gives_MouseIcon_a_new_icon_picture(string target)
    {
        var run = RunForm($"""
            Dim p As Picture, p2 As Picture
            Set p = LoadPicture($ICON$)
            Set p2 = LoadPicture($ICON$)
            Set MouseIcon = p
            Set Picture1.Picture = p2
            {target} = Picture1
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Width & "|" & MouseIcon.Height
            Debug.Print (MouseIcon Is p) & "|" & (MouseIcon Is p2) & "|" & (MouseIcon Is Picture1.Picture)
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("3|847|847", "False|False|False");
    }

    // W1, W2, W5 in oracle PR #6524. Native Handle is unavailable on nonempty pictures (#2626).
    [AvaloniaTheory]
    [InlineData("Set MouseIcon", "Picture1")]
    [InlineData("MouseIcon", "Picture1")]
    [InlineData("Set MouseIcon", "Image1")]
    public void A_picture_control_gives_MouseIcon_a_new_cursor_picture(string target, string control)
    {
        using var files = new LoadPictureFileTests.Pictures();
        var cursor = CursorPath(files);
        var run = RunForm($"""
            Dim p As Picture
            Set p = LoadPicture($ICON$)
            Set MouseIcon = p
            Set {control}.Picture = LoadPicture({cursor})
            {target} = {control}
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Width & "|" & MouseIcon.Height
            Debug.Print (MouseIcon Is p) & "|" & (MouseIcon Is {control}.Picture)
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("3|1270|1270", "False|False");
    }

    // Oracle PR #6524, W3.
    [AvaloniaFact]
    public void A_PictureBox_with_a_bitmap_raises_380_and_keeps_the_icon()
    {
        var run = RunForm("""
            Dim p As Picture
            Set p = LoadPicture($ICON$)
            Set MouseIcon = p
            Set Picture1.Picture = LoadPicture($BITMAP$)
            On Error Resume Next
            Set MouseIcon = Picture1
            Debug.Print Err.Number & "|" & Err.Description
            Debug.Print MouseIcon Is p
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("380|Invalid property value", "True");
    }

    // Oracle PR #6524, W4.
    [AvaloniaFact]
    public void A_PictureBox_with_an_empty_picture_gives_MouseIcon_a_new_empty_picture()
    {
        var run = RunForm("""
            Set MouseIcon = LoadPicture($ICON$)
            Set Picture1.Picture = LoadPicture()
            Set MouseIcon = Picture1
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Handle & "|" & (MouseIcon Is Picture1.Picture)
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0|0|False");
    }

    // Oracle PR #6642 measured the 32×32 save layout. CursorPath selects a 48×48 image.
    [AvaloniaFact]
    public void A_48_pixel_cursor_copied_to_MouseIcon_still_refuses_to_save()
    {
        using var files = new LoadPictureFileTests.Pictures();
        var output = files.PathFor("saved.ico");
        var run = RunForm($"""
            Set Picture1.Picture = LoadPicture({CursorPath(files)})
            Set MouseIcon = Picture1
            SavePicture MouseIcon, {LoadPictureFileTests.Literal(output)}
            """);
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be(PictureWriter.Unmeasured().Message);
        File.Exists(output).Should().BeFalse();
    }

    // Oracle PR #6524, W6, V4, W7 and W8.
    [AvaloniaTheory]
    [InlineData("Set MouseIcon = Command1", null, false)]
    [InlineData("MouseIcon = Command1", null, false)] // #6489 applies W6's result to Let too.
    [InlineData("Set MouseIcon = x", "Class1", false)]
    [InlineData("Set MouseIcon = x", "Class2", true)]
    [InlineData("MouseIcon = x", "Class2", true)]
    public void A_CommandButton_or_project_class_raises_13_without_reading_a_default_member(
        string assignment, string? className, bool hasDefault)
    {
        using var files = new LoadPictureFileTests.Pictures();
        var run = RunForm($"""
            Dim p As Picture
            Set p = LoadPicture($ICON$)
            Set MouseIcon = p
            {(className is null ? "" : $"Dim x As New {className}")}
            On Error Resume Next
            {assignment}
            Debug.Print Err.Number & "|" & Err.Description
            Debug.Print MouseIcon Is p
            """, className: className, classCode: hasDefault ? $"""
                Public Property Get Pic() As Picture
                Attribute Pic.VB_UserMemId = 0
                    Debug.Print "Default member read"
                    Set Pic = LoadPicture({CursorPath(files)})
                End Property
                """ : "");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("13|Type mismatch", "True");
    }

    // Oracle PR #6524, V5, V6, V11 and V12.
    [AvaloniaTheory]
    [InlineData("\"abc\"")]
    [InlineData("5")]
    [InlineData("Empty")]
    [InlineData("Null")]
    public void A_scalar_Variant_raises_424_and_keeps_the_icon(string value)
    {
        var run = RunForm($"""
            Dim p As Picture, v As Variant
            Set p = LoadPicture($ICON$)
            Set MouseIcon = p
            v = {value}
            On Error Resume Next
            MouseIcon = v
            Debug.Print Err.Number & "|" & Err.Description
            Debug.Print MouseIcon Is p
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("424|Object required", "True");
    }

    // Oracle PR #6524, the four compile checks.
    [AvaloniaTheory]
    [InlineData("\"abc\"")]
    [InlineData("5")]
    [InlineData("s")]
    [InlineData("n")]
    public void A_literal_or_typed_scalar_reports_the_compile_error(string value)
    {
        var run = RunForm($"""
            Dim s As String, n As Long
            Set MouseIcon = LoadPicture($ICON$)
            On Error Resume Next
            MouseIcon = {value}
            Debug.Print "Continued"
            """);
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>()
            .Which.Message.ReplaceLineEndings("\n").Should().Be("Compile error:\n\nType mismatch");
        run.Printed.Should().BeEmpty();
    }

    // Oracle PR #6524, V13.
    [AvaloniaFact]
    public void A_Variant_holding_a_picture_keeps_its_reference()
    {
        using var files = new LoadPictureFileTests.Pictures();
        var run = RunForm($"""
            Dim p As Picture, v As Variant
            Set MouseIcon = LoadPicture($ICON$)
            Set p = LoadPicture({CursorPath(files)})
            Set v = p
            MouseIcon = v
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Width & "|" & MouseIcon.Height
            Debug.Print MouseIcon Is p
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("3|1270|1270", "True");
    }

    // Oracle PR #6524, V7 and V8.
    [AvaloniaTheory]
    [InlineData("x.jpg")]
    [InlineData("x.gif")]
    public void A_JPEG_or_GIF_raises_380_and_keeps_the_icon(string file)
    {
        var run = RunForm($"""
            Dim p As Picture
            Set p = LoadPicture($ICON$)
            Set MouseIcon = p
            On Error Resume Next
            Set MouseIcon = LoadPicture({LoadPictureFileTests.Literal(PicturePath(file))})
            Debug.Print Err.Number & "|" & Err.Description
            Debug.Print MouseIcon Is p
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("380|Invalid property value", "True");
    }

    [AvaloniaTheory]
    [InlineData("n + 1")]
    [InlineData("x.Number()")]
    [InlineData("x.Anything()")]
    [InlineData("v")]
    public void Unmeasured_scalar_expressions_and_Variant_arrays_stay_refused(string value)
    {
        var run = RunForm($"""
            Dim n As Long, x As New Class1, v As Variant
            v = Array(5)
            MouseIcon = {value}
            """, className: "Class1", classCode: """
                Public Function Number() As Long
                    Number = 5
                End Function

                Public Function Anything() As Variant
                    Anything = 5
                End Function
                """);
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be("This Form.MouseIcon assignment is unmeasured (#6489)");
    }

    private static string CursorPath(LoadPictureFileTests.Pictures files) =>
        LoadPictureFileTests.Literal(files.Write("image.cur", LoadPictureFileTests.Cursor("48:1,64:1")));

    private static string PicturePath(string name) =>
        Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "SavePicture", name);

    private static byte[] PictureRecord(byte[] image) =>
        [.. BitConverter.GetBytes(image.Length + 8), 0x6C, 0x74, 0, 0, .. BitConverter.GetBytes(image.Length), .. image];

    [AvaloniaFact]
    public void Set_Picture_on_the_form_stays_refused() =>
        RunForm("Set Picture = LoadPicture()").Errors.Should().ContainSingle()
            .Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Be("Set on Form1's own Picture is not implemented");

    // W1 and E1 were assigned over an icon in VB6 SP6, native and p-code (oracle PR #6643).
    [AvaloniaTheory]
    [InlineData("Icon", false)]
    [InlineData("Icon", true)]
    [InlineData("MouseIcon", false)]
    [InlineData("MouseIcon", true)]
    public void MetafileRaises380AndKeepsTheFormsIcon(string target, bool enhanced)
    {
        using var files = new LoadPictureFileTests.Pictures();
        var input = files.Write("metafile.dat", LoadPictureMetafileTests.Metafile(enhanced));
        var run = RunForm($"""
            Dim p As Picture
            Set p = LoadPicture($ICON$)
            Set {target} = p
            On Error Resume Next
            Set {target} = LoadPicture({LoadPictureFileTests.Literal(input)})
            Debug.Print Err.Number & "|" & Err.Description
            Debug.Print ({target} Is p) & "|" & {target}.Type
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("380|Invalid property value", "True|3");
    }

    [AvaloniaTheory]
    [InlineData("Picture", false)]
    [InlineData("Picture", true)]
    [InlineData("Me.Picture", false)]
    [InlineData("Me.Picture", true)]
    public void FormPictureRefusesMetafileDrawing(string target, bool enhanced)
    {
        using var files = new LoadPictureFileTests.Pictures();
        var input = files.Write("metafile.dat", LoadPictureMetafileTests.Metafile(enhanced));
        RunForm($"Set {target} = LoadPicture({LoadPictureFileTests.Literal(input)})")
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be("Drawing a metafile picture is not implemented (#6526)");
    }

    [AvaloniaFact]
    public void Set_form_Picture_refuses_an_inverting_cursor_where_it_would_draw() =>
        RunForm($"Set Picture = LoadPicture({LoadPictureFileTests.Literal(PicturePath("c1inv.cur"))})")
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Be(PanelPicture.UnimplementedCursorImage);

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private sealed record FormRun(FormDefinition Form, List<string> Printed, List<Exception> Errors);

    private static FormRun RunForm(string body, string? form2Body = null, bool savedMouseIcon = false,
        bool missingCompanion = false, byte[]? savedImage = null, byte[]? savedRecord = null,
        string? className = null, string classCode = "", bool mdi = false)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        if (className is not null)
        {
            var module = new ModuleDefinition(project, className, ModuleKind.ClassModule);
            module.UpdateCode(classCode.ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }
        string Literal(string name) => LoadPictureFileTests.Literal(PicturePath(name));
        FormDefinition AddForm(string name, string code, bool saveMouseIcon = false, bool mdiForm = false)
        {
            var savedProperties = saveMouseIcon ? """
                MouseIcon = "Form1.frx":0000
                   MousePointer = 99
                """ : "";
            // An MDIForm holds no Image or CommandButton, and #5313 refuses one saved with controls.
            var controls = mdiForm ? "" : """
                   Begin VB.PictureBox Picture1
                      Width = 600
                      Height = 600
                   End
                   Begin VB.Image Image1
                      Width = 600
                      Height = 600
                   End
                   Begin VB.CommandButton Command1
                      Width = 600
                      Height = 375
                   End
                """;
            var source = $"""
                VERSION 5.00
                Begin VB.{(mdiForm ? "MDIForm" : "Form")} {name}
                   Caption = "{name}"
                   ClientWidth = 3000
                   ClientHeight = 1500
                   {savedProperties}
                {controls}
                End
                Attribute VB_Name = "{name}"
                Option Explicit
                Private Sub {(mdiForm ? "MDIForm" : "Form")}_Load()
                {code}
                End Sub
                """;
            Dictionary<int, byte[]>? records = null;
            if (saveMouseIcon && !missingCompanion)
                records = new() { [0] = savedRecord ?? PictureRecord(savedImage ?? File.ReadAllBytes(PicturePath("x.ico"))) };
            var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"), new NullSink(), records)!;
            project.AddForm(form);
            return form;
        }
        if (form2Body is not null)
            AddForm("Form2", form2Body);
        var form1 = AddForm("Form1", body.Replace("$ICON$", Literal("x.ico")).Replace("$BITMAP$", Literal("x24.bmp")), savedMouseIcon, mdi);

        var run = new FormRun(form1, [], []);
        void Faulted(VBWindowContext _, Exception e) => run.Errors.Add(e);
        void RuntimeError(VBWindowContext _, VBRunTimeException e) => run.Errors.Add(e);
        void CompileError(VBWindowContext _, VBCompileErrorException e) => run.Errors.Add(e);
        VBDebugConsole.Output += run.Printed.Add;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += RuntimeError;
        VBWindowContext.CompileError += CompileError;
        try
        {
            VBLoader.RunForm(form1, CancellationToken.None, out var window);
            try { Dispatcher.UIThread.RunJobs(); }
            finally { window.Close(); }
        }
        finally
        {
            VBDebugConsole.Output -= run.Printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= RuntimeError;
            VBWindowContext.CompileError -= CompileError;
        }
        return run;
    }
}
