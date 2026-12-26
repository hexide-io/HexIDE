using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AwesomeAssertions.Execution;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 IDE measurements in oracle PRs #6226, #6236, #6628 and #6648 (#6152, #6147, #6229).
public class MissingFormSizeTests
{
    private const string Client = "ClientHeight = 2010\r\nClientLeft = 60\r\nClientTop = 345\r\nClientWidth = 4800\r\n";
    private const string Position = "Left = 120\r\nTop = 120\r\n";
    private const string UserControlClient ="ClientHeight = 2400\r\nClientLeft = 0\r\nClientTop = 0\r\nClientWidth = 3600\r\n"
        + "ScaleHeight = 2400\r\nScaleWidth = 3600\r\n";
    private const string PixelClient = "ClientHeight = 4500\r\nClientLeft = 60\r\nClientTop = 345\r\nClientWidth = 7200\r\n";
    private const string PixelScale = "ScaleMode = 3\r\nScaleHeight = 300\r\nScaleWidth = 480\r\n";
    private const string Outer = "Height = 5000\r\nLeft = 1200\r\nTop = 1200\r\nWidth = 8000\r\n";
    private const string OuterWithClientPosition = "ClientLeft = 60\r\nClientTop = 345\r\n" + Outer;
    private const string Z7Window = OuterWithClientPosition + "StartUpPosition = 3\r\n";
    private const string R1Window = "Left = 1207\r\nTop = 1207\r\nWidth = 8001\r\nHeight = 5011\r\nStartUpPosition = 3\r\n";

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    private static string Control(string type, string properties, string name = "Control1") =>
        $"Begin VB.{type} {name}\r\n{properties}End\r\n";

    private static string Font(string name, double size) => FormattableString.Invariant(
        $"BeginProperty Font\r\nName = \"{name}\"\r\nSize = {size}\r\nWeight = 400\r\nItalic = 0\r\nEndProperty\r\n");

    private static FormDefinition Load(string contents, string root = "Form") => new FormDeserializer().Deserialize(
        new ProjectDefinition(VBProjectType.EXE, "P"),
        $"VERSION 5.00\r\nBegin VB.{root} Form1\r\n{contents}End\r\nAttribute VB_Name = \"Form1\"\r\n", new Sink())!;

    private static string[] Save(FormDefinition form, string fileName = "Form1.frm")
    {
        form.LoadedWithErrors.Should().BeFalse();
        form.CanSaveFaithfully.Should().BeTrue();
        return new FormSerializer().Serialize(form, fileName).frmText.ReplaceLineEndings("\n").Split('\n');
    }

    private static void Measurement(string[] saved, string name, double? expected)
    {
        var values = saved.Select(line => line.TrimStart())
            .Where(line => line.StartsWith(name + " ", StringComparison.Ordinal))
            .Select(line => line.Split('=')[1].Split('\'')[0].Trim());
        if (expected is double twips)
            values.Should().Equal(twips.ToString(CultureInfo.InvariantCulture));
        else
            values.Should().BeEmpty();
    }

    private static void Size(ComponentInstance control, string[] saved, int? width, int? height)
    {
        control.GetPropertyOrDefault(VBProperties.WidthProperty).Should().BeApproximately((width ?? 0) / 15d, 1e-9);
        control.GetPropertyOrDefault(VBProperties.HeightProperty).Should().BeApproximately((height ?? 0) / 15d, 1e-9);
        Measurement(saved, "Width", width);
        Measurement(saved, "Height", height);
    }

    private static string[] SavedControl(FormDefinition form, string type) => Save(form)
        .SkipWhile(line => !line.Contains($"Begin VB.{type} ", StringComparison.Ordinal))
        .TakeWhile(line => line.Trim() != "End").ToArray();

    public static TheoryData<string, string, int, int> ControlSizes()
    {
        var rows = new TheoryData<string, string, int, int>();
        foreach (var (type, width, height) in new (string, int, int)[]
        {
            ("CommandButton", 1200, 480), ("TextBox", 1200, 480), ("Frame", 1200, 480),
            ("Label", 1200, 480), ("CheckBox", 1200, 480), ("OptionButton", 1200, 480),
            ("PictureBox", 1200, 480), ("Image", 1200, 480), ("Shape", 1200, 480),
            ("ListBox", 1200, 450), ("ComboBox", 1200, 315), ("HScrollBar", 1275, 255), ("VScrollBar", 255, 1275),
        })
        {
            // Use a whole-row Height on a ListBox. Snapping a supplied Height is tracked in #6227.
            var suppliedHeight = type switch { "ComboBox" => 315, "ListBox" => 645, _ => 765 };
            rows.Add(type, $"Height = {suppliedHeight}\r\n", width, suppliedHeight);
            rows.Add(type, "Width = 1710\r\n", 1710, height);
            rows.Add(type, "", width, height);
        }
        return rows;
    }

    [Theory]
    [MemberData(nameof(ControlSizes))]
    public void Missing_control_size_loads_and_saves_each_axis_independently(string type, string properties, int width, int height)
    {
        var form = Load(Client + Control(type, "Left = 60\r\nTop = 345\r\n" + properties));
        var control = form.Components[1];
        var saved = Save(form);
        Size(control, saved, width, height);
        control.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(4);
        control.GetPropertyOrDefault(VBProperties.TopProperty).Should().Be(23);
        Measurement(saved, "Left", 60);
        Measurement(saved, "Top", 345);
    }

    // The other twelve fonts Controls.Add was measured in, each with no Height line: oracle PR #6244.
    [Theory]
    [InlineData(null, 8.25, false, true, 450)]
    [InlineData("Arial", 12, false, true, 330)]
    [InlineData("Arial", 12, true, true, 330)]
    [InlineData("MS Sans Serif", 9.75, false, true, 300)]
    [InlineData("MS Sans Serif", 12, false, true, 360)]
    [InlineData("MS Sans Serif", 13.5, false, true, 420)]
    [InlineData("Microsoft Sans Serif", 8.25, false, true, 450)]
    [InlineData("Tahoma", 8.25, false, true, 450)]
    [InlineData("Tahoma", 9.75, false, true, 300)]
    [InlineData("Verdana", 8.25, false, true, 450)]
    [InlineData("Arial", 8.25, false, true, 480)]
    [InlineData("Arial", 9.75, false, true, 300)]
    [InlineData("Times New Roman", 12, false, true, 345)]
    [InlineData("Courier New", 9.75, false, true, 300)]
    [InlineData("Segoe UI", 9, false, true, 285)]
    [InlineData(null, 8.25, false, false, 480)]
    [InlineData("Unlisted Font", 12, false, true, null)]
    // #6540 records the row heights. Oracle PR #6628 measured the omitted Height in these fonts.
    [InlineData("Small Fonts", 6.75, false, true, 390)]
    [InlineData("Small Fonts", 5.25, false, true, 420)]
    [InlineData("Small Fonts", 3.75, false, true, 420)]
    [InlineData("Times New Roman", 18, false, true, 465)]
    public void Missing_list_box_height_uses_its_effective_font_and_integral_height(
        string? family, double size, bool inherited, bool integral, int? height)
    {
        var font = family is null ? "" : Font(family, size);
        var form = Load(Client + (inherited ? font : "") + Control("ListBox", "Width = 1710\r\n" +
            (integral ? "" : "IntegralHeight = 0   'False\r\n") + (inherited ? "" : font)));
        var saved = Save(form);
        Size(form.Components[1], saved, 1710, height);
        if (!integral)
            Measurement(saved, "IntegralHeight", 0);
    }

