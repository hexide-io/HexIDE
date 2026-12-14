using System;
using System.Linq;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// #6775: a TextBox's MultiLine is a modelled property, so the designer can set it. VB6 SP6 writes `MultiLine = -1 'True`
// in the sorted run, or no line for a single-line box (corpus/designer/textbox/Form4.frm, saved by VB6 unchanged).
public class TextBoxMultiLineTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    private const string MultiLineTrue = "      MultiLine       =   -1  'True\r\n";

    // Empty text is quoted whether or not the box is multi-line, so every fixture saves as it was written.
    private static string Source(string multiLineLine, string text = "\"\"") =>
        "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   ClientHeight    =   3015\r\n   ClientWidth     =   4560\r\n"
        + "   Begin VB.TextBox Text1 \r\n      Height          =   735\r\n      Left            =   120\r\n"
        + multiLineLine
        + "      TabIndex        =   0\r\n      Text            =   " + text + "\r\n      Top             =   120\r\n"
        + "      Width           =   1215\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";

    private static FormDefinition Load(string source) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink())!;

    private static ComponentInstance Box(FormDefinition form) =>
        form.Components.Single(c => c.BaseClass is TextBoxComponentClass);

    // The TextBox's block, as the save writes it: the form's own lines gain the ones VB6 writes for a root.
    private static string Save(FormDefinition form) => Block(new FormSerializer().Serialize(form, "Form1.frm").Item1);

    private static string Block(string text)
    {
        var start = text.IndexOf("   Begin VB.TextBox", StringComparison.Ordinal);
        return text[start..(text.IndexOf("   End\r\n", start, StringComparison.Ordinal) + 7)];
    }

    [Fact]
    public void A_box_saved_multi_line_reads_True_from_the_property_and_saves_its_line_in_place()
    {
        var source = Source(MultiLineTrue);
        var form = Load(source);

        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        Box(form).TryGetProperty(VBProperties.MultiLineProperty, out var multiLine).Should().BeTrue();
        multiLine.Should().BeTrue();
        Box(form).UnknownRawProperties.Should().NotContain(raw => raw.Name == "MultiLine");
        TextBoxComponentClass.IsMultiLine(Box(form)).Should().BeTrue();
        Save(form).Should().Be(Block(source));
    }

    [Fact]
    public void A_box_saved_without_the_line_is_single_line_and_saves_none()
    {
        var source = Source("");
        var form = Load(source);

        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        Box(form).GetPropertyOrDefault(VBProperties.MultiLineProperty).Should().BeFalse();
        TextBoxComponentClass.IsMultiLine(Box(form)).Should().BeFalse();
        Save(form).Should().Be(Block(source));
    }

    // The Properties window and automation's get_form_controls read these rows. The issue found none for MultiLine.
    [Theory]
    [InlineData("", "False")]
    [InlineData(MultiLineTrue, "True")]
    public void The_property_rows_list_MultiLine_as_a_settable_Boolean(string multiLineLine, string shown)
    {
        var rows = PropertyText.Rows(Box(Load(Source(multiLineLine))));

        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        var row = rows.Should().ContainSingle(r => r.Name == "MultiLine").Which;
        row.Value.Should().Be(shown);
        row.Settable.Should().BeTrue();
        PropertyText.TryParse(VBProperties.MultiLineProperty, "True", out var parsed).Should().BeTrue();
        parsed.Should().Be(true);
    }

    [Fact]
    public void Making_a_box_multi_line_writes_the_line_between_Left_and_TabIndex()
    {
        var form = Load(Source(""));
        Box(form).SetProperty(VBProperties.MultiLineProperty, true);

        Save(form).Should().Be(Block(Source(MultiLineTrue)));
    }

    [Fact]
    public void A_multi_line_box_s_text_with_a_line_break_goes_to_the_frx_by_the_multi_line_rule()
    {
        var form = Load(Source(""));
        Box(form).SetProperty(VBProperties.MultiLineProperty, true);
        Box(form).SetProperty(VBProperties.TextProperty, "a\r\nb");

        var (text, companion) = new FormSerializer().Serialize(form, "Form1.frm");

        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        text.Should().Contain("      Text            =   \"Form1.frx\":0000\r\n");
        companion.Should().Equal(Convert.FromHexString("04610D0A62"));
    }

    // Spellings VB6 doesn't write, which the shared Boolean reader and main's raw reader read differently. Each keeps its
    // line and main's reading: any number but 0 is True, and a line with no number is False.
    [Theory]
    [InlineData("0.5", true)]
    [InlineData("NaN", true)]
    [InlineData("Infinity", true)]
    [InlineData("1e309", true)]
    [InlineData("1&", false)]
    [InlineData("-1&", false)]
    [InlineData("True", false)]
    [InlineData("&HFFFF", false)]
    public void A_spelling_the_two_readings_disagree_on_keeps_its_line_and_main_s_reading(string value, bool multiLine)
    {
        var source = Source($"      MultiLine       =   {value}\r\n");
        var form = Load(source);

        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        Box(form).TryGetProperty(VBProperties.MultiLineProperty, out _).Should().BeFalse();
        TextBoxComponentClass.IsMultiLine(Box(form)).Should().Be(multiLine);
        Save(form).Should().Be(Block(source));
    }

    // Whole numbers read the same both ways, so they are modelled; a save writes them as VB6 writes the value.
    [Theory]
    [InlineData("1", true)]
    [InlineData("-1", true)]
    [InlineData("0", false)]
    public void A_whole_number_is_modelled_and_saves_as_VB6_writes_it(string value, bool multiLine)
    {
        var form = Load(Source($"      MultiLine       =   {value}\r\n"));

        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        Box(form).TryGetProperty(VBProperties.MultiLineProperty, out var read).Should().BeTrue();
        read.Should().Be(multiLine);
        Save(form).Should().Be(Block(Source(multiLine ? MultiLineTrue : "")));
    }

    [Fact]
    public void Two_lines_keep_both_and_main_s_reading()
    {
        var source = Source("      MultiLine       =   -1  'True\r\n      MultiLine       =   0\r\n");
        var form = Load(source);

        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        Box(form).TryGetProperty(VBProperties.MultiLineProperty, out _).Should().BeFalse();
        TextBoxComponentClass.IsMultiLine(Box(form)).Should().BeTrue();
    }

    [Fact]
    public void Setting_the_property_replaces_a_kept_line()
    {
        var form = Load(Source("      MultiLine       =   0.5\r\n"));
        Box(form).SetProperty(VBProperties.MultiLineProperty, false);

        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        TextBoxComponentClass.IsMultiLine(Box(form)).Should().BeFalse();
        Save(form).Should().Be(Block(Source("")));
    }
}
