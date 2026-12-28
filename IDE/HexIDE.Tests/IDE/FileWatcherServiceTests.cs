using HexIDE.Tests.Infrastructure;
using HexIDE.IO;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.IDE;

public class FileWatcherServiceTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "HexIDE-watcher-" + Guid.NewGuid());
    private readonly ProjectManager manager = new(Substitute.For<IEditorService>(), new EventBus());
    private readonly EventBus events = new();
    private readonly ConcurrentDictionary<string, byte> seen = new();
    private readonly FileWatcherService watcher;

    public FileWatcherServiceTests()
    {
        Directory.CreateDirectory(root);
        var settings = Substitute.For<ISettingsService>();
        settings.ReloadFilesChangedOutsideIde.Returns(true);
        // Observe detection before UI dispatch; matching the baseline suppresses reloads entirely.
        var baseline = Substitute.For<IFileBaselineStore>();
        baseline.Matches(Arg.Any<string>(), Arg.Any<byte[]>()).Returns(call =>
        {
            seen.TryAdd(call.ArgAt<string>(0), 0);
            return true;
        });
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(_ => DateTime.UtcNow);
        watcher = new FileWatcherService(manager, Substitute.For<IDocumentDockService>(),
            Substitute.For<IProjectRunnerService>(), settings, baseline, Substitute.For<IProjectService>(),
            events, Substitute.For<IWindowManager>(), Substitute.For<IStatusBarService>(),
            Substitute.For<ILocalizationService>(), clock, Substitute.For<IHeaderRefresher>());
    }

    private string FileAt(string directory, string name = "M.bas")
    {
        var dir = Path.Combine(root, directory);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        File.WriteAllText(path, "initial");
        return path;
    }

    private ProjectDefinition Project(string? path)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { AbsolutePath = path };
        return project;
    }

    private static ModuleDefinition Module(ProjectDefinition project, string? path)
    {
        var module = new ModuleDefinition(project, "M", ModuleKind.StandardModule) { AbsolutePath = path };
        project.AddModule(module);
        return module;
    }

    private void Change(string path, bool expected = true)
    {
        WaitForQuiet();
        seen.TryRemove(path, out _);
        File.AppendAllText(path, "external");
        SpinWait.SpinUntil(() => seen.ContainsKey(path), expected ? 5000 : 1200)
            .Should().Be(expected, path);
    }

    // FileAt writes each file before its project loads. On macOS a write made just before a watch starts can still reach
    // that watch a few milliseconds later (#3650), and under load it lands while the watch is live. The service queues it
    // and processes it once the coalescer's 400 ms quiet period has passed, by which time Change has cleared `seen`. That
    // stale write then reads as the external change: it failed a test expecting none (#4573), and could pass one expecting
    // a change without the change itself being seen. So wait until nothing is pending, and has stayed that way for longer
    // than the delivery delay, before clearing.
    private void WaitForQuiet()
    {
        var quiet = Stopwatch.StartNew();
        SpinWait.SpinUntil(() =>
        {
            if (watcher.HasPendingChanges)
                quiet.Restart();
            return quiet.ElapsedMilliseconds >= 300;
        }, 10_000).Should().BeTrue("the file watcher should settle before the external change");
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    // #8931: the watcher knew VB6's extensions only, so an add-in's form changed outside went unnoticed until the next save.
    [Fact]
    public void An_add_ins_form_and_the_companion_its_format_names_are_watched()
    {
        var (file, design, other) = (FileAt("sample", "Main.sform"), FileAt("sample", "Main.design"), FileAt("sample", "Notes.design"));
        var format = Substitute.For<IFormFileFormat>();
        format.CompanionPath(Arg.Any<string>()).Returns(call => Path.ChangeExtension(call.Arg<string>(), ".design"));
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { AbsolutePath = Path.Combine(root, "sample", "P.sampleproj"), FormFormat = format };
        project.AddForm(new FormDefinition(project, StandInFormClass.Instance, "Main") { AbsolutePath = file });
        manager.AddProject(project);

        Change(file);
        Change(design);
        Change(other, expected: false);

        manager.UnloadProject(project);
        Change(file, expected: false);
    }

    [Fact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public async Task Irregular5974_Changed_fifo_is_skipped()
    {
        var path = Path.Combine(root, "M.bas");
        await using var fifo = await UnixFifo.Create(path);
        await fifo.Run(() =>
        {
            FileWatcherService.TryReadAllBytes(path, out var bytes).Should().BeFalse();
            bytes.Should().BeEmpty();
            return Task.CompletedTask;
        });
    }

    [Fact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public async Task Irregular5974_Default_watcher_read_refuses_a_device()
    {
        const string childFlag = "HEXIDE_5974_DEVICE_CHILD";
        if (Environment.GetEnvironmentVariable(childFlag) == "1")
        {
            Action read = () => FileWatcherService.ReadBytes("/dev/zero");
            read.Should().Throw<NotARegularFileException>().WithMessage("/dev/zero");
            return;
        }

        // A regression reads indefinitely. Cap only the child heap, so proving it cannot exhaust the test host.
        using var child = new Process
        {
            StartInfo = new ProcessStartInfo("dotnet")
            {
                ArgumentList = { typeof(FileWatcherServiceTests).Assembly.Location, "-method",
                    "*." + nameof(Irregular5974_Default_watcher_read_refuses_a_device), "-noLogo", "-noColor" },
                Environment = { [childFlag] = "1", ["DOTNET_GCHeapHardLimit"] = "0x10000000" },
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            },
        };
        child.Start().Should().BeTrue();
        var output = child.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var errors = child.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        try
        {
            await child.WaitForExitAsync(TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            var childOutput = await output;
            child.ExitCode.Should().Be(0, childOutput + await errors);
            childOutput.Should().MatchRegex(@"Total:\s+1\b");
        }
        finally
        {
            if (!child.HasExited) child.Kill(entireProcessTree: true);
        }
    }

    [Theory]
    [InlineData("project/Modules")]
    [InlineData("Shared")]
    public void LoadedDocumentOutsideProjectDirectory_IsWatched(string directory)
    {
        var project = Project(FileAt("project", "P.vbp"));
        // A real filesystem path, so it takes the host's separator; the watcher reports events in that form.
        var path = FileAt(directory.Replace('/', Path.DirectorySeparatorChar));
        Module(project, path);
        manager.AddProject(project);
        Change(path);
    }

    private ProjectService ProjectService() => new(
        () => throw new InvalidOperationException(), Substitute.For<IWindowManager>(), new EventBus(),
        manager, Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
        Substitute.For<IUserSidecarService>(), new FileBaselineStore(),
        Substitute.For<ILocalizationService>(), Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());

    [Vb6Format]
    [Fact]
    public async Task FirstSavePaths_StartWatching()
    {
        var project = Project(null);
        Module(project, null);
        manager.AddProject(project);
        await ProjectService().SaveProjectToDirectory(project, Path.Combine(root, "saved"));
        Change(project.Modules[0].AbsolutePath!);
    }

    [Fact]
    public void SaveWithUnchangedPath_RetriesDirectoryThatDidNotExistAtLoad()
    {
        var project = Project(null);
        var path = Path.Combine(root, "saved", "M.bas");
        var module = Module(project, path);
        manager.AddProject(project);
        FileAt("saved");
        events.Publish(new DocumentSavedEvent(null, module));
        Change(path);
    }

    [Vb6Format]
    [Fact]
    public async Task SaveProjectToAnotherDirectory_MovesWatchers()
    {
        var project = Project(FileAt("old", "P.vbp"));
        var oldPath = FileAt("old");
        Module(project, oldPath);
        manager.AddProject(project);
        await ProjectService().SaveProjectToDirectory(project, Path.Combine(root, "new"));
        Change(project.Modules[0].AbsolutePath!);
        Change(oldPath, false);
        manager.UnloadProject(project);
        Change(project.Modules[0].AbsolutePath!, false);
    }

    [Fact]
    public void FormAddedRepointedAndRemoved_UpdatesDirectories()
    {
        var project = Project(FileAt("project", "P.vbp"));
        manager.AddProject(project);
        var path = FileAt("forms", "F.frm");
        var form = new FormDefinition(project, FormComponentClass.Instance, "F") { AbsolutePath = path };
        project.AddForm(form);
        Change(path);
        form.AbsolutePath = FileAt("moved", "F.frm");
        Change(form.AbsolutePath);
        Change(path, false);
        project.DeleteForm(form);
        Change(form.AbsolutePath, false);
    }

    [Fact]
    public void RepointedDocument_WatchesNewDirectoryAndReleasesOld()
    {
        var project = Project(FileAt("project", "P.vbp"));
        var oldPath = FileAt("old");
        var module = Module(project, oldPath);
        manager.AddProject(project);
        var newPath = FileAt("new");
        module.AbsolutePath = newPath;
        Change(newPath);
        Change(oldPath, false);
    }

    [Fact]
    public void AddedAndRemovedDocument_UpdatesDirectories()
    {
        var project = Project(FileAt("project", "P.vbp"));
        manager.AddProject(project);
        var path = FileAt("added");
        var module = Module(project, path);
        Change(path);
        project.DeleteModule(module);
        Change(path, false);
        module.AbsolutePath = FileAt("removed");
        Change(module.AbsolutePath, false);
    }

    [Fact]
    public void UnloadAfterProjectMove_ReleasesOriginalDirectory()
    {
        var oldPath = FileAt("old");
        var project = Project(FileAt("old", "P.vbp"));
        manager.AddProject(project);
        project.AbsolutePath = FileAt("new", "P.vbp");
        manager.UnloadProject(project);
        Change(oldPath, false);
    }

    [Fact]
    public void SharedDocumentDirectory_RemainsUntilLastProjectUnloads()
    {
        var path = FileAt("shared");
        var first = Project(FileAt("one", "P.vbp"));
        var second = Project(FileAt("two", "P.vbp"));
        Module(first, path);
        Module(second, path);
        manager.AddProject(first);
        manager.AddProject(second);
        manager.UnloadProject(first);
        Change(path);
        manager.UnloadProject(second);
        Change(path, false);
    }

    public void Dispose()
    {
        watcher.Dispose();
        Directory.Delete(root, true);
    }
}
