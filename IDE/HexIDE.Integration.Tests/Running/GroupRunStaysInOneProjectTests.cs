using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Printing;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;

namespace HexIDE.Integration.Tests.Running;

/// <summary>
/// A run is one project of an open group, and reaches no code in another. The question before a run names only the project it
/// runs (<see cref="CodeTrust.AskAsync"/>), so if a run is ever let into a second project, that question has to name both.
/// </summary>
public sealed class GroupRunStaysInOneProjectTests : IDisposable
{
    private readonly string ran = Path.Join(Path.GetTempPath(), "hexide-group-run-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => File.Delete(ran);

    [AvaloniaTheory]
    [InlineData("Reached")]
    [InlineData("Call LibraryModule.Reached")]
    [InlineData("Library.LibraryModule.Reached")]
    [InlineData("Dim c As New LibraryClass: Debug.Print c.Answer")]
    [InlineData("Dim c As Object: Set c = New Library.LibraryClass")]
    [InlineData("Dim c As Object: Set c = CreateObject(\"Library.LibraryClass\")")]
    public async Task Code_in_another_project_of_the_group_never_runs(string reach)
    {
        var library = new ProjectDefinition(VBProjectType.OleDll, "Library");
        AddLibraryCode(library);
        var program = Program(reach);
        var manager = new ProjectManager(Substitute.For<IEditorService>(), Substitute.For<IEventBus>());
        manager.AddProject(library);
        manager.AddProject(program);

        await Run(program);

        File.Exists(ran).Should().BeFalse("the question before the run named only Program's files");
    }

    // The same reach works when the code is the running project's own, so the cases above fail for where the code is.
    [AvaloniaTheory]
    [InlineData("Reached")]
    [InlineData("Call LibraryModule.Reached")]
    [InlineData("Dim c As New LibraryClass: Debug.Print c.Answer")]
    public async Task The_same_code_in_the_running_project_does_run(string reach)
    {
        var program = Program(reach);
        AddLibraryCode(program);

        (await Run(program)).Should().BeNull();

        File.Exists(ran).Should().BeTrue();
    }

    private static ProjectDefinition Program(string reach)
    {
        var program = new ProjectDefinition(VBProjectType.EXE, "Program") { StartsAtSubMain = true };
        Add(program, "Module1", ModuleKind.StandardModule, $"Sub Main()\r\n    {reach}\r\nEnd Sub\r\n");
        return program;
    }

    // Each way in writes the file: the procedure, and the class as it's made.
    private void AddLibraryCode(ProjectDefinition project)
    {
        var writes = $"    Open \"{ran}\" For Output As #1\r\n    Close #1\r\n";
        Add(project, "LibraryModule", ModuleKind.StandardModule, "Public Sub Reached()\r\n" + writes + "End Sub\r\n");
        Add(project, "LibraryClass", ModuleKind.ClassModule,
            "Private Sub Class_Initialize()\r\n" + writes + "End Sub\r\nPublic Function Answer() As Long\r\n    Answer = 42\r\nEnd Function\r\n");
    }

    // How the run failed, or null: refused before it started, or ended by an error.
    private static async Task<string?> Run(ProjectDefinition program)
    {
        var printed = new PrintedDocumentsViewModel(Substitute.For<ILocalizationService>(), Substitute.For<IStatusBarService>(),
            Substitute.For<ISettingsService>());
        using var engine = new InterpreterRunEngine(TestRunners.Services(
            new ProgramHost(Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(), printed)));
        var start = engine.Prepare(program);
        if (start.Run is not { } run)
            return start.Failure?.ToString() ?? "refused";
        return (await run.RunToEndAsync().WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken))?.ToString();
    }

    private static void Add(ProjectDefinition project, string name, ModuleKind kind, string code)
    {
        var module = new ModuleDefinition(project, name, kind);
        module.UpdateCode(code);
        project.AddModule(module);
    }
}
