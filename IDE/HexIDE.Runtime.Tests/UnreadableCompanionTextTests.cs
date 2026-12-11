using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions.Execution;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

public class UnreadableCompanionTextTests
{
    private const string Citation = "\"Form1.frx\":0000";
    private const string LineBreakRecord = "0600000061620D0A6364";
    private const string Unsupported = "HexIDE doesn't read this property from a record (#6731)";
    private const string Malformed = "the record is malformed (#6731)";
    private const string OutsideAscii = "its text is outside ASCII (#6771)";

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }

    private static FormDefinition Load(string source, Sink sink, byte[]? record = null) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink,
            record is null ? null : FrxDeserializer.Read(record, source))!;

    private static string Form(string type, string properties) =>
        "VERSION 5.00\r\n"
        + "Begin VB.Form Form1 \r\n"
        + "   ClientHeight    =   3300\r\n"
        + "   ClientWidth     =   4000\r\n"
        + $"   Begin VB.{type} Ctl1 \r\n"
        + properties
        + "   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";

    private static ComponentInstance Control(FormDefinition form) =>
        form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Ctl1");

    // #6731's five measured HexIDE rows and its Dropdown List exception (VB6 oracle #926).
    // #6687 moved the readable ToolTipText and Text records into the round-trip cases below.
    [Theory]
    [InlineData("TextBox", "Text", "$", "040000006162E963", OutsideAscii)]
    [InlineData("Label", "Caption", "", null, Unsupported)]
    [InlineData("Label", "Tag", "", "0661620D0A6364", Unsupported)]
    [InlineData("ComboBox", "Text", "$", LineBreakRecord, Unsupported, "      Style = 2\r\n")]
    [InlineData("TextBox", "Text", "$", null, "the .frx file has no record there (#6731)")]
    [InlineData("TextBox", "Text", "$", "E9", Malformed)]
    [InlineData("TextBox", "Text", "$", "00000100E9", Malformed)]
    [InlineData("TextBox", "Text", "$", "oversized", "its text is over 65,535 characters (#6731)")]
    [InlineData("TextBox", "Text", "$", "0100000000", "its text holds a NUL HexIDE can't save (#6731)")]
    public void An_unreadable_citation_is_left_unset_and_marked(
        string type, string property, string marker, string? record, string cause, string otherProperties = "")
    {
        var sink = new Sink();
        var bytes = record == "oversized" ? new byte[4 + 65536] : record is null ? null : Convert.FromHexString(record);
        if (record == "oversized")
        {
            bytes![2] = 1;
            bytes[4] = 0xE9; // The length takes precedence over a non-ASCII byte (#6731).
        }
        var form = Load(Form(type, $"      {property} = {marker}{Citation}\r\n" + otherProperties), sink,
            bytes);
        var control = Control(form);
        var propertyClass = control.BaseClass.PropertiesByName[property];

        using var scope = new AssertionScope();
        control.TryGetBoxedProperty(propertyClass, out var value).Should().BeFalse("the form held {0}", value);
        control.GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().ContainSingle()
            .Which.Should().Be(new KeyValuePair<string, string>(property, cause));
        control.UnknownRawProperties.Should().NotContain(raw => raw.Name == property);
        sink.Errors.Should().BeEmpty();
        form.CanSaveFaithfully.Should().BeFalse();
        form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.UnreproducibleBinaryContent);
    }

    [Theory]
    [InlineData("Caption")]
    [InlineData("Tag")]
    public void An_unreadable_dollar_citation_is_carried_and_marked_for_a_run(string property)
    {
        var sink = new Sink();
        var line = "      " + property.PadRight(16) + "=   $" + Citation;
        var record = Convert.FromHexString("01000000E9");
        var form = Load(Form("Label", line + "\r\n"), sink, record);

        sink.Errors.Should().Equal($"Property {property} in Ctl1 had an invalid value.");
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (text, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        text.ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
        binary.Should().Equal(record);
        Control(form).GetPropertyOrDefault(FormDeserializer.CarriedUnreadableCompanionPropertiesProperty).Should().ContainSingle()
            .Which.Should().Be(new KeyValuePair<string, string>(property, OutsideAscii));
    }

    // VB6 SP6 designer saves, oracle PRs #6699 and #6747 (#6687).
    [Theory]
    [InlineData("CommandButton", "ToolTipText")]
    [InlineData("ComboBox", "Text")]
    [InlineData("Label", "Tag")]
    public void A_dollar_prefixed_record_loads_and_saves_as_text(string type, string property)
    {
        var sink = new Sink();
        var line = "      " + property.PadRight(16) + "=   $" + Citation;
        var record = Convert.FromHexString(LineBreakRecord);
        var form = Load(Form(type, line + "\r\n"), sink, record);
        var control = Control(form);

        control.GetBoxedPropertyOrDefault(control.BaseClass.PropertiesByName[property]).Should().Be("ab\r\ncd");
        control.GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().BeNull();
        sink.Errors.Should().BeEmpty();
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (text, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        text.Should().NotContain("\0");
        text.ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
        binary.Should().Equal(record);
    }

    // Review of #6731: a record a carried line also cites counts as captured, so the count alone kept such a form
    // saveable, and its save dropped the marked property's line.
    [Theory]
    [InlineData("Caption")]
    [InlineData("Tag")]
    public void A_marked_property_holds_the_form_unsaveable_when_a_carried_line_cites_the_same_record(string property)
    {
        var sink = new Sink();
        var form = Load(Form("Label", $"      {property} = {Citation}\r\n      Mystery = {Citation}\r\n"), sink,
            Convert.FromHexString("0661620D0A6364"));
        var control = Control(form);

        control.GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().ContainSingle()
            .Which.Should().Be(new KeyValuePair<string, string>(property, Unsupported));
        form.CanSaveFaithfully.Should().BeFalse();
        form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.UnreproducibleBinaryContent);
    }

    [Fact]
    public void A_menu_shortcut_and_quoted_Tag_still_load()
    {
        var sink = new Sink();
        var menu = Control(Load(Form("Menu", "      Shortcut = ^A\r\n      Tag = \"2407\"\r\n"), sink));

        menu.GetPropertyOrDefault(MenuComponentClass.ShortcutProperty).Should().Be("^A");
        menu.GetPropertyOrDefault(VBProperties.TagProperty).Should().Be("2407");
        menu.GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().BeNull();
        sink.Errors.Should().BeEmpty();
    }
}
