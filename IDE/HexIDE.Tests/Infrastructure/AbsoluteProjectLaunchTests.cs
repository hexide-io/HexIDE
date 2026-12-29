using Avalonia.Headless.XUnit;
using HexIDE.Desktop;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.Infrastructure;

public class AbsoluteProjectLaunchTests
{
    [Theory]
    [InlineData("Project.vbp")]
    [InlineData("Group.vbg")]
    [InlineData("Project.twinproj")]
    [InlineData("Project.rdproj")]
    [InlineData("Project.unknown")]
    public void AbsoluteUnixProjectPathIsAcceptedAlongsideSlashFlags(string path)
    {
        var directory = Path.Join(Path.GetTempPath(), "hexide-launch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        path = Path.Join(directory, path);
        File.WriteAllText(path, "");
        var previousProject = ServerOptions.ProjectPath;
        var previousCapture = ServerOptions.CaptureLsp;
        try
        {
            typeof(ServerOptions).GetProperty("ProjectPath")!.SetValue(null, null);
            typeof(ServerOptions).GetProperty("CaptureLsp")!.SetValue(null, false);

            ServerOptions.ParseArgs(["/capture-lsp", path], Environment.CurrentDirectory);

            ServerOptions.ProjectPath.Should().Be(Path.GetFullPath(path));
            ServerOptions.CaptureLsp.Should().BeTrue();
        }
        finally
        {
            Directory.Delete(directory, true);
            typeof(ServerOptions).GetProperty("ProjectPath")!.SetValue(null, previousProject);
            typeof(ServerOptions).GetProperty("CaptureLsp")!.SetValue(null, previousCapture);
        }
    }
    [Theory]
    [InlineData("missing")]
    [InlineData("option-value")]
    [InlineData("dash")]
    public void Nonexistent_files_option_values_and_dash_arguments_are_not_projects(string kind)
    {
        var directory = Path.Join(Path.GetTempPath(), "hexide-launch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Join(directory, kind == "dash" ? "-Project.rdproj" : "Project.rdproj");
        var previousProject = ServerOptions.ProjectPath;
        var previousUserData = ServerOptions.UserDataDirectory;
        var previousMissing = ServerOptions.MissingPath;
        try
        {
            if (kind != "missing") File.WriteAllText(path, "");
            typeof(ServerOptions).GetProperty("ProjectPath")!.SetValue(null, null);
            string[] args = kind switch
            {
                "option-value" => ["--user-data-dir", path],
                "dash" => ["-Project.rdproj"],
                _ => [path],
            };
            typeof(ServerOptions).GetProperty("MissingPath")!.SetValue(null, null);
            ServerOptions.ParseArgs(args, directory);
            ServerOptions.ProjectPath.Should().BeNull();
            ServerOptions.MissingPath.Should().Be(kind == "missing" ? path : null);
        }
        finally
        {
            typeof(ServerOptions).GetProperty("ProjectPath")!.SetValue(null, previousProject);
            typeof(ServerOptions).GetProperty("UserDataDirectory")!.SetValue(null, previousUserData);
            typeof(ServerOptions).GetProperty("MissingPath")!.SetValue(null, previousMissing);
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void A_file_that_is_not_there_is_named_in_full_from_where_HexIDE_was_started()
    {
        var directory = Path.Join(Path.GetTempPath(), "hexide-launch-" + Guid.NewGuid().ToString("N"));
        var previous = ServerOptions.MissingPath;
        try
        {
            ServerOptions.ParseArgs([Path.Join("..", "Gone.vbp")], directory);
            ServerOptions.MissingPath.Should().Be(Path.Join(Path.GetDirectoryName(directory), "Gone.vbp"));
        }
        finally { typeof(ServerOptions).GetProperty("MissingPath")!.SetValue(null, previous); }
    }

    // #8545: what Open Project offers is what was meant as a project. Anything else stays without a word.
    [AvaloniaTheory]
    [InlineData("Gone.vbp", true)]
    [InlineData("GONE.VBP", true)]
    [InlineData("Gone.vbg", true)]
    [InlineData("Gone.ledger", true)]
    [InlineData("Gone.txt", false)]
    [InlineData("5123", false)]
    public async Task Only_a_path_named_like_a_project_is_reported_as_not_there(string name, bool reported)
    {
        var types = new ContributedProjects();
        using var vb6 = Vb6Types.Register(types, new Vb6ProjectFileFormat());
        using var ledger = types.Register(new AddinProjectType("Ledger projects") { FileNames = ["*.ledger"], OpenAsync = (_, _, _) => throw new InvalidOperationException() },
            new AddinOrigin("ledger", "Ledger"));
        var startup = new StartupProjectOpen();
        var path = Path.Join(Path.GetTempPath(), name);
        var asked = startup.ProjectNotThere(path);
        asked.IsCompleted.Should().BeFalse("an add-in can bring the project type");
        var window = new Avalonia.Controls.Window();
        try
        {
            startup.Attach(window, types, () => Task.CompletedTask);
            window.Show();
            (await asked).Should().Be(reported ? path : null);
        }
        finally { window.Close(); }
    }

    // A new add-in's project types come with the answer to its question, so a missing project of its own was never named.
    [AvaloniaTheory]
    [InlineData("Gone.ledger", "allowed", true)]
    [InlineData("Gone.ledger", "blocked", false)]
    [InlineData("Gone.ledger", "failed", false)]
    [InlineData("Gone.txt", "allowed", false)]
    [InlineData("Gone.vbp", "not yet", true)]
    public async Task A_missing_project_of_a_new_add_in_is_reported_once_its_question_is_answered(string name, string answer, bool reported)
    {
        var types = new ContributedProjects();
        using var vb6 = Vb6Types.Register(types, new Vb6ProjectFileFormat());
        var question = new TaskCompletionSource();
        var startup = new StartupProjectOpen();
        var path = Path.Join(Path.GetTempPath(), name);
        var window = new Avalonia.Controls.Window();
        try
        {
            startup.Attach(window, types, async () =>
            {
                await question.Task;
                if (answer == "allowed")
                    types.Register(new AddinProjectType("Ledger projects") { FileNames = ["*.ledger"], OpenAsync = (_, _, _) => throw new InvalidOperationException() },
                        new AddinOrigin("ledger", "Ledger"));
                if (answer == "failed")
                    throw new InvalidOperationException("The add-in couldn't start.");
            });
            window.Show();
            var asked = startup.ProjectNotThere(path);
            asked.IsCompleted.Should().Be(answer == "not yet", "only a name that nothing offers yet waits for the answer");
            question.SetResult();
            (await asked).Should().Be(reported ? path : null);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void Startup_path_is_wired_to_discovery_and_window_owned_consent()
    {
        var source = File.ReadAllText(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Desktop", "DesktopStartup.cs"))
            .ReplaceLineEndings("\n");
        ServerOptions.HelpText(new ConsoleTarget(false, 120)).Should().Contain("[<project file>]");
        source.Should().Contain("startupProject.Open(ps, path)");
        source.Should().Contain("startupProject.ProjectNotThere(missing)");
        source.Should().Contain("startupProject.Attach(desktop.MainWindow!, setup.ContributedProjects, loader.PromptPendingConsentAsync,");
        source.Should().Contain("loader.TellWhatWasNotLoadedAsync);");
    }

}