    [Theory]
    [InlineData(0, "MS Sans Serif", 8.25, 315)]
    [InlineData(0, "Arial", 12, 315)]
    [InlineData(1, "MS Sans Serif", 8.25, 315)]
    // Oracle PR #6628 measured 390 for a Simple Combo in Arial 12: the whole-rows snap gives it (#1655).
    [InlineData(1, "Arial", 12, 390)]
    public void Missing_combo_box_height_uses_the_measured_default_or_existing_snap(
        int style, string family, double size, int height)
    {
        var form = Load(Client + Control("ComboBox", $"Width = 1710\r\nStyle = {style}\r\n" + Font(family, size)));
        Size(form.Components[1], Save(form), 1710, height);
    }

    [Theory]
    [InlineData("Width = 1710\r\n", 1710)]
    [InlineData("", null)]
    public void Missing_dropdown_list_height_uses_the_measured_default(string properties, int? width)
    {
        var form = Load(Client + Control("ComboBox", "Style = 2\r\n" + properties));
        Size(form.Components[1], Save(form), width, 315);
    }

    [Theory]
    [InlineData("Height = 765\r\n", 765)]
    [InlineData("BeginProperty Font\r\nName = \"MS Sans Serif\"\r\nSize = 8.25\r\nWeight = 700\r\nItalic = 0\r\nEndProperty\r\n", null)]
    [InlineData("BeginProperty Font\r\nName = \"MS Sans Serif\"\r\nSize = 8.25\r\nWeight = 400\r\nItalic = -1\r\nEndProperty\r\n", null)]
    public void Dropdown_list_retains_supplied_height_and_unmeasured_font_handling(string properties, int? height)
    {
        var form = Load(Client + Control("ComboBox", "Width = 1710\r\nStyle = 2\r\n" + properties));
        Size(form.Components[1], Save(form), 1710, height);
    }

    [Theory]
    [InlineData("DriveListBox")]
    [InlineData("DirListBox")]
    [InlineData("FileListBox")]
    public void Missing_filesystem_list_size_loads_and_saves_the_measured_default(string type)
    {
        var form = Load(Client + Control(type, ""));
        Size(form.Components[1], Save(form), 1200, 480);
    }

    // Oracle PR #6698, case f1. FileListBox uses a whole-row Height here so only the missing Width is tested.
    [Theory]
    [InlineData("DirListBox", "Width = 2000\r\n", 2000, 480)]
    [InlineData("FileListBox", "Width = 2000\r\n", 2000, 480)]
    [InlineData("DriveListBox", "Width = 2000\r\n", 2000, 480)]
    [InlineData("DriveListBox", "Height = 1000\r\n", 1200, 1000)]
    [InlineData("DirListBox", "Height = 1000\r\n", 1200, 1000)]
    [InlineData("FileListBox", "Height = 870\r\n", 1200, 870)]
    [InlineData("DriveListBox", "Width = 1710\r\n", 1710, 480)]
    [InlineData("DirListBox", "Height = 765\r\n", 1200, 765)]
    public void Missing_filesystem_list_axis_loads_and_saves_the_measured_default(
        string type, string properties, int width, int height)
    {
        var form = Load(Client + Control(type, properties));
        Size(form.Components[1], Save(form), width, height);
    }

    [Theory]
    [InlineData("FileListBox", "", null, null)]
    public void Filesystem_lists_retain_unmeasured_missing_size_handling(string type, string properties, int? width, int? height)
    {
        var form = Load(Client + (properties.Length == 0 ? Font("Arial", 12) : "") + Control(type, properties));
        Size(form.Components[1], Save(form), width, height);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(PixelClient + PixelScale, false)]
    [InlineData(OuterWithClientPosition, false)]
    [InlineData(Client, true)]
    public void A_filesystem_list_with_one_size_line_keeps_an_unmeasured_forms_handling(string properties, bool nested)
    {
        var list = Control("FileListBox", "Width = 2000\r\n");
        var form = Load(properties + (nested ? Control("Frame", "Width = 3000\r\nHeight = 765\r\n" + list, "Holder1") : list));
        var block = Save(form).SkipWhile(line => !line.Contains("Begin VB.FileListBox", StringComparison.Ordinal))
            .TakeWhile(line => line.Trim() != "End").ToArray();
        Size(form.Components[^1], block, 2000, null);
    }

    [Theory]
    [InlineData("PictureBox", "ScaleMode = 3\r\n")]
    [InlineData("Frame", "")]
    public void Missing_nested_control_size_loads_and_saves_in_twips(string container, string properties)
    {
        var form = Load(Client + Control(container, "Width = 1710\r\nHeight = 765\r\n" + properties + Control("CheckBox", ""), "Holder1"));
        var check = form.Components[2];
        check.Container.Should().BeSameAs(form.Components[1]);
        check.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(80);
        check.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(32);
        var saved = Save(form);
        var block = saved.SkipWhile(line => !line.Contains("Begin VB.CheckBox", StringComparison.Ordinal))
            .TakeWhile(line => line.Trim() != "End").ToArray();
        Measurement(block, "Width", 1200);
        Measurement(block, "Height", 480);
    }

    // Pixel forms z4 and z6 in oracle PR #6648.
    [Theory]
    [InlineData("CommandButton", 1200, 480)]
    [InlineData("CheckBox", 1200, 480)]
    [InlineData("TextBox", 1200, 480)]
    [InlineData("Frame", 1200, 480)]
    [InlineData("Label", 1200, 480)]
    [InlineData("OptionButton", 1200, 480)]
    [InlineData("PictureBox", 1200, 480)]
    [InlineData("Image", 1200, 480)]
    [InlineData("Shape", 1200, 480)]
    [InlineData("DriveListBox", 1200, 480)]
    [InlineData("DirListBox", 1200, 480)]
    [InlineData("FileListBox", 1200, 480)]
    [InlineData("HScrollBar", 1275, 255)]
    [InlineData("VScrollBar", 255, 1275)]
    public void Missing_size_on_a_pixel_form_loads_and_saves_in_twips(string type, int width, int height)
    {
        var form = Load(PixelClient + PixelScale + Control(type, ""));
        Size(form.Components[1], Save(form), width, height);
    }

    [Theory]
    [InlineData("ListBox", "", 1200, 450)]
    [InlineData("ComboBox", "Style = 0\r\n", 114, 315)]
    [InlineData("ComboBox", "Style = 1\r\n", 1710, 315)]
    [InlineData("ComboBox", "Style = 2\r\n", 1710, 315)]
    public void Missing_height_on_a_pixel_form_loads_and_saves_in_twips(string type, string properties, int width, int height)
    {
        var form = Load(PixelClient + PixelScale + Control(type, $"Width = {width}\r\n" + properties));
        Size(form.Components[1], Save(form), width, height);
    }

