using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AwesomeAssertions.Execution;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 designer saves from oracle PRs #6686, #6699 and #6747 (#6687).
public class FormCompanionTextTests
{
    private const string Citation = "\"Form1.frx\":0000";
    private const string LineBreakRecord = "0600000061620D0A6364";
    private const string Client = "   ClientHeight = 3300\r\n   ClientWidth = 4000\r\n";
    private const string Outer = "   Left = 1200\r\n   Top = 1200\r\n   Width = 8000\r\n   Height = 5000\r\n";

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }

    private static string Form(string root, string controls = "") =>
        "VERSION 5.00\r\nBegin VB.Form Form1 \r\n" + root + controls + "End\r\nAttribute VB_Name = \"Form1\"\r\n";

    private static string ControlBlock(string type, string properties, string name = "Ctl1") =>
        $"   Begin VB.{type} {name} \r\n" + properties + "   End\r\n";

    private static string Source(string type, string line, string otherProperties = "") => type == "Form"
        ? Form(Client + "   " + line + "\r\n")
        : Form(Client, ControlBlock(type, "      " + line + "\r\n" + otherProperties));

    private static FormDefinition Load(string source, Sink sink, byte[]? companion = null) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink,
            companion is null ? null : FrxDeserializer.Read(companion, source))!;

    private static ComponentInstance Component(FormDefinition form, string type) => type == "Form"
        ? form.Components[0]
        : form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Ctl1");

    private static byte[] DollarRecord(string text)
    {
        var record = new byte[4 + text.Length];
        BinaryPrimitives.WriteInt32LittleEndian(record, text.Length);
        Encoding.ASCII.GetBytes(text, record.AsSpan(4));
        return record;
    }

    private static string PropertyLine(string type, string property, string value) =>
        (type == "Form" ? "   " : "      ") + property.PadRight(16) + "=   " + value;

    private static void CheckSave(FormDefinition form, string line, byte[]? record)
    {
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (text, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        text.Should().NotContain("\0");
        text.ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
        if (record is null)
            binary.Should().BeNull();
        else
            binary.Should().Equal(record);
    }

    [Theory]
    [InlineData("CommandButton", "Caption", "ab\r\ncd", LineBreakRecord)]
    [InlineData("CommandButton", "Caption", "ab\rcd", "0500000061620D6364")]
    [InlineData("Frame", "Caption", "ab\r\ncd", LineBreakRecord)]
    [InlineData("ComboBox", "Text", "ab\r\ncd", LineBreakRecord)]
    [InlineData("ComboBox", "Text", "ab\ncd", "0500000061620A6364")]
    [InlineData("CommandButton", "ToolTipText", "ab\r\ncd", LineBreakRecord)]
    [InlineData("CommandButton", "ToolTipText", "ab\rcd", "0500000061620D6364")]
    [InlineData("Label", "Tag", "ab\r\ncd", LineBreakRecord)]
    [InlineData("Label", "Tag", "ab\ncd", "0500000061620A6364")]
    [InlineData("CommandButton", "Caption", "abcd", "0400000061626364")]
    [InlineData("CommandButton", "ToolTipText", "abcd", "0400000061626364")]
    [InlineData("ComboBox", "Text", "abcd", "0400000061626364")]
    [InlineData("Label", "Tag", "abcd", "0400000061626364")]
    // HexIDE applies the same rule to these other owners. VB6 did not measure these combinations.
    [InlineData("TextBox", "ToolTipText", "ab\r\ncd", LineBreakRecord)]
    [InlineData("CommandButton", "Tag", "ab\r\ncd", LineBreakRecord)]
    public void Cited_text_loads_and_saves_for_the_property(string type, string property, string value, string hex)
    {
        var line = PropertyLine(type, property, "$" + Citation);
        var record = Convert.FromHexString(hex);
        var sink = new Sink();
        var form = Load(Source(type, line.TrimStart(), type == "ComboBox" ? "      Style = 0\r\n" : ""), sink, record);
        var component = Component(form, type);

        using var scope = new AssertionScope();
        component.GetBoxedPropertyOrDefault(component.BaseClass.PropertiesByName[property]).Should().Be(value);
        sink.Errors.Should().BeEmpty();
        if (value == "abcd")
            CheckSave(form, PropertyLine(type, property, "\"abcd\""), null);
        else
            CheckSave(form, line, record);
    }

    [Theory]
    [InlineData("Form", "Caption", 131)]
    [InlineData("CommandButton", "Caption", 131)]
    [InlineData("Frame", "Caption", 131)]
    [InlineData("CheckBox", "Caption", 131)]
    [InlineData("OptionButton", "Caption", 131)]
    [InlineData("CommandButton", "ToolTipText", 131)]
    [InlineData("ComboBox", "Text", 131)]
    [InlineData("Label", "Tag", 131)]
    [InlineData("CommandButton", "Caption", 130)]
    [InlineData("CommandButton", "ToolTipText", 130)]
    [InlineData("ComboBox", "Text", 130)]
    [InlineData("Label", "Tag", 130)]
    public void Quoted_text_uses_the_measured_length_threshold(string type, string property, int length)
    {
        var value = new string('A', length);
        var quoted = "\"" + value + "\"";
        var form = Load(Source(type, property + " = " + quoted, type == "ComboBox" ? "      Style = 0\r\n" : ""), new Sink());
        var component = Component(form, type);

        component.GetBoxedPropertyOrDefault(component.BaseClass.PropertiesByName[property]).Should().Be(value);
        if (length == 130)
            CheckSave(form, PropertyLine(type, property, quoted), null);
        else
            CheckSave(form, PropertyLine(type, property, "$" + Citation),
                [.. Convert.FromHexString("83000000"), .. Encoding.ASCII.GetBytes(value)]);
    }

    // These owners use the same save rule in HexIDE. VB6's line-break case was unmeasured for them.
    [Theory]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    [InlineData("Form")]
    public void A_caption_with_a_line_break_set_in_the_model_saves_as_a_record(string type)
    {
        var form = Load(Source(type, "Caption = \"abcd\""), new Sink());
        Component(form, type).SetProperty(VBProperties.CaptionProperty, "ab\r\ncd");

        CheckSave(form, PropertyLine(type, "Caption", "$" + Citation), Convert.FromHexString(LineBreakRecord));
    }

    // The twips frame was measured with a short title (oracle PR #6698, #6229).
    // HexIDE derives the same rectangle when a companion record supplies the title.
    [Fact]
    public void A_form_caption_from_a_companion_record_supplies_the_frame()
    {
        var title = new string('A', 131);
        var line = PropertyLine("Form", "Caption", "$" + Citation);
        var record = DollarRecord(title);
        var sink = new Sink();
        var form = Load(Form(line + "\r\n" + Outer), sink, record);
        var root = form.Components[0];

        using var scope = new AssertionScope();
        sink.Errors.Should().BeEmpty();
        root.GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(title);
        root.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(1320 / 15d);
        root.GetPropertyOrDefault(VBProperties.TopProperty).Should().Be(1665 / 15d);
        root.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(7755 / 15d);
        root.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(4410 / 15d);
        form.HasOuterRectangleOnDisk.Should().BeTrue();
        form.HeldOuterLines.Width.Should().BeNull();
        form.HeldOuterLines.Height.Should().BeNull();
        CheckSave(form, line, record);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_single_line_TextBox_record_that_would_quote_a_nul_keeps_the_form_unsaveable(bool withSecondRecord)
    {
        var controls = ControlBlock("TextBox", "      Text = $" + Citation + "\r\n");
        if (withSecondRecord)
            controls += ControlBlock("TextBox", "      Text = $\"Form1.frx\":0007\r\n", name: "Ctl2");
        byte[] record = [3, 0, 0, 0, 0x61, 0, 0x62];
        byte[] companion = withSecondRecord ? [.. record, .. DollarRecord(new string('A', 131))] : record;
        var form = Load(Form(Client, controls), new Sink(), companion);
        var box = Component(form, "TextBox");

        using var scope = new AssertionScope();
        box.TryGetBoxedProperty(VBProperties.TextProperty, out _).Should().BeFalse();
        box.GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().ContainSingle().Which.Key.Should().Be("Text");
        form.CanSaveFaithfully.Should().BeFalse();
        form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.UnreproducibleBinaryContent);
        // The normal save uses the gate above. Even a direct render should not throw or contain a raw NUL.
        var (text, _) = new FormSerializer().Serialize(form, "Form1.frm");
        text.Should().NotContain("\0");
    }

    [Theory]
    [InlineData("03610962", "a\tb", "", "      MultiLine = -1\r\n", true)]
    [InlineData("03610062", "a\0b", "", "      MultiLine = -1\r\n", true)]
    [InlineData("03000000610962", "a\tb", "$", "", false)]
    public void A_TextBox_that_can_save_the_text_still_reads_its_record(
        string hex, string value, string marker, string otherProperties, bool multiLine)
    {
        var line = PropertyLine("TextBox", "Text", marker + Citation);
        var record = Convert.FromHexString(hex);
        var form = Load(Source("TextBox", line.TrimStart(), otherProperties), new Sink(), record);

        Component(form, "TextBox").GetPropertyOrDefault(VBProperties.TextProperty).Should().Be(value);
        if (multiLine)
            CheckSave(form, line, record);
        else
            CheckSave(form, PropertyLine("TextBox", "Text", "\"a\tb\""), null);
    }

    public static TheoryData<string, string, string, string> UnreadableRecords()
    {
        var rows = new TheoryData<string, string, string, string>();
        foreach (var (type, property) in new (string, string)[]
        {
            ("Form", "Caption"), ("Label", "Caption"), ("CommandButton", "Caption"), ("Frame", "Caption"),
            ("CheckBox", "Caption"), ("OptionButton", "Caption"), ("CommandButton", "ToolTipText"),
            ("TextBox", "ToolTipText"), ("Label", "Tag"), ("CommandButton", "Tag"), ("ComboBox", "Text"),
        })
        {
            rows.Add(type, property, "", "0461626364");
            rows.Add(type, property, "$", "01000000E9");
            rows.Add(type, property, "$", "0500000061626364");
            rows.Add(type, property, "$", "03000000610062");
        }
        rows.Add("Menu", "Caption", "$", LineBreakRecord);
        return rows;
    }

    [Theory]
    [MemberData(nameof(UnreadableRecords))]
    public void Unreadable_records_keep_their_existing_load_and_save_path(
        string type, string property, string marker, string hex)
    {
        var record = Convert.FromHexString(hex);
        var line = PropertyLine(type, property, marker + Citation);
        var sink = new Sink();
        var form = Load(Source(type, line.TrimStart()), sink, record);
        var component = Component(form, type);
        var propertyClass = component.BaseClass.PropertiesByName[property];

        using var scope = new AssertionScope();
        component.TryGetBoxedProperty(propertyClass, out _).Should().BeFalse();
        if (marker == "$" && property is "Caption" or "Tag")
        {
            var name = component.GetPropertyOrDefault(VBProperties.NameProperty);
            sink.Errors.Should().Equal($"Property {property} in {name} had an invalid value.");
            component.GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().BeNull();
            CheckSave(form, line, record);
        }
        else
        {
            sink.Errors.Should().BeEmpty();
            component.GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().ContainSingle().Which.Key.Should().Be(property);
            form.CanSaveFaithfully.Should().BeFalse();
            form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.UnreproducibleBinaryContent);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_numeric_Tag_still_saves_as_a_bare_number(bool setInModel)
    {
        var line = PropertyLine("Label", "Tag", "12");
        var sink = new Sink();
        var form = Load(Source("Label", setInModel ? "Tag = \"abcd\"" : line.TrimStart()), sink);
        var label = Component(form, "Label");

        if (setInModel)
        {
            label.SetProperty(VBProperties.TagProperty, 12);
            sink.Errors.Should().BeEmpty();
        }
        else
        {
            label.TryGetBoxedProperty(VBProperties.TagProperty, out _).Should().BeFalse();
            sink.Errors.Should().Equal("Property Tag in Ctl1 had an invalid value.");
        }
        CheckSave(form, line, null);
    }
}
