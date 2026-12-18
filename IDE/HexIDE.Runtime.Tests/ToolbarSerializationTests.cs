using System.IO;
using System.Text;
using HexIDE.IDE;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6's save in #1088, issuecomment-6428845889. These exercise preservation, not configured runtime loading.
public class ToolbarSerializationTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> UnknownControls { get; } = [];
        public void LogError(string _) { }
        public void LogError(string key, string fallback, params object[] arguments)
        {
            if (key == "Str.ProjectLoad.UnknownControl")
                UnknownControls.Add((string)arguments[1]);
        }
    }

    private static string CorpusDirectory()
    {
        for (var at = new DirectoryInfo(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            var candidate = Path.Join(at.FullName, "corpus", "inbox-controls", "saved", "toolbar");
            if (Directory.Exists(candidate)) return candidate;
        }
        throw new DirectoryNotFoundException("The Toolbar corpus ships with the repository.");
    }

    // #7309, th1 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
    [Fact]
    public void A_toolbar_and_its_held_controls_are_carried_verbatim_through_a_save()
    {
        const string space = " ";
        const string toolbar = $$"""
               Begin MSComctlLib.Toolbar Toolbar1{{space}}
                  Align = 1
                  Left = 0
                  Top = 0
                  Width = 4560
                  Height = 420
                  TabIndex = 0
                  BeginProperty Buttons
                     NumButtons = 2
                     BeginProperty Button1
                        Style = 4
                        Object.Width = 1500
                     EndProperty
                     BeginProperty Button2
                     EndProperty
                  EndProperty
                  Begin VB.ComboBox Combo1{{space}}
                     Left = 60
                     Top = 30
                     Width = 1500
                     Height = 315
                     TabIndex = 1
                  End
                  Begin VB.TextBox Text1{{space}}
                     Left = 3000
                     Top = 30
                     Width = 900
                     Height = 285
                     TabIndex = 2
                  End
               End
            """;
        var source = $$"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 3015
               ClientWidth = 4560
            {{toolbar}}
            End
            Attribute VB_Name = "Form1"
            """;
        var sink = new Sink();
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink)!;
        sink.UnknownControls.Should().BeEmpty("HexIDE runs th1's Toolbar (#7342)");
        form.CanSaveFaithfully.Should().BeTrue();
        form.Components.Should().ContainSingle().Which.BaseClass.Should().BeOfType<FormComponentClass>();
        form.UnknownChildSubtreeTexts.Should().ContainSingle().Which.ReplaceLineEndings().Should().Be(toolbar.ReplaceLineEndings());

        var (saved, _) = new FormSerializer().Serialize(form, "Form1.frm");
        saved.ReplaceLineEndings().Should().Contain(toolbar.ReplaceLineEndings());
    }

    // #7310, ta1 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md and se2 in
    // docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
    [Theory]
    [InlineData("VB.Form")]
    [InlineData("VB.MDIForm")]
    public void A_saved_toolbar_array_is_carried_without_an_unsupported_control_warning(string root)
    {
        const string bars = """
               Begin MSComctlLib.Toolbar Toolbar1
                  Align = 1
                  Index = 0
                  Top = 0
                  Height = 420
               End
               Begin MSComctlLib.Toolbar Toolbar1
                  Align = 1
                  Index = 1
                  Top = 420
                  Height = 420
               End
            """;
        var source = $$"""
            VERSION 5.00
            Begin {{root}} Form1
            {{bars}}
            End
            Attribute VB_Name = "Form1"
            """;
        var sink = new Sink();
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink)!;

        sink.UnknownControls.Should().BeEmpty();
        form.Components.Should().ContainSingle().Which.BaseClass.Should().BeAssignableTo<FormComponentClass>();
        form.UnknownChildSubtreeTexts.Should().HaveCount(2);
        var (saved, _) = new FormSerializer().Serialize(form, "Form1.frm");
        var reread = new FormDeserializer().Deserialize(form.Owner, saved, new Sink())!;
        reread.UnknownChildSubtreeTexts.Select(block => block.ReplaceLineEndings())
            .Should().Equal(form.UnknownChildSubtreeTexts.Select(block => block.ReplaceLineEndings()));
    }

    // #7342 keeps the load warning for Toolbar configurations outside HexIDE's runtime support.
    [Theory]
    [InlineData("VB.Form", 1, "VB.Label")]
    [InlineData("VB.Form", 1, "VB.Image")]
    [InlineData("VB.Form", 1, "VB.Line")]
    [InlineData("VB.Form", 1, "VB.Shape")]
    [InlineData("VB.Form", 1, "Unknown.Control")]
    [InlineData("VB.Form", 1, "MSComctlLib.Toolbar")]
    [InlineData("VB.Form", 2, "VB.ComboBox")]
    [InlineData("VB.Form", 0, "VB.ComboBox")]
    [InlineData("VB.Form", 3, "VB.ComboBox")]
    [InlineData("VB.Form", 4, "VB.ComboBox")]
    [InlineData("VB.UserControl", 1, "VB.ComboBox")]
    [InlineData("VB.Form", 1, "VB.ComboBox", "Index = 0")]
    public void A_toolbar_that_cannot_host_its_controls_still_warns(string root, int align, string child, string index = "")
    {
        var source = $"""
            VERSION 5.00
            Begin {root} Form1
               Begin MSComctlLib.Toolbar Toolbar1
                  Align = {align}
                  {index}
                  Begin {child} Held1
                  End
               End
            End
            Attribute VB_Name = "Form1"
            """;
        var sink = new Sink();
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink)
            .Should().NotBeNull();
        sink.UnknownControls.Should().Equal("Toolbar1");
    }

    [Theory]
    [InlineData("VB.MDIForm", "VB.ComboBox")]
    [InlineData("VB.Form", "MSComCtl2.UpDown")]
    [InlineData("VB.Form", "MSComctlLib.ImageList")]
    public void A_toolbar_that_can_host_its_controls_loads_without_a_warning(string root, string child)
    {
        var source = $"""
            VERSION 5.00
            Begin {root} Form1
               Begin MSComctlLib.Toolbar Toolbar1
                  Align = 1
                  Begin {child} Held1
                  End
               End
            End
            Attribute VB_Name = "Form1"
            """;
        var sink = new Sink();
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink)
            .Should().NotBeNull();
        sink.UnknownControls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Vb6s_toolbar_form_and_companion_survive_a_save(bool editFormCaption)
    {
        var directory = CorpusDirectory();
        var original = File.ReadAllBytes(Path.Join(directory, "Form1.frm"));
        var companion = File.ReadAllBytes(Path.Join(directory, "Form1.frx"));
        var source = Vb6TextFile.ReadDocument(original).Text;
        var expected = editFormCaption
            ? source.Replace("Caption         =   \"Form1\"", "Caption         =   \"Edited\"", StringComparison.Ordinal)
            : source;

        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source,
            new Sink(), FrxDeserializer.Read(companion, source))!;
        form.Should().NotBeNull();
        form.CanSaveFaithfully.Should().BeTrue();
        if (editFormCaption)
            form.Components.Single(c => c.BaseClass is FormComponentClass).SetProperty(VBProperties.CaptionProperty, "Edited");

        var (text, bytes) = new FormSerializer().Serialize(form, "Form1.frm");
        // The corpus is measured binary data (-text), including its CRLFs; compare the actual output bytes.
        Encoding.ASCII.GetBytes(text).Should().Equal(editFormCaption ? Encoding.ASCII.GetBytes(expected) : original);
        bytes.Should().Equal(companion);

        var reread = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), text,
            new Sink(), FrxDeserializer.Read(bytes!, text))!;
        reread.CanSaveFaithfully.Should().BeTrue();
        var second = new FormSerializer().Serialize(reread, "Form1.frm");
        second.frmText.Should().Be(text);
        second.frxContent.Should().Equal(companion);
    }
}