    [Theory]
    [InlineData(145, 89)]
    [InlineData(600, 360)]
    public void Pixel_form_saves_its_client_and_scale_lines_and_keeps_supplied_control_sizes(int width, int height)
    {
        var form = Load(PixelClient + PixelScale + Control("CommandButton", $"Width = {width}\r\nHeight = {height}\r\n"));
        var saved = Save(form);
        Size(form.Components[1], saved, width, height);
        Measurement(saved, "ClientHeight", 4500);
        Measurement(saved, "ClientLeft", 60);
        Measurement(saved, "ClientTop", 345);
        Measurement(saved, "ClientWidth", 7200);
        Measurement(saved, "ScaleMode", 3);
        Measurement(saved, "ScaleHeight", 300);
        Measurement(saved, "ScaleWidth", 480);
    }

    [Fact]
    public void Nested_control_on_a_pixel_form_keeps_its_missing_size()
    {
        var form = Load(PixelClient + PixelScale + Control("Frame",
            "Width = 1710\r\nHeight = 765\r\n" + Control("CheckBox", ""), "Holder1"));
        var check = form.Components[2];
        check.Container.Should().BeSameAs(form.Components[1]);
        var block = Save(form).SkipWhile(line => !line.Contains("Begin VB.CheckBox", StringComparison.Ordinal))
            .TakeWhile(line => line.Trim() != "End").ToArray();
        Size(check, block, null, null);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ClientWidth =\r\n")]
    public void Pixel_form_without_a_readable_client_width_keeps_its_client_rectangle_and_control_size(string clientWidth)
    {
        var form = Load(PixelClient.Replace("ClientWidth = 7200\r\n", "", StringComparison.Ordinal) +
            clientWidth + PixelScale + Control("CommandButton", ""));
        var root = form.Components[0];
        root.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(4);
        root.GetPropertyOrDefault(VBProperties.TopProperty).Should().Be(23);
        root.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(0);
        root.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(300);
        var saved = Save(form);
        Size(form.Components[1], saved, null, null);
        Measurement(saved, "ClientLeft", 60);
        Measurement(saved, "ClientTop", 345);
        Measurement(saved, "ClientWidth", null);
        Measurement(saved, "ClientHeight", 4500);
    }

    [Theory]
    [InlineData("ScaleMode = 2\r\n")]
    [InlineData("ScaleMode = 2\r\nScaleMode = 3\r\n")]
    [InlineData("ScaleMode =\r\nScaleMode = 3\r\n")]
    [InlineData("ScaleMode = 3\r\nLeft = 60\r\n")]
    [InlineData("ScaleMode = 3\r\nClientWidth =\r\n")]
    public void Ineligible_root_lines_keep_the_missing_control_size(string properties)
    {
        var form = Load(PixelClient + properties + Control("CommandButton", ""));
        var block = Save(form).SkipWhile(line => !line.Contains("Begin VB.CommandButton", StringComparison.Ordinal))
            .TakeWhile(line => line.Trim() != "End").ToArray();
        Size(form.Components[1], block, null, null);
    }

    // Twips forms z5 and z7 in oracle PR #6648.
    [Theory]
    [InlineData("CommandButton", 1200, 480)]
    [InlineData("CheckBox", 1200, 480)]
    [InlineData("TextBox", 1200, 480)]
    [InlineData("Frame", 1200, 480)]
    [InlineData("Label", 1200, 480)]
    [InlineData("OptionButton", 1200, 480)]
    [InlineData("PictureBox", 1200, 480)]
    [InlineData("Image", 1200, 480)]
    [InlineData("Shape", 1200, 480)]
    [InlineData("DriveListBox", 1200, 480)]
    [InlineData("DirListBox", 1200, 480)]
    [InlineData("FileListBox", 1200, 480)]
    [InlineData("HScrollBar", 1275, 255)]
    [InlineData("VScrollBar", 255, 1275)]
    public void Missing_size_on_a_twips_form_with_outer_lines_loads_and_saves_in_twips(string type, int width, int height)
    {
        var form = Load(OuterWithClientPosition + Control(type, ""));
        Size(form.Components[1], SavedControl(form, type), width, height);
    }

    [Theory]
    [InlineData("ListBox", "Width = 1200\r\n", 1200, 450)]
    [InlineData("ComboBox", "Style = 0\r\nWidth = 1710\r\n", 1710, 315)]
    [InlineData("ComboBox", "Style = 2\r\nWidth = 1710\r\n", 1710, 315)]
    // The Simple Combo's whole-rows snap already supplies this height (#1655).
    [InlineData("ComboBox", "Style = 1\r\nWidth = 1710\r\n", 1710, 315)]
    public void Missing_height_on_a_twips_form_with_outer_lines_loads_and_saves_in_twips(
        string type, string properties, int width, int height)
    {
        var form = Load(OuterWithClientPosition + Control(type, properties));
        Size(form.Components[1], SavedControl(form, type), width, height);
    }

    // Oracle PR #6698, cases o3 and o4.
    [Theory]
    [InlineData(Outer + Client + "ScaleHeight = 2010\r\nScaleWidth = 4800\r\n")]
    [InlineData(Client + "Height = 5000\r\nLeft = 1200\r\nScaleHeight = 2010\r\nScaleWidth = 4800\r\nTop = 1200\r\nWidth = 8000\r\n")]
    public void Missing_control_size_with_both_form_rectangles_loads_and_saves_in_twips(string properties)
    {
        var form = Load(properties + Control("CheckBox", ""));
        var block = Save(form).SkipWhile(line => !line.Contains("Begin VB.CheckBox", StringComparison.Ordinal))
            .TakeWhile(line => line.Trim() != "End").ToArray();
        Size(form.Components[1], block, 1200, 480);
    }

    [Fact]
    public void Nested_control_on_a_twips_form_with_outer_lines_keeps_its_missing_size()
    {
        var form = Load(OuterWithClientPosition + Control("Frame",
            "Width = 1710\r\nHeight = 765\r\n" + Control("CheckBox", ""), "Holder1"));
        var check = form.Components[2];
        check.Container.Should().BeSameAs(form.Components[1]);
        var block = Save(form).SkipWhile(line => !line.Contains("Begin VB.CheckBox", StringComparison.Ordinal))
            .TakeWhile(line => line.Trim() != "End").ToArray();
        Size(check, block, null, null);
    }

    [Theory]
    [InlineData("Width = 8000\r\nHeight = 5000\r\n")]
    [InlineData(OuterWithClientPosition + "ClientWidth = 7200\r\n")]
    [InlineData(OuterWithClientPosition + "ScaleMode = 2\r\nScaleMode = 1\r\n")]
    [InlineData(OuterWithClientPosition + "ScaleMode =\r\nScaleMode = 1\r\n")]
    [InlineData(OuterWithClientPosition + "left = 1200\r\n")]
    [InlineData(OuterWithClientPosition + "width =\r\n")]
    [InlineData(Outer + "ClientLeft =\r\n")]
    [InlineData(Outer + Client + "clientheight = 2010\r\n")]
    public void Ineligible_outer_or_client_lines_keep_the_missing_control_size(string properties)
    {
        var form = Load(properties + Control("CommandButton", ""));
        var block = Save(form).SkipWhile(line => !line.Contains("Begin VB.CommandButton", StringComparison.Ordinal))
            .TakeWhile(line => line.Trim() != "End").ToArray();
        Size(form.Components[1], block, null, null);
    }

    [Fact]
    public void A_sizable_form_without_a_caption_derives_its_client_rectangle()
    {
        const string source = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n"
            + "   ClientLeft      =   60\r\n   ClientTop       =   345\r\n"
            + "   Height          =   5000\r\n   Left            =   1200\r\n   Top             =   1200\r\n   Width           =   8000\r\n"
            + "   Begin VB.CommandButton Command1 \r\n      Height          =   480\r\n      Width           =   1200\r\n"
            + "   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";
        // An absent Caption is empty, as in f6 (oracle PR #6748).
        var form = ReadOuterLineForm(source);
        var saved = Save(form).TakeWhile(line => !line.Contains("Begin VB.CommandButton", StringComparison.Ordinal)).ToArray();
        CheckDerivedRectangle(form, saved, "f6 without a Caption line", 1320, 1665, 7755, 4410);
        Measurement(saved, "Caption", null);
    }

    // #6736 preserves the input outside the measured frame, including any declared Scale sizes.
    [Theory]
    [InlineData("", "8000")]
    [InlineData("", "8000.5")]
    [InlineData("   ScaleHeight     =   4000\r\n   ScaleWidth      =   7000\r\n", "8000")]
    public void Outer_only_form_saves_as_read(string scale, string width)
    {
        var source = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n"
            + "   BorderStyle     =   1  'Fixed Single\r\n"
            + "   Height          =   5000\r\n   Left            =   1200\r\n" + scale
            + $"   Top             =   1200\r\n   Width           =   {width}\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";
        if (scale.Length > 0)
        {
            var saved = Save(ReadOuterLineForm(source));
            Measurement(saved, "ScaleHeight", 4000);
            Measurement(saved, "ScaleWidth", 7000);
        }
        ReadAndCheckOuterLineForm(source);
    }

    private static FormDefinition ReadOuterLineForm(string source) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink())!;

