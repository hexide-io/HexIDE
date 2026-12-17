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
        public void LogError(string _) { }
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
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink())!;
        form.CanSaveFaithfully.Should().BeTrue();
        form.Components.Should().ContainSingle().Which.BaseClass.Should().BeOfType<FormComponentClass>();
        form.UnknownChildSubtreeTexts.Should().ContainSingle().Which.ReplaceLineEndings().Should().Be(toolbar.ReplaceLineEndings());

        var (saved, _) = new FormSerializer().Serialize(form, "Form1.frm");
        saved.ReplaceLineEndings().Should().Contain(toolbar.ReplaceLineEndings());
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
