using System;
using System.Text;
using HexIDE.IDE;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// #6687's refusal is a HexIDE decision. Oracle PRs #6686, #6699 and #6747 record the companion behaviour.
public class QuotedFormTextTests
{
    private const string TextBoxRecord = "   Begin VB.TextBox Text1 \r\n      Text = $\"Form1.frx\":0000\r\n   End\r\n";
    private static readonly byte[] LongRecord = [131, 0, 0, 0, .. Encoding.ASCII.GetBytes(new string('A', 131))];

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }

    private static FormDefinition Form(string controls, string type = "Form", string name = "Form1", byte[]? companion = null)
    {
        var source = $"VERSION 5.00\r\nBegin VB.{type} {name} \r\n"
            + "   ClientHeight = 3000\r\n   ClientWidth = 4500\r\n" + controls
            + $"End\r\nAttribute VB_Name = \"{name}\"\r\n";
        return new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source,
            new Sink(), companion is null ? null : FrxDeserializer.Read(companion, source))!;
    }

    private static string Control(string type, string name, string properties = "") =>
        $"   Begin VB.{type} {name} \r\n" + properties + "   End\r\n";

    private static void SetText(ComponentInstance component, string property, string value) =>
        component.SetUntypedProperty(component.BaseClass.PropertiesByName[property], value);

    [Theory]
    [InlineData("CommandButton", "Caption", "", "é\0x", "Control1.Caption")]
    [InlineData("TextBox", "Text", "      MultiLine = -1\r\n", "é\0x", "Control1.Text")]
    [InlineData("Menu", "Caption", "", "a\0b", "Control1.Caption")]
    [InlineData("CommandButton", "Caption", "", "a\0b", "Control1.Caption")]
    [InlineData("TextBox", "Text", "", "a\0b", "Control1.Text")]
    [InlineData("CommandButton", "Caption", "      Index = 2\r\n", "é\0x", "Control1(2).Caption")]
    public void The_writer_reports_the_place_and_preserves_quoted_text(
        string type, string property, string settings, string value, string place)
    {
        var form = Form(Control(type, "Control1", settings));
        CheckQuotedProperty(form, form.Components[1], property, value, "Form1." + place, "Form1.frm");
    }

    [Fact]
    public void The_writer_reports_the_designer_roots_caption()
    {
        var form = Form("", "PropertyPage", "Page1");
        CheckQuotedProperty(form, form.Components[0], "Caption", "ab\r\ncd", "Page1.Caption", "Page1.pag");
    }

    private static void CheckQuotedProperty(FormDefinition form, ComponentInstance component, string property,
        string value, string place, string fileName)
    {
        var serializer = new FormSerializer();
        // A multi-line TextBox would place an ASCII sentinel in the companion, and text outside ASCII with a line break now
        // goes there too, as VB6 saves it (#6771). Text outside ASCII holding a NUL is quoted by every rule.
        const string sentinel = "réf\0rence";
        SetText(component, property, sentinel);
        var (before, beforeCompanion) = serializer.Serialize(form, fileName);
        before.ReplaceLineEndings("\n").Should().Contain("\"" + sentinel.ReplaceLineEndings("\n") + "\"");

        SetText(component, property, value);
        serializer.UnwritableQuotedProperties(form, fileName).Should().Equal(place);
        var (render, companion) = serializer.Serialize(form, fileName);
        render.ReplaceLineEndings("\n").Should().Be(before.Replace(sentinel, value, StringComparison.Ordinal).ReplaceLineEndings("\n"));
        beforeCompanion.Should().BeNull();
        companion.Should().BeNull();
    }

    [Fact]
    public void The_writer_reports_both_a_font_name_and_a_variant_tag()
    {
        var form = Form(Control("CommandButton", "Command1"));
        form.Components[0].SetProperty(VBProperties.FontProperty, new VBFont("a\0b", 8.25));
        SetText(form.Components[1], "Tag", "a\0b");

        var serializer = new FormSerializer();
        serializer.UnwritableQuotedProperties(form, "Form1.frm").Should().Equal("Form1.Font.Name", "Form1.Command1.Tag");
        var (render, companion) = serializer.Serialize(form, "Form1.frm");
        render.Should().Contain("Name            =   \"a\0b\"").And.Contain("Tag             =   \"a\0b\"");
        companion.Should().BeNull();
    }

    [Theory]
    [InlineData("CommandButton", "Caption", "", "ab\r\ncd", "0600000061620D0A6364")]
    [InlineData("TextBox", "Text", "      MultiLine = -1\r\n", "a\0b", "03610062")]
    [InlineData("ComboBox", "Text", "      Style = 2\r\n", "ab\r\ncd", null)]
    [InlineData("CommandButton", "Caption", "", "a\tb", null)]
    // #6771 and oracle PR #6794 cover a menu caption with a line break.
    [InlineData("Menu", "Caption", "", "ab\r\ncd", "0600000061620D0A6364")]
    [InlineData("Menu", "Caption", "", "ab\rcd", "0500000061620D6364")]
    [InlineData("Menu", "Caption", "", "ab\ncd", "0500000061620A6364")]
    public void Companion_omitted_and_safe_quoted_properties_are_not_reported(
        string type, string property, string settings, string value, string? record)
    {
        var form = Form(Control(type, "Control1", settings));
        SetText(form.Components[1], property, value);
        var serializer = new FormSerializer();

        serializer.UnwritableQuotedProperties(form, "Form1.frm").Should().BeEmpty();
        var (render, companion) = serializer.Serialize(form, "Form1.frm");
        if (record is not null)
        {
            render.Should().Contain(property.PadRight(16) + "=   "
                + (type == "TextBox" ? "" : "$") + "\"Form1.frx\":0000");
            companion.Should().Equal(Convert.FromHexString(record));
        }
        else
        {
            companion.Should().BeNull();
            if (type == "ComboBox")
                render.ReplaceLineEndings("\n").Split('\n').Should().NotContain(line => line.TrimStart().StartsWith("Text ", StringComparison.Ordinal));
            else
                render.Should().Contain("Caption         =   \"a\tb\"");
        }
    }

    [Fact]
    public void A_long_caption_containing_a_nul_saves_a_companion_record()
    {
        var form = Form(Control("CommandButton", "Command1"));
        var text = new string('A', 130) + "\0";
        SetText(form.Components[1], "Caption", text);
        var serializer = new FormSerializer();

        serializer.UnwritableQuotedProperties(form, "Form1.frm").Should().BeEmpty();
        var (render, companion) = serializer.Serialize(form, "Form1.frm");
        render.Should().Contain("Caption         =   $\"Form1.frx\":0000").And.NotContain("\0");
        companion.Should().Equal([131, 0, 0, 0, .. Encoding.ASCII.GetBytes(text)]);
    }

    [Fact]
    public void A_quoted_nul_does_not_interfere_with_a_companion_citation()
    {
        var button = Control("CommandButton", "Command1");
        var alone = Form(button);
        var beside = Form(button + TextBoxRecord, companion: LongRecord);
        var serializer = new FormSerializer();
        const string caption = "a\"\0b\0c";
        SetText(alone.Components[1], "Caption", caption);
        SetText(beside.Components[1], "Caption", caption);

        var (aloneText, aloneCompanion) = serializer.Serialize(alone, "Form1.frm");
        var (besideText, besideCompanion) = serializer.Serialize(beside, "Form1.frm");

        const string captionLine = "      Caption         =   \"a\"\"\0b\0c\"";
        aloneText.ReplaceLineEndings("\n").Split('\n').Should().Contain(captionLine);
        besideText.ReplaceLineEndings("\n").Split('\n').Should().Contain(captionLine)
            .And.Contain("      Text            =   $\"Form1.frx\":0000");
        aloneCompanion.Should().BeNull();
        besideCompanion.Should().Equal(LongRecord);
    }

    [Fact]
    public void A_carried_nul_still_refuses_to_resolve_a_companion()
    {
        var citations = new CompanionCitations();
        var citation = citations.Cite(LongRecord);
        Action resolve = () => citations.Resolve("Carried = \"a\0b\"\r\nText = $" + citation, "Form1.frx");

        resolve.Should().Throw<InvalidOperationException>().WithMessage("The form's designer text holds a NUL character*");
    }
}