    private static FormDefinition ReadAndCheckOuterLineForm(string source)
    {
        var form = ReadOuterLineForm(source);
        new FormSerializer().Serialize(form, "Form1.frm").frmText.ReplaceLineEndings("\n")
            .Should().Be(source.ReplaceLineEndings("\n"));
        return form;
    }

    [Fact]
    public void A_changed_held_axis_renders_the_new_client_size_and_omits_its_outer_line()
    {
        var form = Load(OuterWithClientPosition + "BorderStyle = 1\r\nScaleHeight = 4000\r\nScaleWidth = 7000\r\n");
        form.Components[0].SetProperty(VBProperties.WidthProperty, 320d);

        var saved = Save(form);
        Measurement(saved, "ClientWidth", 4800);
        Measurement(saved, "ScaleWidth", 4800);
        Measurement(saved, "Width", null);
        Measurement(saved, "ClientHeight", null);
        Measurement(saved, "ScaleHeight", 4000);
        Measurement(saved, "Height", 5000);
    }

    // VB6 SP6 at 96 DPI, oracle PRs #6648 (z7), #6698 (o1, o2, r1, o5) and #6712 (round 6).
    [Theory]
    [InlineData("z7", OuterWithClientPosition + "StartUpPosition = 3\r\n", 1320, 1665, 7755, 4410)]
    [InlineData("o2", Outer + "StartUpPosition = 3\r\n", 1320, 1665, 7755, 4410)]
    [InlineData("o1", "ClientLeft = 60\r\nClientTop = 345\r\nLeft = 1204\r\nTop = 1209\r\nWidth = 8008\r\nHeight = 5003\r\nStartUpPosition = 3\r\n", 1320, 1680, 7770, 4410)]
    [InlineData("r1", "Left = 1207\r\nTop = 1207\r\nWidth = 8001\r\nHeight = 5011\r\nStartUpPosition = 3\r\n", 1320, 1665, 7770, 4440)]
    [InlineData("o5", "ClientLeft = 60\r\nClientTop = 345\r\nLeft = 1200\r\nTop = 1200\r\nWidth = 1800\r\nHeight = 1200\r\nStartUpPosition = 3\r\n", 1320, 1665, 1560, 615)]
    [InlineData("s0", OuterWithClientPosition, 1320, 1665, 7755, 4410)]
    [InlineData("s1", OuterWithClientPosition + "StartUpPosition = 0\r\n", 1320, 1665, 7755, 4410)]
    [InlineData("s2", OuterWithClientPosition + "StartUpPosition = 1\r\n", 1320, 1665, 7755, 4410)]
    [InlineData("s3", OuterWithClientPosition + "StartUpPosition = 2\r\n", 1320, 1665, 7755, 4410)]
    [InlineData("w2", OuterWithClientPosition + "StartUpPosition = 3\r\nWindowState = 2\r\n", 1320, 1665, 7755, 4410)]
    [InlineData("cb0", OuterWithClientPosition + "StartUpPosition = 3\r\nControlBox = 0\r\n", 1320, 1665, 7755, 4410)]
    [InlineData("sc", OuterWithClientPosition + "StartUpPosition = 3\r\nScaleHeight = 4000\r\nScaleWidth = 7000\r\n", 1320, 1665, 7755, 4410)]
    [InlineData("z7 with explicit defaults", OuterWithClientPosition + "BorderStyle = 2\r\nScaleMode = 1\r\nScaleMode = 1\r\n", 1320, 1665, 7755, 4410)]
    public void Outer_line_form_loads_and_saves_the_measured_client_rectangle(
        string probe, string properties, int left, int top, int width, int height)
    {
        var form = Load("Caption = \"Form1\"\r\n" + properties);
        CheckDerivedRectangle(form, Save(form), probe, left, top, width, height);
    }

