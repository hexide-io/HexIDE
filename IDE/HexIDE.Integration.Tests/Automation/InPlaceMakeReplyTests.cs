using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using HexIDE.Desktop;
using HexIDE.Desktop.Server;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Automation;

public class InPlaceMakeReplyTests
{
    [AvaloniaFact]
    public async Task File_Make_reports_the_program_built_by_the_kept_in_place_toolchain()
    {
        await using var owned = new RealComposition();
        var setup = owned.Composition;
        var root = setup.Root;
        var directory = Directory.CreateTempSubdirectory("hexide-in-place-make-");
        var window = ToolbarAutomationNameTests.ShowMainView();
        var app = Application.Current!;
        var lifetime = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        lifetime.MainWindow.Returns(window);
        lifetime.Windows.Returns(new[] { window });
        var field = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(f => f.FieldType == typeof(IApplicationLifetime));
        var previous = field.GetValue(app);
        field.SetValue(app, lifetime);
        try
        {
            await setup.ProjectService.CreateNewProject(Vb6ProjectType.StandardExe);
            var project = setup.ProjectManager.LoadedProjects.Single();
            await setup.ProjectService.SaveProjectToDirectory(project, directory.FullName);
            var projectFile = project.AbsolutePath!;
            var program = Path.Join(directory.FullName, "Made.exe");
            var maker = Substitute.For<IProjectMaker>();
            maker.ProgramPath(project).Returns(program);
            var origin = BasicProviderComposition.Origin;
            var type = project.ContributedBy!;
            using var making = setup.ContributedProjects.Makers.Register(maker, type, origin);
            var packaged = Toolchain("package", "Str.MakeProject.RunnerToolchainCaption", ToolchainBuildInput.PackagedCopy);
            var inPlace = Toolchain("in-place", "Str.Vb6Toolchain.ToolchainCaption", ToolchainBuildInput.ProjectInPlace);
            MakeOutcomes.Stage? building = null;
            var before = MakeOutcomes.Started;
            inPlace.BuildAsync(Arg.Any<ToolchainBuildRequest>()).Returns(call =>
            {
                var request = call.Arg<ToolchainBuildRequest>();
                building = MakeOutcomes.Latest is { } make && make.Number > before ? make.Current : null;
                File.WriteAllText(request.Program, "made in place");
                return Task.FromResult<ToolchainResult?>(new ToolchainResult(true, "", [], [request.Program]));
            });
            using var first = setup.ContributedProjects.Toolchains.Register(packaged, type, origin, origin.Id);
            using var second = setup.ContributedProjects.Toolchains.Register(inPlace, type, origin, origin.Id);
            var main = (MainView)window.Content!;
            main.DataContext = root;
            main.Focusable = true;
            Dispatcher.UIThread.RunJobs();
            main.Focus().Should().BeTrue();
            Dispatcher.UIThread.RunJobs();

            var tools = new HexIdeTools(null!);
            var ct = TestContext.Current.CancellationToken;
            var choice = setup.LocalizationService.GetString(inPlace.CaptionKey);
            var kept = await tools.InvokeMenuItemAsync("File/Make Uses/" + choice, ct);
            kept.Success.Should().BeTrue(kept.Error);
            var reply = await tools.InvokeMenuItemAsync("File/Make " + project.Name, ct);
            if (root.MakeProjectCommand.ExecutionTask is { } execution)
                await execution.WaitAsync(TimeSpan.FromSeconds(10), ct);

            reply.Success.Should().BeTrue(reply.Error);
            var projectSize = new FileInfo(projectFile).Length.ToString("N0", CultureInfo.InvariantCulture);
            reply.Note.Should().Contain($"Made {program} (13 bytes). The toolchain built in place from {projectFile} ({projectSize} bytes).");
            building.Should().Be(MakeOutcomes.Stage.Writing);
            File.ReadAllText(program).Should().Be("made in place");
            await inPlace.Received(1).BuildAsync(Arg.Is<ToolchainBuildRequest>(request =>
                request.ProjectFile == projectFile && request.Sources == null));
            await packaged.DidNotReceive().BuildAsync(Arg.Any<ToolchainBuildRequest>());
        }
        finally
        {
            setup.ProjectManager.UnloadAllProjects();
            window.Close();
            field.SetValue(app, previous);
            directory.Delete(recursive: true);
        }
    }

    private static IProjectToolchain Toolchain(string id, string caption, ToolchainBuildInput input)
    {
        var toolchain = Substitute.For<IProjectToolchain>();
        toolchain.Id.Returns(id);
        toolchain.CaptionKey.Returns(caption);
        toolchain.Availability.Returns(ToolchainAvailability.Installed);
        toolchain.BuildInput.Returns(input);
        toolchain.RunsProjectCode.Returns(BuildRunsProjectCode.RunsNone);
        toolchain.TargetArchitecture(Arg.Any<ProjectDefinition>()).Returns(Architecture.X64);
        return toolchain;
    }
}
