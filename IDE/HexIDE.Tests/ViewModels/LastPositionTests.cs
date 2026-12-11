using System.Reflection;
using System.Windows.Input;
using Avalonia.Threading;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Projects;

namespace HexIDE.Tests.ViewModels;

// The steps both classes below take, over whichever composition each has. Running a project needs the Basic provider's
// interpreter, so the one test that runs composes it, with VB6's format; the rest compose the IDE alone, and their projects
// have a stand-in format (#3663).
internal static class LastPositionSteps
{
    // Reflection keeps these behavior tests runnable against main's disabled placeholder.
    public static ICommand? Command(DISetup composition) =>
        composition.Root.GetType().GetProperty("LastPositionCommand")?.GetValue(composition.Root) as ICommand;
    public static CodeEditorViewModel Active(DISetup composition) => (CodeEditorViewModel)composition.DocumentDockService.ActiveDocument!;
    public static void Press(DISetup composition) => Command(composition)?.Execute(null);
    public static int Line(CodeEditorViewModel vm) => vm.Document.GetLineByOffset(vm.CaretOffset).LineNumber;
    public static void Move(CodeEditorViewModel vm, int line, int column = 1) =>
        vm.CaretOffset = vm.Document.GetLineByNumber(line).Offset + column - 1;

    public static CodeEditorViewModel Open(DISetup composition, string name = "Module1", ProjectDefinition? project = null)
    {
        _ = composition.Root;
        project ??= TestHelpers.CreateProject();
        if (!composition.ProjectManager.LoadedProjects.Contains(project)) composition.ProjectManager.AddProject(project);
        var module = TestHelpers.CreateModule(project, name);
        module.UpdateCode("Option Explicit\nSub Main()\n    Foo\n    Bar\nEnd Sub\n\nSub Foo()\n    Debug.Print 1\nEnd Sub\n\nSub Bar()\n    Debug.Print 2\nEnd Sub\n");
        project.AddModule(module);
        composition.EditorService.EditCode(module);
        return Active(composition);
    }

    public static void Edit(CodeEditorViewModel vm, int line, bool leave = true)
    {
        Move(vm, line);
        vm.CaretOffset = vm.Document.GetLineByNumber(line).EndOffset;
        vm.Document.Insert(vm.CaretOffset, " ' a");
        vm.CaretOffset += 4;
        // Unit tests deliver TextEntered's notification; the integration tests deliver actual text input.
        typeof(CodeEditorViewModel).GetMethod("LastPositionTextEntered", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.Invoke(vm, [" ' a"]);
        if (leave) Move(vm, 1);
    }

    public static async Task Unload(DISetup composition) =>
        await Dispatcher.UIThread.InvokeAsync(() => composition.ProjectManager.UnloadAllProjects());
}

// Measurements: docs/vb6-fidelity-oracle/view-last-position.md and https://github.com/hexide-io/HexIDE/pull/5426.
public class LastPositionTests : IdeCompositionTestBase
{
    public override async ValueTask DisposeAsync()
    {
        try
        {
            await LastPositionSteps.Unload(Composition);
        }
        finally { await base.DisposeAsync(); }
    }

    private MainViewViewModel Root => Composition.Root;
    private ICommand? Command => LastPositionSteps.Command(Composition);
    private CodeEditorViewModel Active => LastPositionSteps.Active(Composition);
    private void Press() => LastPositionSteps.Press(Composition);
    private static int Line(CodeEditorViewModel vm) => LastPositionSteps.Line(vm);
    private static void Move(CodeEditorViewModel vm, int line, int column = 1) => LastPositionSteps.Move(vm, line, column);
    // The command is the IDE's whatever format a project has, so every project here shares one stand-in (#3663).
    private readonly StandInFormat _format = new();

    private CodeEditorViewModel Open(string name = "Module1", ProjectDefinition? project = null)
    {
        project ??= TestHelpers.CreateProject();
        project.Format ??= _format;
        return LastPositionSteps.Open(Composition, name, project);
    }
    private static void Edit(CodeEditorViewModel vm, int line, bool leave = true) => LastPositionSteps.Edit(vm, line, leave);

    [AvaloniaFact]
    public void FreshHistoryIsDisabled()
    {
        _ = Root;
        (Command?.CanExecute(null) ?? false).Should().BeFalse();
    }