    // VB6 SP6 saves at 96 DPI, oracle PR #6748 (#6736). The g rows discriminate rounding the edges from rounding the size.
    [Theory]
    [InlineData("f0", Z7Window, "BorderStyle = 0\r\n", 1200, 1200, 7995, 4995)]
    [InlineData("g0", R1Window, "BorderStyle = 0\r\n", 1200, 1200, 8010, 5025)]
    [InlineData("f1", Z7Window, "BorderStyle = 1\r\n", 1245, 1590, 7905, 4560)]
    [InlineData("g1", R1Window, "BorderStyle = 1\r\n", 1245, 1590, 7920, 4590)]
    [InlineData("f3", Z7Window, "BorderStyle = 3\r\n", 1245, 1590, 7905, 4560)]
    [InlineData("g3", R1Window, "BorderStyle = 3\r\n", 1245, 1590, 7920, 4590)]
    [InlineData("f4", Z7Window, "BorderStyle = 4\r\n", 1245, 1590, 7905, 4560)]
    [InlineData("g4", R1Window, "BorderStyle = 4\r\n", 1245, 1590, 7920, 4590)]
    [InlineData("f5", Z7Window, "BorderStyle = 5\r\n", 1320, 1665, 7755, 4410)]
    [InlineData("g5", R1Window, "BorderStyle = 5\r\n", 1320, 1665, 7770, 4440)]
    [InlineData("f6", Z7Window, "Caption = \"\"\r\n", 1320, 1665, 7755, 4410)]
    [InlineData("g6", R1Window, "Caption = \"\"\r\n", 1320, 1665, 7770, 4440)]
    [InlineData("f7", Z7Window, "Caption = \"\"\r\nControlBox = 0\r\n", 1320, 1320, 7755, 4755)]
    [InlineData("g7", R1Window, "Caption = \"\"\r\nControlBox = 0\r\n", 1320, 1320, 7770, 4785)]
    [InlineData("f9", Z7Window, "ClientWidth = 4800\r\n", 1320, 1665, 7755, 4410)]
    public void Other_measured_frames_supply_the_client_rectangle(
        string probe, string window, string properties, int left, int top, int width, int height)
    {
        var emptyCaption = properties.StartsWith("Caption", StringComparison.Ordinal);
        var form = Load((emptyCaption ? "" : "Caption = \"Form1\"\r\n") + window + properties
            + Control("CommandButton", "Height = 480\r\nWidth = 1200\r\n"));
        var saved = Save(form).TakeWhile(line => !line.Contains("Begin VB.CommandButton", StringComparison.Ordinal)).ToArray();
        CheckDerivedRectangle(form, saved, probe, left, top, width, height);
        if (emptyCaption)
        {
            Measurement(saved, "Caption", null);
            form.HasOuterRectangleOnDisk = false; // An explicit save has replaced the outer lines.
            Measurement(Save(form), "Caption", null);
        }
    }

    private static void CheckDerivedRectangle(FormDefinition form, string[] saved,
        string probe, int left, int top, int width, int height)
    {
        var root = form.Components[0];
        root.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(left / 15d, probe);
        root.GetPropertyOrDefault(VBProperties.TopProperty).Should().Be(top / 15d);
        root.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(width / 15d);
        root.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(height / 15d);
        form.OuterRect.Should().BeNull();
        form.HasOuterRectangleOnDisk.Should().BeTrue();
        Measurement(saved, "ClientLeft", left);
        Measurement(saved, "ClientTop", top);
        Measurement(saved, "ClientWidth", width);
        Measurement(saved, "ClientHeight", height);
        Measurement(saved, "ScaleWidth", width);
        Measurement(saved, "ScaleHeight", height);
        foreach (var axis in new[] { "Left", "Top", "Width", "Height" })
            Measurement(saved, axis, null);
    }

    // Shapes outside #6229's measured frame and window keep the existing offsets (#6736).
    [Theory]
    [InlineData("BorderStyle = 2\r\nBorderStyle = 2\r\n")]
    [InlineData("Begin VB.Menu Menu1\r\nCaption = \"File\"\r\nEnd\r\n")]
    [InlineData("MDIChild = -1\r\n")]
    [InlineData("ScaleMode = 3\r\n")]
    [InlineData("ScaleMode = 0\r\n")]
    [InlineData("BorderStyle = 1\r\nClientWidth = 4800\r\n", 4800)]
    [InlineData("Width = 8000\r\n")]
    public void Ineligible_frame_or_client_lines_keep_the_existing_rectangle(string properties, int? width = null)
    {
        var form = Load((properties.StartsWith("Caption", StringComparison.Ordinal) ? "" : "Caption = \"Form1\"\r\n")
            + OuterWithClientPosition + properties);

        form.OuterRect.Should().Be(new RootOuterRect(1140, 855, width is int clientWidth ? 8000 - clientWidth : 0, 0));
        var saved = Save(form);
        Measurement(saved, "ClientLeft", 60);
        Measurement(saved, "ClientTop", 345);
        Measurement(saved, "ClientWidth", width);
        Measurement(saved, "ClientHeight", null);
        Measurement(saved, "Left", 1200);
        Measurement(saved, "Top", 1200);
        Measurement(saved, "Width", 8000);
        Measurement(saved, "Height", 5000);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void An_untitled_non_sizable_frame_keeps_its_outer_lines(int style)
    {
        var form = Load(OuterWithClientPosition + $"BorderStyle = {style}\r\nCaption = \"\"\r\n");
        CheckHeldSize(form);
    }

    [Fact]
    public void A_fixed_frame_with_no_control_box_keeps_its_outer_lines()
    {
        var form = Load(OuterWithClientPosition + "BorderStyle = 1\r\nCaption = \"Form1\"\r\nControlBox = 0\r\n");
        CheckHeldSize(form);
    }

    [Theory]
    [InlineData("Caption = \"\"\r\nControlBox = unreadable\r\n", false)]
    [InlineData("Caption = \"\"\r\nControlBox = 0\r\ncontrolbox = -1\r\n", false)]
    [InlineData("Caption = Form1\r\nControlBox = 0\r\n", true)]
    public void An_invalid_caption_or_an_unreadable_or_repeated_control_box_does_not_supply_a_frame(
        string properties, bool invalidCaption)
    {
        var sink = new CollectingSink();
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            "VERSION 5.00\r\nBegin VB.Form Form1\r\n" + OuterWithClientPosition + properties
            + "End\r\nAttribute VB_Name = \"Form1\"\r\n", sink)!;
        if (invalidCaption)
            sink.Errors.Should().ContainSingle().Which.Should().Contain("had an invalid value");
        CheckHeldSize(form);
    }

