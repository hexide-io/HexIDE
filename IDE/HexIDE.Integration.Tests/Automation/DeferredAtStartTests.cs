using HexIDE.Debugging;
using HexIDE.Desktop.Server;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// <c>run_project</c> says which procedures the program started without (#7297). F5 leaves one that doesn't parse to its first
/// call, as VB6 does (#7204), so the reply said "Running" and the halt came later with no warning.
/// </summary>
public class DeferredAtStartTests
{
    private const string Broken = "    If Then\r\n";

    private static ProjectDefinition FormProject(string code)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDefinition(project, FormComponentClass.Instance, "Form1");
        project.AddForm(form);
        form.UpdateCode(form.Code + "\r\n" + code);
        return project;
    }

    private static void AddModule(ProjectDefinition project, string name, ModuleKind kind, string code)
    {
        var module = new ModuleDefinition(project, name, kind);
        module.UpdateCode(code);
        project.AddModule(module);
    }

    private static async Task<(MutateResult Reply, IReadOnlyList<DeferredProcedure> Left, IReadOnlyList<DeferredProcedure> Ended)> Run(
        ProjectDefinition project)
    {
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([project]);
        projects.StartupProject.Returns(project);
        var controller = new DebugController();
        var marks = new BreakpointService();
        var runner = TestRunners.WithInterpreter(new EventBus(), Substitute.For<IWindowManager>(), projects,
            composition.LocalizationService, controller, marks, new WatchService(), new RunScope());
        using var context = new IdeContext(projects, Substitute.For<IDocumentDockService>(), Substitute.For<ILspClient>(),
            null!, runner, null!, null!, null!, marks, controller, composition.Root, null!, null!, null!, null!,
            null!, null!, composition.LocalizationService, null!);
        IProjectRunnerService service = runner;
        try
        {
            var reply = await new HexIdeTools(context).RunProjectAsync(TestContext.Current.CancellationToken);
            var left = service.DeferredUntilFirstCall;
            runner.EndProject();
            for (var i = 0; i < 100 && runner.IsRunning; i++)
                await Task.Delay(20, TestContext.Current.CancellationToken);
            return (reply, left, service.DeferredUntilFirstCall);
        }
        finally
        {
            runner.EndProject();
        }
    }

    // The line is the error's own, counted from the top of the file, header included, as the code window numbers it.
    private static int LineOf(string file) =>
        Array.FindIndex(file.ReplaceLineEndings("\n").Split('\n'), line => line.Contains("If Then", StringComparison.Ordinal)) + 1;

    [AvaloniaFact]
    public async Task Run_project_lists_each_procedure_left_for_its_first_call_with_its_line()
    {
        var project = FormProject("Private Sub Bad()\r\n" + Broken + "End Sub\r\n");
        AddModule(project, "Tools", ModuleKind.StandardModule, "Public Sub Fine()\r\nEnd Sub\r\nPublic Sub Worse()\r\n\r\n" + Broken + "End Sub\r\n");
        AddModule(project, "Account", ModuleKind.ClassModule,
            "Public Property Get Total() As Long\r\n" + Broken + "End Property\r\nPublic Property Let Total(ByVal v As Long)\r\nEnd Property\r\n");

        var (reply, left, ended) = await Run(project);

        reply.Success.Should().BeTrue(reply.Error);
        var form = LineOf(FormCodeText.WholeFile(project.Forms[0]));
        int Module(string name) => LineOf(FormCodeText.WholeFile(project.Modules.Single(m => m.Name == name)));
        reply.Note.Should().StartWith("Running; ")
            .And.Contain("3 procedures don't compile, and each stops the program when it's first called: ")
            .And.Contain($"Form1.Bad, line {form} (").And.Contain($"Tools.Worse, line {Module("Tools")} (")
            .And.Contain($"Account.Total(Get), line {Module("Account")} (")
            .And.NotContain("Fine").And.NotContain("Total(Let)");
        left.Select(d => d.Location.Module + "." + d.Member).Should().Equal("Form1.Bad", "Tools.Worse", "Account.Total(Get)");
        ended.Should().BeEmpty("the list is the running program's");
    }

    [AvaloniaFact]
    public async Task Run_project_says_nothing_of_it_when_everything_compiles()
    {
        var (reply, left, _) = await Run(FormProject("Private Sub Fine()\r\nEnd Sub\r\n"));

        reply.Success.Should().BeTrue(reply.Error);
        reply.Note.Should().NotContain("compile");
        left.Should().BeEmpty();
    }

    // Sub Main is the engine's other way to build a program, and Start With Full Compile leaves nothing to a first call.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_engine_lists_them_for_a_Sub_Main_project_unless_everything_is_compiled_first(bool fullCompile)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        AddModule(project, "Entry", ModuleKind.StandardModule, "Sub Main()\r\nEnd Sub\r\nSub Bad()\r\n" + Broken + "End Sub\r\n");
        var engine = new HexIDE.Runtime.Running.InterpreterRunEngine(
            TestRunners.Services(Substitute.For<IProgramHost>()), new DebugController());

        var start = fullCompile ? engine.Prepare(project, new RunPreparation(CompileEverythingFirst: true)) : engine.Prepare(project);

        if (fullCompile)
        {
            start.Failure.Should().NotBeNull();
            start.DeferredUntilFirstCall.Should().BeEmpty();
            return;
        }
        start.DeferredUntilFirstCall.Should().ContainSingle().Which.Should().Match<DeferredProcedure>(d =>
            d.Member == "Bad" && d.Location == new ErrorLocation("Entry", LineOf(FormCodeText.WholeFile(project.Modules[0]))));
        start.Run!.End();
    }

    [Fact]
    public void The_note_lists_ten_then_how_many_more_and_cuts_a_long_message_short()
    {
        var many = Enumerable.Range(1, 12).Select(i =>
            new DeferredProcedure("P" + i, "Compile error:\n\nSyntax error", new ErrorLocation("M", i))).ToList();

        var note = HexIdeTools.DeferredNote(many);

        note.Should().Contain("12 procedures").And.Contain("M.P10, line 10 (Compile error: Syntax error); and 2 more.").And.NotContain("P11");
        HexIdeTools.DeferredNote([new DeferredProcedure("P", new string('x', 500), new ErrorLocation("M", 1))])
            .Should().Contain("1 procedure doesn't compile").And.Contain(new string('x', 120) + "…").And.NotContain(new string('x', 121));
        HexIdeTools.DeferredNote([]).Should().BeEmpty();
    }
}
