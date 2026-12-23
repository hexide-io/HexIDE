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
    // #7378's h0/h3/h4 on the same page also load without the warning (#7467).
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_toolbar_and_its_held_controls_are_carried_verbatim_through_a_save(int align)
    {
        var toolbar = HeldToolbar(align);
        var sink = new Sink();
        var form = LoadHeldToolbar(toolbar, sink);
        sink.UnknownControls.Should().BeEmpty("HexIDE runs this held Toolbar (#7467)");
        form.CanSaveFaithfully.Should().BeTrue();
        var root = form.Components.Should().ContainSingle().Which;
        root.BaseClass.Should().BeOfType<FormComponentClass>();
        root.GetPropertyOrDefault(FormDeserializer.CarriedRuntimeControlCountProperty).Should().Be(1);
        form.UnknownChildSubtreeTexts.Should().ContainSingle().Which.ReplaceLineEndings().Should().Be(toolbar.ReplaceLineEndings());

        var (saved, _) = new FormSerializer().Serialize(form, "Form1.frm");
        saved.ReplaceLineEndings().Should().Contain(toolbar.ReplaceLineEndings());
    }

    // #7467 keeps the load warning when the saved MDIChild line rules out #7378's ordinary-form layouts.
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_held_toolbar_at_other_alignment_still_warns_on_an_mdi_child(int align)
    {
        var sink = new Sink();
        var form = LoadHeldToolbar(HeldToolbar(align), sink, rootProperties: "   mdiChild = -1  'True");
        sink.UnknownControls.Should().Equal("Toolbar1");
        form.Components[0].GetPropertyOrDefault(FormDeserializer.CarriedRuntimeControlCountProperty).Should().Be(0);
    }

    // #7467, saved properties that trigger the existing #7432 refusal before Form_Load.
    [Theory]
    [InlineData(0, "Align = 0", "Align = 0\n      Visible = 0")]
    [InlineData(3, "Align = 3", "Align = 3\n      Visible = 0")]
    [InlineData(4, "Align = 4", "Align = 4\n      Visible = 0")]
    [InlineData(0, "NumButtons = 2", "NumButtons = 0")]
    [InlineData(3, "NumButtons = 2", "NumButtons = 0")]
    [InlineData(4, "NumButtons = 2", "NumButtons = 0")]
    [InlineData(3, "BeginProperty Button2", "BeginProperty Button2\n            Caption = \"Alpha\"")]
    [InlineData(4, "BeginProperty Button2", "BeginProperty Button2\n            Caption = \"Alpha\"")]
    [InlineData(3, "Align = 3", "Align = 3\n      Style = 1")]
    [InlineData(4, "Align = 4", "Align = 4\n      Wrappable = 0")]
    public void A_held_toolbar_with_a_saved_layout_refusal_still_warns(int align, string before, string after)
    {
        var sink = new Sink();
        var form = LoadHeldToolbar(HeldToolbar(align).Replace(before, after, StringComparison.Ordinal), sink);
        sink.UnknownControls.Should().Equal("Toolbar1");
        form.Components[0].GetPropertyOrDefault(FormDeserializer.CarriedRuntimeControlCountProperty).Should().Be(0);
    }

    [Theory]
    [InlineData(3, "VB.PictureBox", "Align = 1", true, 0)]
    [InlineData(4, "MSComctlLib.Toolbar", "", true, 1)]
    [InlineData(4, "MSComctlLib.StatusBar", "", true, 0)]
    [InlineData(3, "MSComctlLib.Toolbar", "Align = 0", false, 2)]
    [InlineData(4, "VB.PictureBox", "Align = 0", false, 1)]
    [InlineData(4, "MSComctlLib.StatusBar", "Align = 0", false, 1)]
    public void A_held_side_toolbar_warns_if_another_control_is_aligned(
        int align, string otherType, string otherProperty, bool warns, int carriedCount)
    {
        var other = $"""
               Begin {otherType} Other1
                  {otherProperty}
               End
            """;
        var sink = new Sink();
        var form = LoadHeldToolbar(HeldToolbar(align), sink, otherControls: other);
        sink.UnknownControls.Should().Equal(warns ? ["Toolbar1"] : Array.Empty<string>());
        form.Components[0].GetPropertyOrDefault(FormDeserializer.CarriedRuntimeControlCountProperty).Should().Be(carriedCount);
    }

    // Each of several held side toolbars is aligned, so every other one is refused for it, and a control inside a toolbar
    // counts for that toolbar as well.
    [Theory]
    [InlineData(2, "", 2)]
    [InlineData(3, "", 3)]
    [InlineData(1, "Align = 1", 1)]
    [InlineData(1, "Align = 0", 0)]
    public void Held_side_toolbars_answer_for_each_other_and_for_what_they_hold(int toolbars, string heldProperty, int warnings)
    {
        var sink = new Sink();
        var held = HeldToolbar(3).TrimEnd();
        if (heldProperty.Length > 0)
            held = held[..held.LastIndexOf("End", StringComparison.Ordinal)] + $"   Begin VB.PictureBox Held1\n      {heldProperty}\n   End\nEnd";
        LoadHeldToolbar(held, sink, otherControls: string.Join("\n", Enumerable.Repeat(held, toolbars - 1)));
        sink.UnknownControls.Should().HaveCount(warnings);
    }

    // Looking through the form for each toolbar made one with thousands take minutes to open (#7932).
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    public void A_form_s_aligned_controls_are_looked_for_once_however_many_toolbars_ask(int align, int searches)
    {
        var reader = new FormDeserializer();
        LoadHeldToolbar(HeldToolbar(align), new Sink(), otherControls: string.Join("\n", Enumerable.Repeat(HeldToolbar(align), 20)), reader: reader);
        reader.AlignedControlSearches.Should().Be(searches);
    }

    // #7467 leaves the button-width and row-height checks to F5.
    [Theory]
    [InlineData(0, "Height = 420", "Height = 375")]
    [InlineData(3, "Width = 4560", "Width = 1700")]
    public void A_held_toolbar_needing_a_layout_check_defers_the_refusal_to_f5(int align, string before, string after)
    {
        var sink = new Sink();
        var form = LoadHeldToolbar(HeldToolbar(align).Replace(before, after, StringComparison.Ordinal), sink);
        sink.UnknownControls.Should().BeEmpty();
        form.Components[0].GetPropertyOrDefault(FormDeserializer.CarriedRuntimeControlCountProperty).Should().Be(1);
    }

    private static string HeldToolbar(int align)
    {
        const string space = " ";
        return $$"""
               Begin MSComctlLib.Toolbar Toolbar1{{space}}
                  Align = {{align}}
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
    }

    private static FormDefinition LoadHeldToolbar(string toolbar, Sink sink, string rootProperties = "", string otherControls = "",
        FormDeserializer? reader = null)
    {
        var source = $$"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 3015
               ClientWidth = 4560
            {{rootProperties}}
            {{toolbar}}
            {{otherControls}}
            End
            Attribute VB_Name = "Form1"
            """;
        return (reader ?? new FormDeserializer()).Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink)!;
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
