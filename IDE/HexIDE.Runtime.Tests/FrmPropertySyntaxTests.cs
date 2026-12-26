using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;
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

    // Measured for a library's control and a property it doesn't have; HexIDE does the same for a control it doesn't know.
    [Theory]
    [InlineData("Foo.Bar", "P", "\"abc")]
    [InlineData("Foo.Bar", "P", "\"")]
    [InlineData("MSComctlLib.TreeView", "PathSeparator", "\"abc")]
    [InlineData("MSComctlLib.TreeView", "Tag", "\"abc")]
    [InlineData("MSComctlLib.TreeView", "Bogus", "\"abc")]
    [InlineData("MSComDlg.CommonDialog", "FileName", "\"abc")]
    [InlineData("TabDlg.SSTab", "TabCaption(0)", "\"abc")]
    [InlineData("TabDlg.SSTab", "Tab(0).Control(0)", "\"Text1")]
    [InlineData("RichTextLib.RichTextBox", "TextRTF", "\"{\\rtf1 abc}")]
    [InlineData("P.Dial", "Tag", "\"abc")]
    [InlineData("P.Dial", "Cap", "\"abc")]
    [InlineData("VB.TextBox", "Text", "$\"Form1.frx")]
    public void An_open_text_refuses_the_form_whatever_the_control(string type, string property, string text)
    {
        var sink = new Sink();
        Load(Source($"   Begin {type} X1\r\n      {property} = {text}\r\n   End"), sink).Should().BeNull();
        sink.Errors.Should().Equal($"Failed to parse form file: Line 4: Property {property} in X1 could not be loaded.");
    }

    private static List<string> Kept(string type, string property, string text)
    {
        var (root, _) = new VbFrmFormatDeserializer().Deserialize(Source($"   Begin {type} X1\r\n      {property} = {text}\r\n   End"));
        return root.SubComponents[0].OrderedRawProperties.Single().RawLines;
    }

    // What the line is kept as is what every later reader sees, and what a save writes for a property HexIDE doesn't model.
    [Theory]
    [InlineData("MSComctlLib.TreeView", "PathSeparator")]
    [InlineData("MSComDlg.CommonDialog", "FileName")]
    [InlineData("TabDlg.SSTab", "TabCaption(0)")]
    [InlineData("TabDlg.SSTab", "Tab(0).Control(0)")]
    [InlineData("RichTextLib.RichTextBox", "TextRTF")]
    [InlineData("P.Dial", "Cap")]
    public void What_follows_a_library_controls_own_text_is_ignored(string type, string property)
    {
        foreach (var after in new[] { " def", " 'note", " 'a \"note\"", " def 'x" })
            Kept(type, property, "\"abc\"" + after).Should().Equal($"      {property} = \"abc\"");
    }

    [Theory]
    [InlineData("MSComctlLib.TreeView", "Tag")]
    [InlineData("MSComctlLib.TreeView", "ToolTipText")]
    [InlineData("VB.Label", "Caption")]
    public void What_follows_one_of_VBs_own_refuses_the_form(string type, string property)
    {
        Kept(type, property, "\"abc\" 'a \"note\"").Should().Equal($"      {property} = \"abc\"");
        var sink = new Sink();
        Load(Source($"   Begin {type} X1\r\n      {property} = \"abc\" def\r\n   End"), sink).Should().BeNull();
        sink.Errors.Should().Equal("Failed to parse form file: Line 4: Syntax error: property def in X1 was missing an '='.");
    }

    [Fact]
    public void A_citation_whose_offset_is_no_number_refuses_the_form()
    {
        var sink = new Sink();
        Load(Source("   Begin VB.TextBox Text1\r\n      Text = $\"Form1.frx\":ZZ\r\n   End"), sink).Should().BeNull();
        sink.Errors.Should().Equal("Failed to parse form file: Line 4: Property Text in Text1 must be a quoted string");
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
        form.LoadedWithErrors.Should().BeTrue("saving over the file would lose the name it still has");
        sink.Errors.Should().Equal("Property Name in Font had an invalid value.");
    }

    // Round two's VB6 SP6 measurements are in #7916 (2026-12-24).
    [Theory]
    [InlineData("Text", "VB.TextBox", "Text1")]
    [InlineData("Caption", "VB.Label", "Label1")]
    public void A_citation_with_a_trailing_word_refuses_the_form(string property, string type, string control)
    {
        var sink = new Sink();
        Load(Source($"   Begin {type} {control}\r\n      {property} = \"Form1.frx\":0000 def\r\n   End"), sink)
            .Should().BeNull();
        sink.Errors.Should().Equal($"Failed to parse form file: Line 4: Syntax error: property def in {control} was missing an '='.");
    }

    [Theory]
    [InlineData("   Begin VB.Label Label1\r\n      Caption = \"abc\" 'was \"Form1.frx\":0002\r\n   End", "")]
    [InlineData("   ' Caption = \"Form1.frx\":0002", "")]
    [InlineData("", "  'note")]
    public void A_comment_does_not_change_the_companion_text(string before, string after)
    {
        var source = Source(before + "\r\n   Begin VB.TextBox Text1\r\n      MultiLine = -1\r\n"
            + "      Text = \"Form1.frx\":0000" + after + "\r\n   End");
        var sink = new Sink();
        byte[] record = [3, 65, 66, 67];
        var form = Load(source, sink, FrxDeserializer.Read(record, source))!;
        form.Components[^1].GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("ABC");
        if (before.Contains("Begin", StringComparison.Ordinal))
            form.Components[1].GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be("abc");
        sink.Errors.Should().BeEmpty();
        form.CanSaveFaithfully.Should().BeTrue();
    }

    private static string Font(string name, string extra = "") => Label("      BeginProperty Font\r\n         Name = " + name
        + "\r\n" + extra + "         Size = 12\r\n         Weight = 400\r\n         Italic = 0\r\n      EndProperty");

    [Fact]
    public void A_word_after_a_font_name_refuses_the_form()
    {
        var sink = new Sink();
        Load(Source(Font("\"Arial\" def")), sink).Should().BeNull();
        sink.Errors.Should().Equal("Failed to parse form file: Line 5: Syntax error: property def in Font was missing an '='.");
    }

    [Theory]
    [InlineData("\"Arial\" 'x", "Arial")]
    [InlineData("\"Arial\" 'x \"y\"", "Arial")]
    [InlineData("\"", "MS Sans Serif")]
    public void A_font_name_loads_with_its_saved_size(string name, string family)
    {
        var sink = new Sink();
        var font = Load(Source(Font(name)), sink)!.Components[1].GetPropertyOrDefault(VBProperties.FontProperty);
        font.FontFamilyName.Should().Be(family);
        font.Size.Should().Be(12);
        if (name.Length == 1)
            sink.Errors.Should().Equal("Property Name in Font had an invalid value.");
        else
            sink.Errors.Should().BeEmpty();
    }

    private static string Tab(string properties) => "   Begin MSComctlLib.TabStrip Tabs1\r\n"
        + "      _ExtentX = 5292\r\n      _ExtentY = 2646\r\n      Height = 1500\r\n      Width = 3000\r\n"
        + "      BeginProperty Tabs\r\n         NumTabs = 1\r\n         BeginProperty Tab1\r\n"
        + properties + "\r\n         EndProperty\r\n      EndProperty\r\n   End";

    [Theory]
    [InlineData("Caption = \"abc\" def", "def")]
    [InlineData("garbage", "garbage")]
    public void A_tab_syntax_error_names_its_bag(string line, string word)
    {
        var sink = new Sink();
        Load(Source(Tab("            " + line)), sink).Should().BeNull();
        sink.Errors.Should().Equal($"Failed to parse form file: Line 11: Syntax error: property {word} in Tab1 was missing an '='.");
    }

    [Fact]
    public void An_open_tab_caption_loads_empty_and_logs()
    {
        var sink = new Sink();
        var form = Load(Source(Tab("            Caption = \"abc")), sink)!;
        var tabs = (VBTabStrip)TabStripComponentClass.Instance.Instantiate(form.Components[1]);
        tabs.Model.Tabs[0].Caption.Should().BeEmpty();
        sink.Errors.Should().Equal("Property Caption in Tab1 had an invalid value.");
    }

    // Measured for a StatusBar's Panel, a Toolbar's Button and a TabStrip's Tab, and a Font on VB's own control and a TreeView.
    [Theory]
    [InlineData("MSComctlLib.TabStrip", "Tabs", "Tab1", "Object.ToolTipText", "\"\"")]
    [InlineData("MSComctlLib.ImageList", "Images", "ListImage1", "Key", "\"\"")]
    [InlineData("MSComctlLib.StatusBar", "Panels", "Panel1", "Object.Text", "\"\"")]
    [InlineData("MSComctlLib.Toolbar", "Buttons", "Button1", "Caption", "\"\"")]
    [InlineData("MSComctlLib.Toolbar", "ButtonMenus", "ButtonMenu1", "Text", "\"\"")]
    [InlineData("MSComctlLib.ListView", null, "ColumnHeader(1)", "Text", "\"\"")]
    [InlineData("MSComctlLib.ListView", null, "Font", "Name", "\"Arial\"")]
    [InlineData("P.Dial", null, "Font", "Name", "\"Arial\"")]
    [InlineData("VB.Label", null, "Font", "Name", "\"MS Sans Serif\"")]
    public void A_text_left_open_in_a_bag_is_lost_and_logged(string type, string? parent, string block, string property, string kept)
    {
        var bag = $"      BeginProperty {block}\r\n         ' a = 1\r\n         {property} = \"open\r\n      EndProperty 'x\r\n";
        if (parent is not null)
            bag = $"      BeginProperty {parent}\r\n{bag}      EndProperty\r\n";
        var source = Source($"   Begin {type} Control1\r\n{bag}   End");

        var sink = new Sink();
        // The file on disk still has the text, so saving over it has to be asked about.
        Load(source, sink)!.LoadedWithErrors.Should().BeTrue();
        sink.Errors.Should().Contain($"Property {property} in {block} had an invalid value.");
        var lines = new VbFrmFormatDeserializer().Deserialize(source).Item1.SubComponents[0].OrderedRawProperties.Single().RawLines;
        lines.Should().Contain($"         {property} = {kept}").And.HaveCount(parent is null ? 3 : 5).And.NotContain(line => line.Contains('\''));
    }

    [Fact]
    public void A_word_after_a_text_in_any_bag_refuses_the_form()
    {
        var sink = new Sink();
        var source = Tab("            Caption = \"abc\" def").Replace("BeginProperty Tab1", "BeginProperty Metadata", StringComparison.Ordinal);
        Load(Source(source), sink).Should().BeNull();
        sink.Errors.Should().Equal("Failed to parse form file: Line 11: Syntax error: property def in Metadata was missing an '='.");
    }

    [Theory]
    [InlineData("   End 'was \"Form1.frx\":0002")]
    [InlineData("      BeginProperty Font 'x = \"Form1.frx\":0002\r\n      Name = \"Arial\"\r\n      EndProperty 'was \"Form1.frx\":0001\r\n   End")]
    public void A_comment_on_a_blocks_own_line_cites_nothing(string end)
    {
        var source = Source("   Begin VB.TextBox Text1\r\n      MultiLine = -1\r\n      Text = \"Form1.frx\":0000\r\n" + end);
        byte[] record = [3, 65, 66, 67];
        FrxDeserializer.CitedOffsets(source).Should().Equal(0);
        var form = Load(source, new Sink(), FrxDeserializer.Read(record, source))!;
        form.Components[^1].GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("ABC");
        form.CanSaveFaithfully.Should().BeTrue();
    }

    [Theory]
    [InlineData("Name = \"Arial", "Arial")]
    [InlineData("' note = 5\r\n         Name = \"Courier New\" 'x", "Courier New")]
    public async Task A_user_controls_saved_font_reads_after_a_lost_name_or_a_comment(string name, string family)
    {
        var source = Source("   Begin P.Dial UC1\r\n      BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851} \r\n         " + name
            + "\r\n         Size = 12\r\n         Charset = 0\r\n         Weight = 400\r\n         Underline = 0\r\n         Italic = 0\r\n         Strikethrough = 0\r\n      EndProperty\r\n   End");
        var lines = new VbFrmFormatDeserializer().Deserialize(source).Item1.SubComponents[0].OrderedRawProperties.Single();
        var bag = new UserControlPropertyBag([new ComponentInstance.UnknownRawProperty(lines.Name, lines.RawLines)]);

        var font = (await bag.CallAsync("ReadProperty", [new Vb6Value("Font")]))!.Value.Value;

        font.Should().BeOfType<HexIDE.Runtime.AvaloniaInterop.ControlFont>().Which.TryGetProperty("Name", out var read).Should().BeTrue();
        read.Value.Should().Be(family);
    }

    [Theory]
    [InlineData("' note = 5")]
    [InlineData("' Caption = \"")]
    [InlineData("' Caption = \"zz\"")]
    public void A_comment_line_with_an_equals_sign_is_not_a_property(string line)
    {
        var sink = new Sink();
        var form = Load(Source(Label("      " + line) + "\r\n" + Font("\"Arial\"", "         " + line + "\r\n").Replace("Label1", "Label2")
            + "\r\n" + Tab("            " + line)), sink)!;
        form.Components[1].UnknownRawProperties.Should().BeEmpty();
        form.Components[2].GetPropertyOrDefault(VBProperties.FontProperty).FontFamilyName.Should().Be("Arial");
        var tabs = (VBTabStrip)TabStripComponentClass.Instance.Instantiate(form.Components[3]);
        tabs.Model.Tabs[0].Caption.Should().BeEmpty();
        sink.Errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Endless", "Endless")]
    [InlineData("Beginning", "Beginning")]
    [InlineData("EndProperty", "EndProperty")]
    [InlineData("End x", "End")]
    public void Only_a_block_keyword_can_change_the_nesting(string line, string word)
    {
        var sink = new Sink();
        Load(Source(Label("      " + line)), sink).Should().BeNull();
        sink.Errors.Should().Equal($"Failed to parse form file: Line 4: Syntax error: property {word} in Label1 was missing an '='.");
    }

    [Fact]
    public void End_followed_by_a_comment_closes_the_control()
    {
        var sink = new Sink();
        var form = Load(Source("   Begin VB.Label Label1\r\n   End 'of it\r\n   Tag = \"form\""), sink)!;
        form.Components[0].GetPropertyOrDefault(VBProperties.TagProperty).Should().Be("form");
        sink.Errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Tag = \"abc", "Property Tag in UC1 could not be loaded.")]
    [InlineData("Tag = \"abc\" def", "Syntax error: property def in UC1 was missing an '='.")]
    [InlineData("Cap = \"own", "Property Cap in UC1 could not be loaded.")]
    [InlineData("Cap = \"own\" def", null)]
    public async Task A_project_user_control_distinguishes_its_own_text_from_the_extender(string property, string? diagnostic)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-frm-control-");
        try
        {
            // The type comes from Begin in the .ctl, even when the form comes first in the project.
            var path = Path.Join(directory.FullName, "P.vbp");
            File.WriteAllText(path, "Type=Exe\nForm=Form1.frm\nUserControl=Gauge.ctl\nName=\"P\"\n");
            File.WriteAllText(Path.Join(directory.FullName, "Gauge.ctl"), "VERSION 5.00\nBegin VB.UserControl Dial\nEnd\nAttribute VB_Name = \"Dial\"\n");
            File.WriteAllText(Path.Join(directory.FullName, "Form1.frm"), Source("   Begin P.Dial UC1\r\n      " + property + "\r\n   End"));
            var sink = new Sink();
            var project = (await new ProjectLoader().LoadAsync(path, sink)).Project;
            if (diagnostic is not null)
            {
                project.Forms.Should().BeEmpty();
                sink.Errors.Should().Contain("Failed to parse form file: Line 4: " + diagnostic);
            }
            else
            {
                sink.Errors.Should().BeEmpty();
                var instance = project.Forms.Single().Components[1];
                instance.BaseClass.Should().BeOfType<UserControlComponentClass>();
                var bag = new UserControlPropertyBag(instance.UnknownRawProperties);
                (await bag.CallAsync("ReadProperty", [new Vb6Value("Cap")]))!.Value.Value.Should().Be("own");
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
