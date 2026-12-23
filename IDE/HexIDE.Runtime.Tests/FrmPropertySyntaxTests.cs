using System.Collections.Generic;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 /make rows and the compatibility cases are recorded in #7916.
public class FrmPropertySyntaxTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }

    private static string Source(string contents, string header = "") =>
        "VERSION 5.00\r\n" + header + "Begin VB.Form Form1\r\n" + contents
        + "\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";

    private static string Label(string properties) => "   Begin VB.Label Label1\r\n" + properties + "\r\n   End";

    private static FormDefinition? Load(string source, Sink sink, IReadOnlyDictionary<int, byte[]>? blobs = null) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink, blobs);

    private static string Save(FormDefinition form) => new FormSerializer().Serialize(form, "Form1.frm").frmText;

    [Theory]
    [InlineData("Caption", "\"abc")]
    [InlineData("Tag", "\"abc")]
    [InlineData("ToolTipText", "\"abc")]
    [InlineData("Caption", "\"")]
    public void An_open_quote_on_a_control_refuses_the_form(string property, string value)
    {
        var sink = new Sink();
        Load(Source(Label($"      {property} = {value}")), sink).Should().BeNull();
        sink.Errors.Should().Equal($"Failed to parse form file: Line 4: Property {property} in Label1 could not be loaded.");
    }

    [Fact]
    public void An_open_quote_on_the_form_refuses_the_form()
    {
        var sink = new Sink();
        Load(Source("   Tag = \"abc"), sink).Should().BeNull();
        sink.Errors.Should().Equal("Failed to parse form file: Line 3: Property Tag in Form1 could not be loaded.");
    }

    // The split Text was also measured in docs/vb6-fidelity-oracle/a-textboxs-multiline-and-scrollbars.md.
    [Theory]
    [InlineData("Second line\"")]
    [InlineData("End of it\"")]
    [InlineData("Begin of it\"")]
    public void An_open_text_is_reported_before_its_next_line(string secondLine)
    {
        var sink = new Sink();
        var source = Source("   Begin VB.TextBox Text1\r\n      MultiLine = -1 'True\r\n"
            + "      Text = \"First line\r\n" + secondLine + "\r\n   End");
        Load(source, sink).Should().BeNull();
        sink.Errors.Should().Equal("Failed to parse form file: Line 5: Property Text in Text1 could not be loaded.");
    }

    [Fact]
    public void A_word_after_the_closing_quote_refuses_the_form()
    {
        var sink = new Sink();
        Load(Source(Label("      Caption = \"abc\" def")), sink).Should().BeNull();
        sink.Errors.Should().Equal("Failed to parse form file: Line 4: Syntax error: property def in Label1 was missing an '='.");
    }

    [Theory]
    [InlineData("Control", "garbage", "garbage")]
    [InlineData("Control", "two words", "two")]
    [InlineData("Control", "Second line\"", "Second")]
    [InlineData("Form", "garbage", "garbage")]
    [InlineData("Form", "two words", "two")]
    [InlineData("Form", "Second line\"", "Second")]
    [InlineData("Font", "garbage", "garbage")]
    [InlineData("Font", "two words", "two")]
    [InlineData("Font", "Second line\"", "Second")]
    public void A_line_with_no_assignment_refuses_the_form_in_every_block(string block, string line, string firstWord)
    {
        var sink = new Sink();
        var (contents, owner, lineNumber) = block switch
        {
            "Form" => ("   " + line, "Form1", 3),
            "Font" => (Label("      BeginProperty Font\r\n         " + line + "\r\n      EndProperty"), "Label1", 5),
            _ => (Label("      " + line), "Label1", 4)
        };
        Load(Source(contents), sink).Should().BeNull();
        sink.Errors.Should().Equal($"Failed to parse form file: Line {lineNumber}: Syntax error: property {firstWord} in {owner} was missing an '='.");
    }

    [Theory]
    [InlineData("   = 5", 3, "Form1")]
    [InlineData("   Begin VB.Label Label1\r\n      = 5\r\n   End", 4, "Label1")]
    [InlineData("   Begin VB.Label Label1\r\n      BeginProperty Font\r\n         = 5\r\n      EndProperty\r\n   End", 5, "Label1")]
    public void An_assignment_with_no_property_refuses_the_form(string contents, int line, string owner)
    {
        var sink = new Sink();
        Load(Source(contents), sink).Should().BeNull();
        sink.Errors.Should().Equal($"Failed to parse form file: Line {line}: Property 5 in {owner} could not be loaded.");
    }

    [Theory]
    [InlineData("\"abc\"  'note", "abc")]
    [InlineData("\"abc\"  'a \"note\"", "abc")]
    [InlineData("\"abc' def\"", "abc' def")]
    [InlineData("\"say \"\" 'hi\"", "say \" 'hi")]
    [InlineData("\"say \"\" 'hi\"  'a \"note\"", "say \" 'hi")]
    public void A_quoted_caption_ends_before_its_comment(string text, string expected)
    {
        var sink = new Sink();
        var form = Load(Source(Label("      Caption = " + text)), sink)!;
        form.Components[1].GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(expected);
        sink.Errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("\"He said \"hi\"\"", "He said \"hi\"", "\"He said \"\"hi\"\"\"")]
    [InlineData("\"a \"b\" c\"", "a \"b\" c", "\"a \"\"b\"\" c\"")]
    [InlineData("\"a\"\"", "a\"", "\"a\"\"\"")]
    [InlineData("\"\"\"", "\"", "\"\"\"\"")]
    public void Legacy_single_inner_quotes_load_and_save_doubled(string text, string expected, string saved)
    {
        var sink = new Sink();
        var form = Load(Source(Label("      Caption = " + text)), sink)!;
        form.Components[1].GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(expected);
        sink.Errors.Should().BeEmpty();
        Save(form).ReplaceLineEndings("\n").Should().Contain($"Caption         =   {saved}\n");
    }

    [Fact]
    public void Blank_comment_and_empty_caption_load_and_unknown_properties_survive_save()
    {
        var sink = new Sink();
        var form = Load(Source(Label("\r\n      ' a note\r\n      Caption =\r\n      Nonsense = 5")), sink)!;
        form.Components[1].TryGetProperty(VBProperties.CaptionProperty, out _).Should().BeFalse();
        sink.Errors.Should().BeEmpty();
        var saved = Save(form);
        saved.Should().Contain("Nonsense = 5").And.NotContain("Caption");
    }

    [Theory]
    [InlineData("\"Form1.frx\":0000", true)]
    [InlineData("$\"Form1.frx\":0000", false)]
    public void A_companion_citation_loads_as_before(string citation, bool multiLine)
    {
        var sink = new Sink();
        byte[] record = multiLine ? [3, 65, 66, 67] : [3, 0, 0, 0, 65, 66, 67];
        var form = Load(Source("   Begin VB.TextBox Text1\r\n" + (multiLine ? "      MultiLine = -1\r\n" : "")
            + "      Text = " + citation + "\r\n   End"), sink, new Dictionary<int, byte[]> { [0] = record })!;
        form.Components[1].GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("ABC");
        sink.Errors.Should().BeEmpty();
    }

    [Fact]
    public void An_object_header_is_kept_verbatim()
    {
        const string header = "Object = \"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"";
        var sink = new Sink();
        var form = Load(Source("", header + "\r\n"), sink)!;
        sink.Errors.Should().BeEmpty();
        Save(form).Should().Contain(header);
    }

    [Fact]
    public void An_unknown_control_keeps_its_own_open_text()
    {
        var sink = new Sink();
        var form = Load(Source("   Begin Foo.Bar X1\r\n      P = \"abc\r\n   End"), sink)!;
        Save(form).Should().Contain("      P = \"abc\r\n");
        sink.Errors.Should().ContainSingle().Which.Should().Contain("Foo.Bar").And.Contain("X1");
    }

    [Fact]
    public void An_unknown_control_with_no_assignment_refuses_the_form()
    {
        var sink = new Sink();
        Load(Source("   Begin Foo.Bar X1\r\n      garbage\r\n   End"), sink).Should().BeNull();
        sink.Errors.Should().Equal("Failed to parse form file: Line 4: Syntax error: property garbage in X1 was missing an '='.");
    }

    [Fact]
    public void An_open_font_name_loads_the_default_face_at_the_saved_size_and_logs()
    {
        var sink = new Sink();
        var form = Load(Source(Label("      BeginProperty Font\r\n         Name = \"Arial\r\n"
            + "         Size = 12\r\n         Weight = 400\r\n         Italic = 0\r\n      EndProperty")), sink)!;
        var font = form.Components[1].GetPropertyOrDefault(VBProperties.FontProperty);
        font.FontFamilyName.Should().Be("MS Sans Serif");
        font.Size.Should().Be(12);
        sink.Errors.Should().Equal("Property Name in Font had an invalid value.");
    }
}
