using System;
using System.Collections.Generic;
using System.Linq;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// Saved TabIndexes after a Delete or cut, measured in VB6 SP6 (#6520, oracle PR #6537 and q5 of
/// docs/vb6-fidelity-oracle/where-vb6-puts-a-pasted-ocx-control.md).
/// </summary>
public class TabIndexRemovalTests : IDisposable
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private const string FormWithRichTextBox = """
        VERSION 5.00
        Object = "{3B7C8863-D78F-101B-B9B5-04021C009402}#1.2#0"; "RICHTX32.OCX"
        Begin VB.Form Form1
           Begin VB.CommandButton Command1
              TabIndex = 0
           End
           Begin RichTextLib.RichTextBox RichTextBox1
              Height = 1335
              Width = 2175
              TabIndex = 1
           End
           Begin VB.CommandButton Command2
              TabIndex = 2
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private const string FormWithLine = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.CommandButton Command1
              TabIndex = 0
           End
           Begin VB.Line Line1
           End
           Begin VB.CommandButton Command2
              TabIndex = 1
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private const string FormWithFrame = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.CommandButton Command1
              TabIndex = 0
           End
           Begin VB.Frame Frame1
              TabIndex = 1
              Begin VB.CheckBox Check1
                 TabIndex = 2
              End
           End
           Begin VB.CommandButton Command2
              TabIndex = 3
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private const string FormWithCarriedIndexes = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.CommandButton Command1
              TabIndex = 0
           End
           Begin MSComctlLib.ListView ListView1
              TabIndex        =   1  'raw
           End
           Begin VB.Frame Frame1
              TabIndex = 2
              Begin MSComctlLib.Toolbar tbToolBar
                 TabIndex = 3
                 BeginProperty Buttons
                    TabIndex = 99
                 EndProperty
                 Begin NoSuchLib.ImageList imlIcons
                    TabIndex = 4
                 End
              End
           End
           Begin VB.CommandButton Command2
              TabIndex = 5
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private static FormEditViewModel Open(string source)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, source, new NullSink())!;
        project.AddForm(form);
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(),
            InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        return new FormEditViewModel(toolbox, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), null!,
            null!, Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
    }

    private static void Select(FormEditViewModel vm, params string[] names)
    {
        var selected = names.Select(name => vm.AllComponents.Single(c => c.Name == name)).ToArray();
        vm.SelectedComponent = selected[0];
        vm.SetSelectedComponents(selected);
    }

    private static string Save(FormEditViewModel vm) => new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm").frmText;

    private static VBSerializedComponent ReadSaved(FormEditViewModel vm) =>
        new VbFrmFormatDeserializer().Deserialize(Save(vm)).Item1;

    // The file reader here parses the written values without the designer's load-time renumbering.
    private static void SavedTabIndexes(FormEditViewModel vm, params (string Name, int TabIndex)[] expected)
    {
        var actual = new Dictionary<string, int>();
        void Read(VBSerializedComponent parent)
        {
            foreach (var child in parent.SubComponents)
            {
                if (child.Properties.TryGetValue("TabIndex", out var value))
                    actual.Add(child.Name, (int)value);
                Read(child);
            }
        }
        Read(ReadSaved(vm));
        actual.Should().BeEquivalentTo(expected.ToDictionary(entry => entry.Name, entry => entry.TabIndex));
    }

    [AvaloniaFact]
    public void Delete_closes_the_gap() // t1
    {
        using var vm = Open(FormWithRichTextBox);
        Select(vm, "RichTextBox1");

        vm.DeleteSelected();

        SavedTabIndexes(vm, ("Command1", 0), ("Command2", 1));
    }

    [AvaloniaFact]
    public void Cut_closes_the_gap_before_any_paste() // t3
    {
        using var vm = Open(FormWithRichTextBox);
        Select(vm, "RichTextBox1");

        vm.CutSelectedControls();

        SavedTabIndexes(vm, ("Command1", 0), ("Command2", 1));
    }

    [AvaloniaFact]
    public void Deleting_a_Line_leaves_TabIndexes_alone() // t4
    {
        using var vm = Open(FormWithLine);
        Select(vm, "Line1");

        vm.DeleteSelected();

        SavedTabIndexes(vm, ("Command1", 0), ("Command2", 1));
        ReadSaved(vm).SubComponents.Should().NotContain(c => c.Name == "Line1");
    }

    [AvaloniaFact]
    public void A_cut_RichTextBox_pastes_with_the_next_TabIndex() // q5
    {
        using var vm = Open(FormWithRichTextBox);
        Select(vm, "RichTextBox1");

        vm.CutSelectedControls();
        vm.PasteControls();

        SavedTabIndexes(vm, ("Command1", 0), ("Command2", 1), ("RichTextBox1", 2));
    }

    [AvaloniaFact]
    public void A_cut_Frame_and_its_contents_free_two_TabIndexes() // t5
    {
        using var vm = Open(FormWithFrame);
        Select(vm, "Frame1");

        vm.CutSelectedControls();
        vm.PasteControls();

        SavedTabIndexes(vm, ("Command1", 0), ("Command2", 1), ("Frame1", 2), ("Check1", 3));
        ReadSaved(vm).SubComponents.Single(c => c.Name == "Frame1").SubComponents
            .Should().ContainSingle(c => c.Name == "Check1");
    }

    [AvaloniaFact]
    public void Undo_of_Delete_restores_the_TabIndexes_and_original_stacking() // t2, HexIDE's chosen Undo
    {
        using var vm = Open(FormWithRichTextBox);
        Select(vm, "RichTextBox1");

        vm.DeleteSelected();
        vm.UndoStack.Undo();

        SavedTabIndexes(vm, ("Command1", 0), ("RichTextBox1", 1), ("Command2", 2));
        ReadSaved(vm).SubComponents.Select(c => c.Name).Should().Equal("Command1", "RichTextBox1", "Command2");
    }

    [AvaloniaFact]
    public void Redo_of_Delete_closes_the_gap_again()
    {
        using var vm = Open(FormWithRichTextBox);
        Select(vm, "RichTextBox1");

        vm.DeleteSelected();
        vm.UndoStack.Undo();
        vm.UndoStack.Redo();

        SavedTabIndexes(vm, ("Command1", 0), ("Command2", 1));
    }

    [AvaloniaFact]
    public void Deleting_a_control_inside_a_kept_Frame_closes_its_gap()
    {
        using var vm = Open(FormWithFrame);
        Select(vm, "Check1");

        vm.DeleteSelected();

        SavedTabIndexes(vm, ("Command1", 0), ("Frame1", 1), ("Command2", 2));
    }

    // #6553: the kept Frame still held the removed control, so the save wrote it back.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_control_removed_from_a_kept_Frame_is_not_saved_and_Undo_puts_it_back(bool cut)
    {
        using var vm = Open(FormWithFrame);
        Select(vm, "Check1");

        if (cut)
            vm.CutSelectedControls();
        else
            vm.DeleteSelected();

        Contents(ReadSaved(vm), "Frame1").Should().BeEmpty();

        vm.UndoStack.Undo();

        Contents(ReadSaved(vm), "Frame1").Should().Equal("Check1");
        SavedTabIndexes(vm, ("Command1", 0), ("Frame1", 1), ("Check1", 2), ("Command2", 3));

        static IEnumerable<string> Contents(VBSerializedComponent form, string container) =>
            form.SubComponents.Single(c => c.Name == container).SubComponents.Select(c => c.Name);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Removing_several_controls_closes_each_gap(bool cut)
    {
        using var vm = Open(FormWithFrame);
        var before = Save(vm);
        Select(vm, "Command1", "Check1");

        if (cut)
            vm.CutSelectedControls();
        else
            vm.DeleteSelected();

        SavedTabIndexes(vm, ("Frame1", 0), ("Command2", 1));
        vm.UndoStack.Undo();
        Save(vm).Should().Be(before);
        vm.UndoStack.Redo();
        SavedTabIndexes(vm, ("Frame1", 0), ("Command2", 1));
    }

    [AvaloniaFact]
    public void Raw_and_carried_TabIndexes_close_up_and_round_trip_through_Undo()
    {
        using var vm = Open(FormWithCarriedIndexes);
        var list = vm.AllComponents.Single(c => c.Name == "ListView1").Instance;
        var before = Save(vm);
        Select(vm, "Command1");

        vm.DeleteSelected();

        SavedTabIndexes(vm, ("ListView1", 0), ("Frame1", 1), ("tbToolBar", 2), ("imlIcons", 3), ("Command2", 4));
        list.GetPropertyOrDefault(VBProperties.TabIndexProperty).Should().Be(0);
        var after = Save(vm);
        after.Should().Contain("TabIndex        =   0  'raw").And.Contain("TabIndex = 99");
        vm.UndoStack.Undo();
        Save(vm).Should().Be(before);
        list.GetPropertyOrDefault(VBProperties.TabIndexProperty).Should().Be(1);
        vm.UndoStack.Redo();
        Save(vm).Should().Be(after);
    }

    [AvaloniaTheory]
    [InlineData("ListView1", 4)]
    [InlineData("Frame1", 2)]
    public void Removing_a_raw_TabIndex_or_carried_contents_frees_their_numbers(string name, int nextIndex)
    {
        using var vm = Open(FormWithCarriedIndexes);
        Select(vm, name);

        vm.DeleteSelected();

        ReadSaved(vm).SubComponents.Single(c => c.Name == "Command2").Properties["TabIndex"].Should().Be(nextIndex);
    }

    public void Dispose() => DesignerClipboard.Clear();
}