    // #6229's captioned sizable frame doesn't read ControlBox, since cb0 gave it the same frame (oracle PR #6698).
    [Theory]
    [InlineData("ControlBox = unreadable\r\n")]
    [InlineData("ControlBox = 0\r\ncontrolbox = -1\r\n")]
    public void An_unreadable_or_repeated_control_box_keeps_the_captioned_sizable_frame(string properties)
    {
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            "VERSION 5.00\r\nBegin VB.Form Form1\r\nCaption = \"Form1\"\r\n" + OuterWithClientPosition + properties
            + "End\r\nAttribute VB_Name = \"Form1\"\r\n", new CollectingSink())!;
        form.HasOuterRectangleOnDisk.Should().BeTrue();
        var root = form.Components[0];
        root.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(1320 / 15d);
        root.GetPropertyOrDefault(VBProperties.TopProperty).Should().Be(1665 / 15d);
        root.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(7755 / 15d);
        root.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(4410 / 15d);
        form.HeldOuterLines.Width.Should().BeNull();
        form.HeldOuterLines.Height.Should().BeNull();
    }

    private sealed class CollectingSink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }

    private static void CheckHeldSize(FormDefinition form)
    {
        form.HasOuterRectangleOnDisk.Should().BeFalse();
        form.HeldOuterLines.Width.Should().Be("Width = 8000");
        form.HeldOuterLines.Height.Should().Be("Height = 5000");
        var saved = new FormSerializer().Serialize(form, "Form1.frm").frmText.ReplaceLineEndings("\n").Split('\n');
        Measurement(saved, "ClientWidth", null);
        Measurement(saved, "ClientHeight", null);
        Measurement(saved, "Width", 8000);
        Measurement(saved, "Height", 5000);
    }

    [Theory]
    [InlineData(OuterWithClientPosition + "MDIChild = -1\r\nBegin VB.Menu Menu1\r\nCaption = \"File\"\r\nEnd\r\n", "a menu")]
    [InlineData(OuterWithClientPosition + "MDIChild = -1\r\nClientHeight = 2010\r\n", "an MDIChild line set to true")]
    [InlineData(OuterWithClientPosition + "ClientHeight = 2010\r\nBorderStyle = 1\r\n", "ClientHeight without ClientWidth")]
    [InlineData(OuterWithClientPosition + "ClientWidth = 4800\r\nBorderStyle = 1\r\n", "ClientWidth without ClientHeight in this frame")]
    [InlineData(OuterWithClientPosition + "BorderStyle = 1\r\nScaleMode = 3\r\n", "BorderStyle = 1 with no Caption")]
    [InlineData(OuterWithClientPosition + "BorderStyle = 1\r\nCaption = \"Form1\"\r\nControlBox = 0\r\n", "ControlBox = 0 with BorderStyle = 1")]
    [InlineData(OuterWithClientPosition + "Caption = \"Form1\"\r\nScaleMode = 3\r\nWidth = 8000\r\n", "a ScaleMode other than twips")]
    [InlineData("Width = 8000\r\n", "these window size lines")]
    public void An_underived_rectangle_records_the_first_unmeasured_case(string properties, string reason)
    {
        var form = Load(properties);
        form.OuterSizeUnmeasuredReason.Should().Be(reason);
        var reloaded = Load(Client);
        reloaded.AdoptFidelityState(form);
        reloaded.OuterSizeUnmeasuredReason.Should().Be(reason);
        reloaded.AdoptFidelityState(Load(Client));
        reloaded.OuterSizeUnmeasuredReason.Should().BeNull();
    }

    [Theory]
    [InlineData("Left = 1200\r\n", "", 0, 8000, 5000)]
    [InlineData("Left = 1200", "Left = 1200.5", 1140.5, 8000, 5000)]
    [InlineData("Left = 1200", "Left = -15", -75, 8000, 5000)]
    [InlineData("Left = 1200", "Left = 2147483520", 2147483460, 8000, 5000)]
    [InlineData("Width = 8000", "Width = 1785", 1140, 1785, 5000)]
    [InlineData("Width = 8000", "Width = 30000", 1140, 30000, 5000)]
    [InlineData("Height = 5000", "Height = 20000", 1140, 8000, 20000)]
    [InlineData(Outer, "Height = 20000\r\nLeft = 1200\r\nTop = 1200\r\nWidth = 30000\r\n", 1140, 30000, 20000)]
    public void Outer_lines_outside_the_gate_keep_the_existing_rectangle(
        string line, string replacement, double leftOffset, int width, int height)
    {
        var form = Load("Caption = \"Form1\"\r\n" + OuterWithClientPosition.Replace(line, replacement, StringComparison.Ordinal));

        form.OuterRect.Should().Be(new RootOuterRect(leftOffset, 855, 0, 0));
        var saved = Save(form);
        Measurement(saved, "ClientLeft", 60);
        Measurement(saved, "ClientTop", 345);
        Measurement(saved, "ClientWidth", null);
        Measurement(saved, "ClientHeight", null);
        Measurement(saved, "Left", 60 + leftOffset);
        Measurement(saved, "Top", 1200);
        Measurement(saved, "Width", width);
        Measurement(saved, "Height", height);
    }

    [Theory]
    [InlineData("ClientHeight = 2010\r\nClientLeft = 60\r\nClientTop = 345\r\n")]
    [InlineData("ClientWidth = 4800\r\nClientLeft = 60\r\nClientTop = 345\r\n")]
    [InlineData("")]
    [InlineData("ClientHeight = 2010\r\nClientLeft = 3000\r\nClientTop = 4000\r\nStartUpPosition = 0\r\n")]
    [InlineData("ClientHeight = 2010\r\nClientLeft = 3000\r\nClientTop = 4000\r\nStartUpPosition = 3\r\n")]
    [InlineData("ClientWidth = 4800\r\nClientLeft = 3000\r\nClientTop = 4000\r\nStartUpPosition = 0\r\n")]
    [InlineData("MDIChild = -1\r\n")]
    [InlineData("ScaleMode = 1\r\n")]
    // Shapes that gave the same four values (oracle PR #6247).
    [InlineData("BorderStyle = 5\r\nClientHeight = 2010\r\n")]
    [InlineData("Caption = \"Form1\"\r\nClientHeight = 2010\r\nControlBox = 0\r\n")]
    [InlineData("ClientHeight = 2010\r\nScaleHeight = 2010\r\nScaleWidth = 4800\r\n")]
    [InlineData("ClientHeight = 2010\r\nWindowState = 2\r\n")]
    public void Missing_client_size_resets_the_entire_rectangle(string properties)
    {
        var form = Load(properties);
        var root = form.Components[0];
        root.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(8);
        root.GetPropertyOrDefault(VBProperties.TopProperty).Should().Be(31);
        root.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(304);
        root.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(201);
        var saved = Save(form);
        Measurement(saved, "ClientLeft", 120);
        Measurement(saved, "ClientTop", 465);
        Measurement(saved, "ClientWidth", 4560);
        Measurement(saved, "ClientHeight", 3015);
    }

    // #7675, VB6 SP6 native and p-code at 96 DPI (oracle PR #7676).
    [Theory]
    [InlineData(1, 3000, VBStartupPosition.StartUpManual, 0, 0)]
    [InlineData(0, 3000, VBStartupPosition.StartUpManual, 0, 0)]
    [InlineData(-100, 3000, VBStartupPosition.StartUpManual, 0, 0)]
    [InlineData(4000, 0, VBStartupPosition.StartUpManual, 0, 0)]
    [InlineData(4000, -100, VBStartupPosition.StartUpManual, 0, 0)]
    [InlineData(-100, 3000, VBStartupPosition.StartUpScreen, 5280, 3960)]
    public void Undersized_client_dimension_resets_the_entire_rectangle(
        int clientWidth, int clientHeight, VBStartupPosition startup, int left, int top)
    {
        var root = Load(SavedClientRectangle(clientWidth, clientHeight, startup)).Components[0];
        var chrome = FormChrome.Read(root, menu: false);
        var (across, down) = FormFrame.Of(chrome.BorderStyle, chrome.CaptionBar, menu: false);
        var width = root.GetPropertyOrDefault(VBProperties.WidthProperty) * 15 + across;
        var height = root.GetPropertyOrDefault(VBProperties.HeightProperty) * 15 + down;
        width.Should().Be(4800);
        height.Should().Be(3600);

        root.GetPropertyOrDefault(VBProperties.StartUpPositionProperty).Should().Be(startup);
        if (startup == VBStartupPosition.StartUpScreen)
        {
            (FormPosition.Centred(0, 1024, width, 1) * 15).Should().Be(left);
            (FormPosition.Centred(0, 768, height, 1) * 15).Should().Be(top);
        }
        else
        {
            (root.GetPropertyOrDefault(VBProperties.LeftProperty) * 15 - across / 2).Should().Be(left);
            (root.GetPropertyOrDefault(VBProperties.TopProperty) * 15 - (down - across / 2)).Should().Be(top);
        }
    }

    // #7675's one-pixel rows kept their client rectangle. The probe's session 0 frame is smaller than FormFrame's themed frame.
    [Theory]
    [InlineData(15, 3000)]
    [InlineData(4000, 15)]
    public void One_pixel_client_dimension_keeps_the_saved_rectangle(int width, int height)
    {
        var root = Load(SavedClientRectangle(width, height, VBStartupPosition.StartUpManual)).Components[0];
        (root.GetPropertyOrDefault(VBProperties.LeftProperty) * 15).Should().Be(9000);
        (root.GetPropertyOrDefault(VBProperties.TopProperty) * 15).Should().Be(6000);
        (root.GetPropertyOrDefault(VBProperties.WidthProperty) * 15).Should().BeApproximately(width, 1e-9);
        (root.GetPropertyOrDefault(VBProperties.HeightProperty) * 15).Should().BeApproximately(height, 1e-9);
    }

    // Widths of 2 to 14 twips and heights of 1 to 14 weren't measured (#6229). These keep the saved rectangle, as before #7675.
    [Theory]
    [InlineData(2, 3000)]
    [InlineData(14, 3000)]
    [InlineData(4000, 1)]
    [InlineData(4000, 14)]
    public void An_unmeasured_client_dimension_under_a_pixel_keeps_the_saved_rectangle(int width, int height) =>
        One_pixel_client_dimension_keeps_the_saved_rectangle(width, height);

    [Fact]
    public void A_control_on_the_form_does_not_stop_the_default_rectangle()
    {
        var root = Load(SavedClientRectangle(-100, 3000, VBStartupPosition.StartUpManual)
            + "Begin VB.CommandButton Command1\r\nHeight = 375\r\nLeft = 0\r\nTop = 0\r\nWidth = 1200\r\nEnd\r\n").Components[0];
        root.GetPropertyOrDefault(VBProperties.WidthProperty).Should().BePositive();
    }

    // Only a VB.Form's negative size is refused. These loaded before #7675, and VB6 wasn't measured (#6229).
    [Theory]
    [InlineData("VB.UserControl")]
    [InlineData("VB.PropertyPage")]
    [InlineData("VB.MDIForm")]
    public void Another_designer_with_a_negative_client_dimension_still_loads(string root)
    {
        var sink = new CollectingSink();
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            $"VERSION 5.00\r\nBegin {root} Root1\r\nClientWidth = -100\r\nClientHeight = 3000\r\nEnd\r\nAttribute VB_Name = \"Root1\"\r\n", sink)
            .Should().NotBeNull();
        sink.Errors.Should().NotContain(e => e.Contains("#6229"));
    }

    // The outer rectangle supplies the size when ClientHeight is absent, so the client width isn't used.
    [Fact]
    public void A_negative_client_width_the_outer_rectangle_replaces_is_not_refused()
    {
        var root = Load("Caption = \"Form1\"\r\nClientWidth = -100\r\nHeight = 5000\r\nLeft = 1200\r\nTop = 1200\r\nWidth = 8000\r\n").Components[0];
        (root.GetPropertyOrDefault(VBProperties.WidthProperty) * 15).Should().Be(7755);
        (root.GetPropertyOrDefault(VBProperties.HeightProperty) * 15).Should().Be(4410);
    }

    private static string SavedClientRectangle(int width, int height, VBStartupPosition startup) => FormattableString.Invariant(
        $"Caption = \"Form1\"\r\nClientLeft = 9000\r\nClientTop = 6000\r\nClientWidth = {width}\r\nClientHeight = {height}\r\nStartUpPosition = {(int)startup}\r\n");

    [Theory]
    [InlineData("ClientWidth", "-100.0", "ClientHeight = 3000\r\n")]
    [InlineData("ClientHeight", "-100", "ClientWidth = 4000\r\n")]
    public void A_form_with_a_menu_refuses_a_negative_saved_client_dimension(string property, string value, string otherDimension)
    {
        var sink = new CollectingSink();
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            $"VERSION 5.00\r\nBegin VB.Form Form1\r\n{property} = {value}\r\n{otherDimension}"
            + "Begin VB.Menu Menu1\r\nCaption = \"File\"\r\nEnd\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n", sink);

        form.Should().BeNull();
        sink.Errors.Should().Equal($"Failed to load form Form1: {property} = {value} (#6229)");
    }

    [Theory]
    [InlineData("ClientLeft", "60")]
    [InlineData("ClientTop", "345")]
    public void Missing_positions_hold_zero_and_save_no_line(string name, string value)
    {
        // VB6 saves zero lines for these omissions. HexIDE's writer is tracked in #6229.
        var form = Load(Client.Replace($"{name} = {value}\r\n", "", StringComparison.Ordinal) +
            Control("CommandButton", "Width = 1200\r\nHeight = 480\r\n"));
        var prop = name == "ClientLeft" ? VBProperties.LeftProperty : VBProperties.TopProperty;
        form.Components[0].GetPropertyOrDefault(prop).Should().Be(0);
        form.Components[1].GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(0);
        form.Components[1].GetPropertyOrDefault(VBProperties.TopProperty).Should().Be(0);
        var saved = Save(form);
        Measurement(saved, name, null);
        Measurement(saved, "Left", null);
        Measurement(saved, "Top", null);
    }

    [Theory]
    [InlineData("Timer", "", 28)]
    // A checkbox ListBox held 285 in MS Sans Serif 8.25 (oracle PR #6247), not the row rule's 450 (#6229).
    [InlineData("ListBox", "Style = 1\r\n", 0)]
    public void Timer_and_checkbox_list_keep_their_existing_size(string type, string properties, int pixels)
    {
        var form = Load(Client + Control(type, properties));
        var control = form.Components[1];
        control.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(pixels);
        control.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(pixels);
        var saved = Save(form);
        Measurement(saved, "Width", null);
        Measurement(saved, "Height", null);
    }

    // VB6 gave these frames other values (oracle PR #6247): BorderStyle 0 held 0, 0, 4800 and 3600; 1, 3 and 4 held
    // 45, 390, 4710 and 3165; a menu 225, 870, 4560 and 3015; and no title bar 120, 120, 4560 and 3360 (#6229).
    [Theory]
    [InlineData("BorderStyle = 0\r\n", "")]
    [InlineData("BorderStyle = 1\r\n", "")]
    [InlineData("BorderStyle = 3\r\n", "")]
    [InlineData("BorderStyle = 4\r\n", "")]
    [InlineData("", "Begin VB.Menu mnuFile\r\nCaption = \"&File\"\r\nEnd\r\n")]
    [InlineData("Caption = \"\"\r\nControlBox = 0\r\n", "")]
    public void Other_frames_keep_the_existing_client_handling(string properties, string children)
    {
        var form = Load(properties + "ClientHeight = 2010\r\nClientLeft = 60\r\nClientTop = 345\r\n" + children);
        var root = form.Components[0];
        root.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(4);
        root.GetPropertyOrDefault(VBProperties.TopProperty).Should().Be(23);
        root.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(0);
        root.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(134);
        var saved = Save(form);
        Measurement(saved, "ClientLeft", 60);
        Measurement(saved, "ClientTop", 345);
        Measurement(saved, "ClientWidth", null);
        Measurement(saved, "ClientHeight", 2010);
    }

    // VB6 SP6 native and p-code loads at 96 DPI, probes zd6229 and zf6229 (oracle PR #7663, #6229).
    [Theory]
    [InlineData("ListBox", "Width = 1215\r\n", UserControlClient, 1215, 450)]
    [InlineData("TextBox", "", UserControlClient, 1200, 480)]
    [InlineData("ComboBox", "Style = 2\r\n", UserControlClient, 1200, 315)]
    [InlineData("CommandButton", "", UserControlClient, 1200, 480)]
    [InlineData("Label", "", "", 1200, 480)]
    public void Omitted_sizes_on_a_twips_UserControl_load_and_save(string type, string properties, string client, int width, int height)
    {
        var part = Load(client + Control(type, Position + properties), "UserControl");
        using var scope = new AssertionScope();
        Size(part.Components[1], Save(part, "Form1.ctl"), width, height);
    }

    // The ListBox measured on a UserControl had none of these lines, and the loaded-height oracle leaves them unmeasured (#6229).
    [Theory]
    [InlineData("Appearance = 0\r\n")]
    [InlineData("MultiSelect = 1\r\n")]
    [InlineData("Columns = 1\r\n")]
    [InlineData("Style = 1\r\n")]
    public void An_unmeasured_ListBox_on_a_twips_UserControl_keeps_its_missing_height(string line)
    {
        var part = Load(UserControlClient + Control("ListBox", Position + "Width = 1215\r\n" + line), "UserControl");
        using var scope = new AssertionScope();
        Size(part.Components[1], Save(part, "Form1.ctl"), 1215, null);
    }

    [Theory]
    [InlineData("UserControl1", UserControlClient, "UC1", "Width = 3600\r\nHeight = 2400\r\n_ExtentX = 6350\r\n_ExtentY = 4233\r\n", 3600, 2400)]
    [InlineData("UserControl1", UserControlClient, "UA", "", 3000, 1125)]
    [InlineData("UserControl2", "", "UC2", "", 3000, 1125)]
    [InlineData("UserControl2", "", "UC", "_ExtentX = 3528\r\n_ExtentY = 1764\r\n", 3000, 1125)]
    [InlineData("UserControl2", "", "UB", "Width = 2000\r\nHeight = 1000\r\n_ExtentX = 3528\r\n_ExtentY = 1764\r\n", 2000, 1000)]
    [InlineData("UserControl1", UserControlClient, "UD", "Width = 2000\r\nHeight = 1000\r\n", 2000, 1000)]
    [InlineData("UserControl1", UserControlClient, "WidthOnly", "Width = 2000\r\n", 2000, null)]
    [InlineData("UserControl2", "", "HeightAndExtents", "Height = 1000\r\n_ExtentX = 3528\r\n_ExtentY = 1764\r\n", null, 1000)]
    public void Project_UserControl_instance_sizes_load_and_save(string type, string client, string name, string properties, int? width, int? height)
    {
        var form = LoadPlacement(type, client, Client, $"Begin P.{type} {name}\r\n{Position}{properties}End\r\n");

        using var scope = new AssertionScope();
        var saved = Save(form);
        Size(form.Components[1], saved, width, height);
        foreach (var extent in new[] { "_ExtentX", "_ExtentY" })
            saved.Select(line => line.TrimStart()).Where(line => line.StartsWith(extent + " ", StringComparison.Ordinal))
                .Should().Equal(properties.Split("\r\n").Where(line => line.StartsWith(extent + " ", StringComparison.Ordinal)));
    }

    // VB6 read 3000 x 1125 only for a placement directly on a twips form without outer geometry (#6229).
    [Theory]
    [InlineData(PixelClient + PixelScale, false)]
    [InlineData(OuterWithClientPosition, false)]
    [InlineData(Client, true)]
    public void A_project_UserControl_off_the_measured_placement_keeps_its_missing_size(string formLines, bool inFrame)
    {
        var placement = $"Begin P.UserControl2 UA\r\n{Position}End\r\n";
        if (inFrame)
            placement = Control("Frame", Position + "Width = 3600\r\nHeight = 2400\r\n" + placement);
        var form = LoadPlacement("UserControl2", "", formLines, placement);

        var userControl = form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "UA");
        var block = Save(form).SkipWhile(line => !line.Contains("Begin P.UserControl2 ", StringComparison.Ordinal))
            .TakeWhile(line => line.Trim() != "End").ToArray();
        block.Should().NotBeEmpty();
        using var scope = new AssertionScope();
        Size(userControl, block, null, null);
    }

    private static FormDefinition LoadPlacement(string type, string client, string formLines, string placement)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var reader = new FormDeserializer();
        var part = reader.Deserialize(project, $"VERSION 5.00\r\nBegin VB.UserControl {type}\r\n{client}End\r\n", new Sink())!;
        var qualifiedType = $"P.{type}";
        var registry = new Dictionary<string, ComponentBaseClass>();
        registry.Add(qualifiedType, UserControlComponentClass.ForModule(qualifiedType, part, registry));
        return reader.Deserialize(project, $"VERSION 5.00\r\nBegin VB.Form Form1\r\n{formLines}{placement}End\r\n",
            new Sink(), extraComponents: registry)!;
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("X2 = 2000\r\n", 2000)]
    public void Omitted_Line_endpoints_read_as_zero(string secondEndpoint, int x2)
    {
        var form = Load(Client + Control("Line", "X1 = 120\r\nY1 = 1800\r\n" + secondEndpoint));
        var line = form.Components[1];
        line.GetPropertyOrDefault(VBProperties.X2Property).Should().Be(x2);
        line.GetPropertyOrDefault(VBProperties.Y2Property).Should().Be(0);
    }

    [Fact]
    public void TextBox_inside_a_Frame_on_a_UserControl_keeps_its_missing_dimensions()
    {
        var part = Load(UserControlClient + Control("Frame", Control("TextBox", "")), "UserControl");
        Size(part.Components[2], Save(part, "Form1.ctl"), null, null);
    }

    [Theory]
    [InlineData("CheckBox", "", "UserControl", "")]
    [InlineData("TextBox", "", "UserControl", "ScaleMode = 3\r\n")]
    [InlineData("TextBox", "", "UserControl", "Left = 60\r\n")]
    [InlineData("TextBox", "", "UserControl", "BeginProperty Font\r\nName = \"Arial\"\r\nSize = 12\r\nWeight = 400\r\nItalic = 0\r\nEndProperty\r\n")]
    [InlineData("CommandButton", "", "PropertyPage", "")]
    [InlineData("PictureBox", "", "MDIForm", "")]
    [InlineData("CommandButton", "", "Form", "ScaleMode = 3\r\n")]
    [InlineData("CommandButton", "", "Form", "Left = 60\r\n")]
    public void Unmeasured_classes_and_roots_keep_their_existing_size(string type, string properties, string root, string rootProperties)
    {
        // These exclusions keep the existing reader and writer behavior (#6229).
        var form = Load(rootProperties + Control(type, properties), root);
        var saved = Save(form);
        Size(form.Components[1], saved, null, null);
        form.Components[0].GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(0);
        form.Components[0].GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(0);
        Measurement(saved, "ClientWidth", null);
        Measurement(saved, "ClientHeight", null);
    }
}
