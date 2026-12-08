using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

public class UserControlPasteTabIndexTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    private static FormEditViewModel Open(string userControlProperties = "      TabIndex = 1")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var deserializer = new FormDeserializer();
        var sink = new Sink();
        var control = deserializer.Deserialize(project, """
            VERSION 5.00
            Begin VB.UserControl UserControl1
               ClientHeight = 600
               ClientWidth = 1200
            End
            Attribute VB_Name = "UserControl1"
            """, sink)!;
        var module = new ModuleDefinition(project, "UserControl1", ModuleKind.UserControl);
        module.UpdateFormPart(control);
        project.AddModule(module);
        var registry = new Dictionary<string, ComponentBaseClass>();
        registry["P.UserControl1"] = UserControlComponentClass.ForModule("P.UserControl1", control, registry);
        var form = deserializer.Deserialize(project, $$"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 4500
               ClientWidth = 6000
               Begin VB.CommandButton Command1
                  TabIndex = 0
               End
               Begin P.UserControl1 UserControl11
            {{userControlProperties}}
               End
               Begin VB.CommandButton Command2
                  TabIndex = 2
               End
            End
            Attribute VB_Name = "Form1"
            """, sink, extraComponents: registry)!;
        project.AddForm(form);
        var localization = Substitute.For<ILocalizationService>();
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(), localization);
        return new FormEditViewModel(toolbox, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), null!, null!,
            Substitute.For<ISettingsService>(), localization).Initialize(form);
    }

    private static ComponentInstanceViewModel CopyAndPaste(FormEditViewModel vm, string name)
    {
        var source = vm.AllComponents.Single(c => c.Name == name);
        vm.SelectedComponent = source;
        vm.SetSelectedComponents([source]);
        vm.CopySelectedControls();
        vm.PasteControls();
        return vm.SelectedComponent!;
    }

    private static Dictionary<string, string?> SavedTabIndexes(FormEditViewModel vm)
    {
        vm.CommitLayout();
        var (text, _) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");
        var blocks = Regex.Matches(text.ReplaceLineEndings("\n"), @"^   Begin \S+ (\w+)[ \t]*\n(.*?)^   End$",
            RegexOptions.Multiline | RegexOptions.Singleline);
        return blocks.ToDictionary(block => block.Groups[1].Value, block =>
        {
            var index = Regex.Match(block.Groups[2].Value, @"^\s*TabIndex\s*=\s*(\d+)",
                RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return index.Success ? index.Groups[1].Value : null;
        });
    }

    // VB6 SP6 IDE, 2026-12-08, q9 in oracle PR #6534 (https://github.com/hexide-io/HexIDE/pull/6534).
    [AvaloniaFact]
    public void A_pasted_project_UserControl_saves_its_own_TabIndex()
    {
        using var vm = Open();

        CopyAndPaste(vm, "UserControl11");

        SavedTabIndexes(vm).Should().BeEquivalentTo(new Dictionary<string, string?>
        {
            ["Command1"] = "0", ["UserControl11"] = "1", ["Command2"] = "2", ["UserControl12"] = "3",
        });
    }

    [AvaloniaFact]
    public void A_pasted_CommandButton_still_takes_the_next_TabIndex()
    {
        using var vm = Open();

        CopyAndPaste(vm, "Command1");

        SavedTabIndexes(vm).Should().BeEquivalentTo(new Dictionary<string, string?>
        {
            ["Command1"] = "0", ["UserControl11"] = "1", ["Command2"] = "2", ["Command3"] = "3",
        });
    }

    [AvaloniaFact]
    public void A_pasted_UserControl_without_a_TabIndex_line_keeps_it_absent()
    {
        using var vm = Open("");

        CopyAndPaste(vm, "UserControl11");

        var indexes = SavedTabIndexes(vm);
        indexes.Should().Contain("UserControl11", null).And.Contain("UserControl12", null);
    }

    [AvaloniaFact]
    public void A_raw_TabIndex_is_matched_without_regard_to_case_and_keeps_its_place()
    {
        using var vm = Open("      ZFirst = 10\n      tAbInDeX = 1  'tab order\n      ALast = 20");
        var source = vm.AllComponents.Single(c => c.Name == "UserControl11").Instance.UnknownRawProperties;

        var copy = CopyAndPaste(vm, "UserControl11").Instance.UnknownRawProperties;

        copy.Select(raw => raw.Name).Should().Equal("ZFirst", "tAbInDeX", "ALast");
        (copy[0], copy[2]).Should().Be((source[0], source[2]));
        SavedTabIndexes(vm).Should().Contain("UserControl11", "1").And.Contain("UserControl12", "3");
        var row = new RawPropertyViewModel(copy[1], Substitute.For<ILocalizationService>(),
            ProjectFormats.Of(vm.FormDefinition!.Owner));
        row.Value.Should().Be("3  'tab order");
    }
}
