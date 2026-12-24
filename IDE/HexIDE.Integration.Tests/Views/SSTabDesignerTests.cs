using System;
using System.Linq;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using HexIDE.Controls;
using HexIDE.Imaging;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.VisualDesigner;
using NSubstitute;
using Avalonia.Headless.XUnit;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Integration.Tests.Views;

public class SSTabDesignerTests : WindowTestFixture
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    private static FormEditViewModel Designer(string? source = null,
        System.Collections.Generic.IReadOnlyDictionary<int, byte[]>? records = null)
    {
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "Probe"), source ?? """
            VERSION 5.00
            Begin VB.Form Form1
               ClientWidth = 6000
               ClientHeight = 4000
               Begin TabDlg.SSTab SSTab1
                  Width = 4995
                  Height = 3195
                  _ExtentX = 8811
                  _ExtentY = 5636
                  Tab = 1
                  Tab(0).ControlEnabled = 0
                  Tab(0).Control(0) = "Command1"
                  Tab(0).ControlCount = 1
                  Tab(1).ControlEnabled = -1
                  Tab(1).Control(0) = "Text1"
                  Tab(1).ControlCount = 1
                  Begin VB.CommandButton Command1
                     Left = -74670
                     Top = 630
                     Width = 1515
                     Height = 495
                  End
                  Begin VB.TextBox Text1
                     Left = 480
                     Top = 1230
                     Width = 1215
                     Height = 390
                  End
               End
            End
            Attribute VB_Name = "Form1"
            """, new Sink(), records)!;
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(),
            InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        return new FormEditViewModel(toolbox, Substitute.For<IEventBus>(), null!, null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
    }

    private static FormEditViewModel FreshSSTab()
    {
        var vm = Designer();
        vm.SelectedComponent = vm.AllComponents.Single(c => c.Instance.BaseClass is SSTabComponentClass);
        vm.DeleteSelected();
        vm.SpawnControlCenter(SSTabComponentClass.Instance);
        return vm;
    }

    private static void ShowPage(FormEditViewModel vm, int page)
    {
        var tab = vm.AllComponents.Single(c => c.Instance.BaseClass is SSTabComponentClass);
        vm.SwitchDesignerPage(new Point(tab.RelativeLeft + 10 + page * 40, tab.RelativeTop + 8))
            .Should().BeTrue();
    }

    private const string SavedPictureLine = """TabPicture(1)   =   "Form1.frx":0000""";

    // VB6 SP6 IDE measurements: https://github.com/hexide-io/HexIDE/issues/7566
    private static (string Source, byte[] Companion) SavedPictureForm()
    {
        var source = $$"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientWidth = 6000
               ClientHeight = 4000
               Begin TabDlg.SSTab SSTab1
                  Width = 4995
                  Height = 3195
                  _ExtentX = 8811
                  _ExtentY = 5636
                  Tab = 1
                  TabHeight = 1000
                  TabCaption(1) = "Second"
                  {{SavedPictureLine}}
                  Tab(1).ControlEnabled = -1
                  Tab(1).ControlCount = 0
               End
            End
            Attribute VB_Name = "Form1"
            """;
        var pixels = File.ReadAllBytes(Path.Combine(RepoTree.Root(), "corpus", "inbox-controls", "input",
            "imagelist", "pictures", "r16.bmp"));
        var stdPictureHeader = Convert.FromHexString("0452E30B918FCE119DE300AA004BB8516C740000");
        return (source, [.. BitConverter.GetBytes(24 + pixels.Length), .. stdPictureHeader,
            .. BitConverter.GetBytes(pixels.Length), .. pixels]);
    }

    [AvaloniaFact]
    public void DesignerDrawsTheSavedTabPicture()
    {
        var (source, companion) = SavedPictureForm();
        using var vm = Designer(source, FrxDeserializer.Read(companion, source));
        var tab = vm.AllComponents.Single(c => c.Instance.BaseClass is SSTabComponentClass);
        var renderer = new ControlRenderer { Width = 333, Height = 213 };
        var window = new Window { Width = 400, Height = 300, Content = renderer };
        window.Show();
        try
        {
            var preview = new InProcessDesignerPictures(renderer).Draw(tab.Instance, new DesignerDrawRequest(333, 213, default));
            preview.Pixels.Chunk(4).Take(333 * 38).Count(pixel => pixel is [0 or 255, 0, 255, 255])
                .Should().Be(16 * 16);
            var visual = (VBSSTab)SSTabComponentClass.Instance.InstantiateForDesigner(tab.Instance);
            visual.TabPicture(1).Limit.Should().Be(PictureLimits.Preview);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void UntouchedDesignerSavePreservesTheTabPictureLineAndCompanion()
    {
        var (source, companion) = SavedPictureForm();
        using var vm = Designer(source, FrxDeserializer.Read(companion, source));
        vm.FlushComponentsToModel();

        var (text, savedCompanion) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");

        static string[] PictureLines(string form) => form.ReplaceLineEndings("\n").Split('\n')
            .Where(line => line.TrimStart().StartsWith("TabPicture(", StringComparison.Ordinal)).ToArray();
        PictureLines(text).Should().Equal(PictureLines(source));
        savedCompanion.Should().Equal(companion);
    }

    // Form A: https://github.com/hexide-io/HexIDE/pull/6445
    private static string ArrayForm(string pageOne = "Text1(1)") => $$"""
        VERSION 5.00
        Begin VB.Form Form1
           ClientWidth = 6000
           ClientHeight = 4000
           Begin TabDlg.SSTab SSTab1
              Width = 4995
              Height = 3195
              _ExtentX = 8811
              _ExtentY = 5636
              Tabs = 2
              Tab(0).ControlEnabled = -1
              Tab(0).Control(0) = "Text1(0)"
              Tab(0).ControlCount = 1
              Tab(1).ControlEnabled = 0
              Tab(1).Control(0) = "{{pageOne}}"
              Tab(1).ControlCount = 1
              Begin VB.TextBox Text1
                 Index = 0
                 Left = 120
                 Top = 600
                 Width = 1215
                 Height = 390
              End
              Begin VB.TextBox Text1
                 Index = 1
                 Left = -74880
                 Top = 900
                 Width = 1215
                 Height = 390
              End
              Begin VB.TextBox Text1
                 Index = 2
                 Left = -74880
                 Top = 1200
                 Width = 1215
                 Height = 390
              End
           End
        End
        Attribute VB_Name = "Form1"
        """;

    [AvaloniaFact]
    public void DesignerSwitchesTheListedArrayElements()
    {
        using var vm = Designer(ArrayForm());
        vm.IsReadOnly.Should().BeFalse();
        var elements = vm.AllComponents.Where(c => c.Name == "Text1")
            .OrderBy(c => PropertyText.ArrayIndexOf(c.Instance)).ToArray();
        elements.Select(c => c.RelativeLeft * 15).Should().Equal(120, -74880, -74880);
        vm.SwitchDesignerPage(new Point(150, 8)).Should().BeTrue();
        elements.Select(c => c.RelativeLeft * 15).Should().Equal(-74880, 120, -74880);
        vm.SwitchDesignerPage(new Point(40, 8)).Should().BeTrue();
        elements.Select(c => c.RelativeLeft * 15).Should().Equal(120, -74880, -74880);
    }

    [AvaloniaFact]
    public void RewritingListsSavesArrayIndexSpellings()
    {
        using var vm = Designer(ArrayForm());
        var tab = vm.AllComponents.Single(c => c.Instance.BaseClass is SSTabComponentClass).Instance;
        var saved = tab.GetPropertyOrDefault(SSTabSavedState.Property);
        vm.FlushComponentsToModel();
        tab.GetPropertyOrDefault(SSTabSavedState.Property).Should().BeSameAs(saved);

        vm.SwitchDesignerPage(new Point(150, 8)).Should().BeTrue();
        vm.FlushComponentsToModel();
        var (text, _) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");
        text.ReplaceLineEndings("\n").Split('\n').Select(line => line.TrimStart())
            .Where(line => line.StartsWith("Tab(", StringComparison.Ordinal) && line.Contains(".Control("))
            .Should().Equal(
                "Tab(0).Control(0)=   \"Text1(0)\"",
                "Tab(0).Control(0).Enabled=   0   'False",
                "Tab(1).Control(0)=   \"Text1(1)\"",
                "Tab(1).Control(0).Enabled=   0   'False");
    }

    // Forms C and D: https://github.com/hexide-io/HexIDE/pull/6445
    [AvaloniaTheory]
    [InlineData("Text1(5)")]
    [InlineData("Nothing1")]
    public void DesignerIgnoresUnresolvedNamesWhenSwitchingPages(string name)
    {
        using var vm = Designer(ArrayForm(name));
        vm.IsReadOnly.Should().BeFalse();
        vm.SwitchDesignerPage(new Point(150, 8)).Should().BeTrue();
        vm.AllComponents.Where(c => c.Name == "Text1").Select(c => c.RelativeLeft * 15)
            .Should().OnlyContain(left => left == -74880);
        var tab = vm.AllComponents.Single(c => c.Instance.BaseClass is SSTabComponentClass).Instance;
        tab.GetPropertyOrDefault(SSTabSavedState.Property)!.Number("Tab(1).ControlCount", -1).Should().Be(0);
    }

    // VB6 SP6 saves 1, 2 and 4: docs/vb6-fidelity-oracle/in-box-controls-the-sstab.md (#5242).
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void ToolboxSSTabWritesMeasuredPageLinesAndEmptyPictures(int save)
    {
        var vm = FreshSSTab();
        if (save >= 2)
            ShowPage(vm, 1);
        if (save == 4)
        {
            ShowPage(vm, 2);
            ShowPage(vm, 0);
        }
        vm.FlushComponentsToModel();
        var (text, companion) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");
        var expected = new System.Collections.Generic.List<string>();
        var showing = save == 2 ? 1 : 0;
        var pictures = save == 1 ? 1 : save == 2 ? 2 : 3;
        for (var page = 0; page < 3; page++)
        {
            expected.Add($"TabCaption({page})   =   \"Tab {page}\"");
            if (page < pictures)
                expected.Add($"TabPicture({page})   =   \"Form1.frx\":{page * 28:X4}");
            expected.Add($"Tab({page}).ControlEnabled=   " + (page == showing ? "-1  'True" : "0   'False"));
            expected.Add($"Tab({page}).ControlCount=   0");
        }
        text.ReplaceLineEndings("\n").Split('\n').Select(l => l.TrimStart())
            .Where(l => l.StartsWith("TabCaption(", StringComparison.Ordinal)
                || l.StartsWith("TabPicture(", StringComparison.Ordinal)
                || l.StartsWith("Tab(", StringComparison.Ordinal))
            .Should().Equal(expected);
        var record = Convert.FromHexString("180000000452E30B918FCE119DE300AA004BB8516C74000000000000");
        companion.Should().Equal(Enumerable.Range(0, pictures).SelectMany(_ => record));
    }

    [AvaloniaFact]
    public void LoadedSSTabAddsPicturesOnlyForShownPagesAndRetainsExistingRecords()
    {
        var vm = Designer();
        var tab = vm.AllComponents.Single(c => c.Instance.BaseClass is SSTabComponentClass).Instance;
        var record = Convert.FromHexString("180000000452E30B918FCE119DE300AA004BB8516C74000000000000");
        tab.UnknownRawProperties.Add(new("TabPicture(2)", ["TabPicture(2) = \"Original.frx\":0040"],
            new System.Collections.Generic.Dictionary<int, byte[]> { [0x40] = record }));
        vm.FlushComponentsToModel();
        tab.UnknownRawProperties.Should().NotContain(p => p.Name == "TabPicture(1)", "no other page has been shown (#7937)");
        vm.SwitchDesignerPage(new Point(40, 8)).Should().BeTrue();
        tab.UnknownRawProperties.Should().Contain(p => p.Name == "TabPicture(1)");
        vm.SwitchDesignerPage(new Point(260, 8)).Should().BeTrue();
        tab.UnknownRawProperties.Single(p => p.Name == "TabPicture(2)").Records![0x40]
            .Should().BeSameAs(record);
        var (text, companion) = new FormSerializer().Serialize(vm.FormDefinition!, "Renamed.frm");
        text.Should().Contain("\"Renamed.frx\":0000").And.Contain("\"Renamed.frx\":001C")
            .And.Contain("\"Renamed.frx\":0038");
        companion.Should().HaveCount(84);
    }

    [AvaloniaFact]
    public void ToolboxSSTabKeepsMeasuredSelectionAndHiddenChildOffsets()
    {
        var vm = FreshSSTab();
        ShowPage(vm, 1);
        var tab = vm.AllComponents.Single(c => c.Instance.BaseClass is SSTabComponentClass);
        vm.SpawnControlAt(CommandButtonComponentClass.Instance,
            new Rect(tab.RelativeLeft + 17, tab.RelativeTop + 25, 40, 20),
            new Point(tab.RelativeLeft + 17, tab.RelativeTop + 25));
        vm.FlushComponentsToModel();
        var (selected, _) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");
        selected.ReplaceLineEndings("\n").Should().Contain("Tab             =   1")
            .And.Contain("Left            =   255")
            .And.Contain("Tab(1).Control(0).Enabled=   0   'False");
        ShowPage(vm, 0);
        vm.FlushComponentsToModel();
        var (hidden, _) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");
        hidden.ReplaceLineEndings("\n").Should().NotContain("Tab             =")
            .And.Contain("Left            =   -74745")
            .And.Contain("Tab(1).Control(0).Enabled=   0   'False");
    }

    [AvaloniaFact]
    public void CaptionClickSwitchesDesignerPageAndSavesMeasuredPositionsWithoutUndo()
    {
        var vm = Designer();
        vm.IsReadOnly.Should().BeFalse();
        vm.SwitchDesignerPage(new Point(40, 8)).Should().BeTrue();
        vm.AllComponents.Single(c => c.Name == "Command1").RelativeLeft.Should().Be(22);
        vm.AllComponents.Single(c => c.Name == "Text1").RelativeLeft.Should().Be(-4968);
        vm.CanUndo.Should().BeFalse();
        var (text, _) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");
        text.ReplaceLineEndings("\n").Should().Contain("Left            =   330")
            .And.Contain("Left            =   -74520");
        vm.SwitchDesignerPage(new Point(150, 8)).Should().BeTrue();
        vm.AllComponents.Single(c => c.Name == "Text1").RelativeLeft.Should().Be(32);
    }

    [AvaloniaFact]
    public void DrawnChildJoinsCurrentPageAndSurvivesSaveReload()
    {
        var vm = Designer();
        vm.ToolsBoxToolViewModel.SelectedComponent = vm.ToolsBoxToolViewModel.Components
            .Single(c => c.BaseClass is CommandButtonComponentClass);
        vm.SpawnControlDrawn(new Point(60, 60), new Point(140, 90));
        vm.SwitchDesignerPage(new Point(40, 8)).Should().BeTrue();
        vm.FlushComponentsToModel();
        var added = vm.AllComponents.Single(c => c.Name == "Command2");
        added.RelativeLeft.Should().Be(-4940);
        var (text, companion) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "Reload"), text,
            new Sink(), companion is null ? null : FrxDeserializer.Read(companion, text))!;
        var tab = form.Components.Single(c => c.BaseClass is SSTabComponentClass);
        tab.GetPropertyOrDefault(SSTabSavedState.Property)!.Number("Tab(1).ControlCount", -1).Should().Be(2);
        tab.UnknownRawPropertyLines.Should().Contain(l => l.Contains("Tab(1).Control(1)") && l.Contains("Command2"));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DrawnSSTabPropertiesUseCorpusIndentationAtTheirNestingDepth(bool nested)
    {
        var vm = Designer();
        vm.SelectedComponent = vm.AllComponents.Single(c => c.Instance.BaseClass is SSTabComponentClass);
        vm.DeleteSelected();
        if (nested)
        {
            vm.ToolsBoxToolViewModel.SelectedComponent = vm.ToolsBoxToolViewModel.Components
                .Single(c => c.BaseClass is FrameComponentClass);
            vm.SpawnControlDrawn(new Point(0, 0), new Point(350, 250));
        }
        vm.ToolsBoxToolViewModel.SelectedComponent = new ComponentToolViewModel(vm.ToolsBoxToolViewModel,
            SSTabComponentClass.Instance, vm.ToolsBoxToolViewModel.Arrow.Icon);
        vm.SpawnControlDrawn(new Point(20, 30), new Point(300, 220));
        vm.SwitchDesignerPage(new Point(160, 38)).Should().BeTrue();
        vm.ToolsBoxToolViewModel.SelectedComponent = vm.ToolsBoxToolViewModel.Components
            .Single(c => c.BaseClass is CommandButtonComponentClass);
        vm.SpawnControlDrawn(new Point(60, 90), new Point(140, 120));
        vm.FlushComponentsToModel();

        var (text, _) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");
        var root = RepoTree.Root();
        var corpus = File.ReadAllText(Path.Combine(root, "corpus", "inbox-controls", "pending",
            "sstab", "Form1.frm")).ReplaceLineEndings("\n").Split('\n');
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var ownLines = lines.Where(l => l.TrimStart().StartsWith("Tab", StringComparison.Ordinal)
            && !l.TrimStart().StartsWith("TabIndex", StringComparison.Ordinal)).ToArray();
        ownLines.Should().Contain(l => l.TrimStart().StartsWith("Tab ", StringComparison.Ordinal));
        ownLines.Should().Contain(l => l.Contains("Tab(1).Control(0)") && l.Contains("Command1"));
        foreach (var line in ownLines)
        {
            var name = line.TrimStart().Split('=')[0].TrimEnd();
            var measured = corpus.Single(l => l.TrimStart().Split('=')[0].TrimEnd() == name);
            var indentation = measured.Length - measured.TrimStart().Length;
            line.Length.Should().Be(line.TrimStart().Length + indentation + (nested ? 3 : 0), name);
        }
    }

    [AvaloniaFact]
    public void CutAndPasteMovesChildToCurrentPage()
    {
        var vm = Designer();
        vm.SelectedComponent = vm.AllComponents.Single(c => c.Name == "Text1");
        vm.CutSelectedControls();
        vm.SwitchDesignerPage(new Point(40, 8)).Should().BeTrue();
        vm.SelectedComponent = vm.AllComponents.Single(c => c.Name == "SSTab1");
        vm.PasteControls();
        vm.SwitchDesignerPage(new Point(150, 8)).Should().BeTrue();
        var child = vm.AllComponents.Single(c => c.Name == "Text1");
        child.RelativeLeft.Should().Be(-5000);
        vm.FlushComponentsToModel();
        var (text, _) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");
        text.Should().Contain("Tab(0).Control(1)").And.Contain("Tab(1).ControlCount");
        vm.SwitchDesignerPage(new Point(40, 8)).Should().BeTrue();
        child.RelativeLeft.Should().Be(0);
    }

    [AvaloniaFact]
    public void CutSSTabChildPastedWithTheFormSelectedGoesToTheForm()
    {
        var vm = Designer();
        vm.SelectedComponent = vm.AllComponents.Single(c => c.Name == "Text1");
        vm.CutSelectedControls();

        vm.SelectedComponent = vm.Form;
        vm.PasteControls();

        var child = vm.AllComponents.Single(c => c.Name == "Text1");
        var container = child.Instance.Container ?? vm.Form.Instance;
        container.GetPropertyOrDefault(VBProperties.NameProperty).Should().Be(vm.Form.Name);
        child.RelativeLeft.Should().Be(0);
        child.RelativeTop.Should().Be(0);
    }

    [AvaloniaFact]
    public void PointerClickReachesCaptionThroughDesignerBitmap()
    {
        var vm = Designer();
        vm.ToolsBoxToolViewModel.SelectedComponent = vm.ToolsBoxToolViewModel.Arrow;
        var view = new FormEditView { DataContext = vm };
        var window = new Window { Width = 800, Height = 600, Content = view };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var canvas = view.FindControl<HexIDE.Controls.ControlsContainer>("ControlsContainer")!;
            var point = canvas.TranslatePoint(new Point(40, 8), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            vm.AllComponents.Single(c => c.Name == "Command1").RelativeLeft.Should().Be(22);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RenamedHiddenChildAndUndoOfDeletionKeepMembership()
    {
        var vm = Designer();
        var child = vm.AllComponents.Single(c => c.Name == "Command1");
        child.Instance.SetProperty(VBProperties.NameProperty, "Renamed");
        vm.SelectedComponent = child;
        vm.DeleteSelected();
        vm.FlushComponentsToModel();
        vm.UndoStack.Undo();
        vm.FlushComponentsToModel();
        var (text, _) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");
        text.Should().Contain("\"Renamed\"").And.NotContain("\"Command1\"");
        vm.SwitchDesignerPage(new Point(40, 8)).Should().BeTrue();
        child.RelativeLeft.Should().Be(22);
    }

    [AvaloniaFact]
    public void RewritingPageMembershipDoesNotAddAPictureToAnUnselectedSSTab()
    {
        using var vm = Designer();
        var child = vm.AllComponents.Single(c => c.Name == "Command1");
        vm.SelectedComponent = child;
        child.Instance.SetProperty(VBProperties.NameProperty, "Renamed");

        vm.FlushComponentsToModel();
        var (text, companion) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");

        text.Should().Contain("Tab(0).Control(0)=   \"Renamed\"").And.NotContain("TabPicture(");
        companion.Should().BeNull();
    }
}