    [AvaloniaFact]
    public void EditedLineEnablesCommandAndLandsAtColumnOne()
    {
        var vm = Open();
        Edit(vm, 4);
        (Command?.CanExecute(null) ?? false).Should().BeTrue();
        Press();
        vm.CaretOffset.Should().Be(vm.Document.GetLineByNumber(4).Offset);
    }

    [AvaloniaFact]
    public void ThreeEditsCycleNewestFirstWithoutRecordingPresses()
    {
        var vm = Open();
        foreach (var line in new[] { 4, 9, 13 }) Edit(vm, line);
        var landed = new List<int>();
        for (var i = 0; i < 4; i++) { Press(); landed.Add(Line(vm)); }
        landed.Should().Equal(13, 9, 4, 13);
    }

    [AvaloniaFact]
    public void TenEditsKeepEightEntries()
    {
        var vm = Open();
        vm.Document.Text = string.Join("\n", Enumerable.Range(1, 10).Select(i => $"Sub P{i}()\n    Debug.Print {i}\nEnd Sub"));
        for (var i = 0; i < 10; i++) Edit(vm, i * 3 + 2);
        var landed = new List<int>();
        for (var i = 0; i < 12; i++) { Press(); landed.Add(Line(vm)); }
        landed.Should().Equal(29, 26, 23, 20, 17, 14, 11, 8, 29, 26, 23, 20);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void FindRecordsTheLineLeftAndRepeatedPressStaysThere(bool repeat)
    {
        var vm = Open();
        Move(vm, 4, 5);
        var find = new FindReplaceViewModel(Substitute.For<IWindowManager>(), Composition.DocumentDockService,
            Substitute.For<ILocalizationService>()) { SearchText = "Print 2" };
        find.FindNextCommand.Execute(null);
        Line(vm).Should().Be(13);
        Press();
        if (repeat) Press();
        vm.CaretOffset.Should().Be(vm.Document.GetLineByNumber(4).Offset);
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(-1)]
    public void EntryLineNumberStaysPutAfterInsertionOrWholeLineDeletion(int direction)
    {
        var vm = Open();
        Edit(vm, 13);
        var line = vm.Document.GetLineByNumber(7);
        if (direction > 0) vm.Document.Insert(line.Offset, "\n\n");
        else vm.Document.Remove(line.Offset, line.TotalLength);
        Move(vm, 1);
        Press();
        vm.CaretOffset.Should().Be(vm.Document.GetLineByNumber(13).Offset);
    }

    [AvaloniaFact]
    public void PastEndGoesToLastLine()
    {
        var vm = Open();
        Edit(vm, 13);
        var start = vm.Document.GetLineByNumber(2).Offset;
        vm.Document.Remove(start, vm.Document.GetLineByNumber(10).Offset - start);
        Move(vm, 1);
        Press();
        vm.CaretOffset.Should().Be(vm.Document.GetLineByNumber(vm.Document.LineCount).Offset);
    }

    [AvaloniaFact]
    public void PressLeavingEditedLineUsesOldEntryThenNewEntry()
    {
        var vm = Open();
        Edit(vm, 13);
        Edit(vm, 4, leave: false);
        var landed = new List<int>();
        for (var i = 0; i < 3; i++) { Press(); landed.Add(Line(vm)); }
        landed.Should().Equal(13, 4, 13);
    }

    [AvaloniaFact]
    public void ConsecutiveEditsOnSameLineCoalesce()
    {
        var vm = Open();
        Edit(vm, 4); Edit(vm, 4); Edit(vm, 9);
        var landed = new List<int>();
        for (var i = 0; i < 3; i++) { Press(); landed.Add(Line(vm)); }
        landed.Should().Equal(9, 4, 9);
    }

    [AvaloniaFact]
    public void NewEntryRestartsCycle()
    {
        var vm = Open();
        foreach (var line in new[] { 4, 9, 13 }) Edit(vm, line);
        Press(); Press();
        Edit(vm, 5);
        Press();
        Line(vm).Should().Be(5);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void OtherWindowIsActivatedAndClosedWindowReopens(bool close)
    {
        var first = Open();
        var identity = first.Identity;
        Edit(first, 4);
        var secondProject = TestHelpers.CreateProject("SecondProject");
        var second = Open("Module2", secondProject);
        var groupPath = Path.Combine(Path.GetTempPath(), "LastPosition.vbg");
        var group = new ProjectGroupDefinition("LastPositionGroup") { AbsolutePath = groupPath };
        Composition.ProjectManager.CurrentGroup = group;
        Composition.ProjectManager.StartupProject = identity.Project;
        Edit(second, 9);
        if (close) Composition.DocumentDockService.CloseDocument(first);
        Press(); Line(Active).Should().Be(9);
        Press();
        Active.Identity.Should().Be(identity);
        Line(Active).Should().Be(4);
        Press(); Active.Should().BeSameAs(second);
        Composition.ProjectManager.CurrentGroup.Should().BeSameAs(group);
        group.Name.Should().Be("LastPositionGroup");
        group.AbsolutePath.Should().Be(groupPath, "reopening code must keep the group saved");
        Composition.ProjectManager.LoadedProjects.Should().Equal(identity.Project, secondProject);
        Composition.ProjectManager.StartupProject.Should().BeSameAs(identity.Project);
    }

    [AvaloniaFact]
    public void RemovedModuleEntriesAreDropped()
    {
        var first = Open("Module2");
        Edit(first, 9);
        var second = Open("Module1", first.Identity.Project);
        Edit(second, 4);
        first.Identity.Project.DeleteModule(first.Identity.Module!);
        Press(); Line(Active).Should().Be(4);
        Press(); Line(Active).Should().Be(4);
        Active.Should().BeSameAs(second);
    }

    [AvaloniaFact]
    public void UnloadedProjectDoesNotKeepHistoryWhenReopened()
    {
        var vm = Open();
        Edit(vm, 4);
        var project = vm.Identity.Project;
        var module = vm.Identity.Module!;
        Composition.ProjectManager.UnloadAllProjects();
        Composition.ProjectManager.AddProject(project);
        Composition.EditorService.EditCode(module);
        (Command?.CanExecute(null) ?? false).Should().BeFalse();
    }

    [AvaloniaFact]
    public void FindAndEditsShareEightEntries()
    {
        var vm = Open();
        vm.Document.Text = string.Join("\n", Enumerable.Range(1, 10).Select(i => $"Sub P{i}()\n    Debug.Print {i}\nEnd Sub"));
        for (var i = 0; i < 8; i++) Edit(vm, i * 3 + 2);
        Move(vm, 1);
        var find = new FindReplaceViewModel(Substitute.For<IWindowManager>(), Composition.DocumentDockService,
            Substitute.For<ILocalizationService>()) { SearchText = "Print 10" };
        find.FindNextCommand.Execute(null);
        var landed = new List<int>();
        for (var i = 0; i < 10; i++) { Press(); landed.Add(Line(vm)); }
        landed.Should().Equal(1, 23, 20, 17, 14, 11, 8, 5, 1, 23);
    }
}

/// <summary>
/// <see cref="LastPositionTests"/>' one test that runs the project, which needs the Basic provider's interpreter, so it
/// composes it, with VB6's format as its projects' fallback (#3663). Its <c>run: false</c> row is the control for
/// <c>run: true</c>, and stays beside it.
/// </summary>
public class LastPositionRunTests : CompositionTestBase, IClassFixture<Vb6FormatFixture>
{
    public override async ValueTask DisposeAsync()
    {
        try
        {
            await LastPositionSteps.Unload(Composition);
        }
        finally { await base.DisposeAsync(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void RunAddsCaretLineAndControlKeepsOnlyEdit(bool run)
    {
        var vm = LastPositionSteps.Open(Composition);
        // Output is unrelated to RunStarting; earlier roots retain Immediate listeners on the global program.
        vm.Document.Text = vm.Document.Text.Replace("Debug.Print", "' Debug.Print");
        vm.Identity.Project.StartsAtSubMain = true;
        LastPositionSteps.Edit(vm, 4);
        LastPositionSteps.Move(vm, 12, 10);
        if (run)
        {
            Composition.ProjectRunnerService.RunStartupProject();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Composition.ProjectRunnerService.IsRunning.Should().BeFalse();
        }
        var landed = new List<int>();
        for (var j = 0; j < 3; j++) { LastPositionSteps.Press(Composition); landed.Add(LastPositionSteps.Line(vm)); }
        landed.Should().Equal(run ? new[] { 12, 4, 12 } : new[] { 4, 4, 4 });
    }
}
