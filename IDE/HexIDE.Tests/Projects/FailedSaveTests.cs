using Avalonia.Platform.Storage;
using HexIDE.Forms.ViewModels;
using HexIDE.Infrastructure;
using HexIDE.Localization;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.Serialization;
using static HexIDE.Tests.Projects.HeldOuterLineFormSaveTests;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A save the system refuses says so, once, whichever way it was asked for, and leaves the edit open and the file as it was.
/// It used to reach only the log, so Ctrl+S on a read-only file did nothing a person could see, and neither did Exit and Yes (#8465).
/// </summary>
public sealed class FailedSaveTests : IDisposable
{
    private const string Key = "Str.Dialog.Save.WriteFailed";
    private const string RealRefusal = "The refusals Windows makes: elsewhere, a rename replaces a read-only or an open file";
    private const string Source = "Option Explicit\r\nSub Work()\r\nEnd Sub\r\n";

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-failed-save-").FullName;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly Action closeWindow = Substitute.For<Action>();
    private FileStream? heldOpen;

    public static bool OnWindows => OperatingSystem.IsWindows();

    public FailedSaveTests()
    {
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        localization.GetString(Key).Returns("Not saved: {0}");
        localization.GetString("Str.MakeProject.Failed").Returns("Not made: {0}");
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            call.Arg<SaveChangesViewModel>().Yes();
            return true;
        });
    }

    public void Dispose()
    {
        AtomicFileWriter.OpenStream.Value = null;
        heldOpen?.Dispose();
        foreach (var file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(directory, recursive: true);
    }

    private string FileOf(string name) => Path.Join(directory, name);

    private async Task<(ProjectService Service, ProjectDefinition Project)> Open()
    {
        File.WriteAllText(FileOf("Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n" + Source);
        File.WriteAllText(FileOf("Module2.bas"), "Attribute VB_Name = \"Module2\"\r\n" + Source);
        File.WriteAllText(FileOf("P.vbp"),
            "Type=Exe\r\nModule=Module1; Module1.bas\r\nModule=Module2; Module2.bas\r\nStartup=\"Sub Main\"\r\nName=\"P\"\r\n");
        var (service, manager, _) = CreateService(windows, localization, new EventBus());
        await service.OpenProject(FileOf("P.vbp"));
        return (service, manager.LoadedProjects.Single());
    }

    private static ModuleDefinition Edit(ProjectDefinition project, string name)
    {
        var module = project.Modules.Single(m => m.Name == name);
        module.UpdateCode(module.Code.Replace("End Sub", "    Debug.Print 1\r\nEnd Sub"));
        return module;
    }

    /// <summary>What a folder without write rights does, on every platform: the temporary file can't be made.</summary>
    private static void RefuseWritesTo(string path) =>
        AtomicFileWriter.OpenStream.Value = temporary => temporary.StartsWith(path + ".", StringComparison.Ordinal)
            ? throw new UnauthorizedAccessException($"Access to the path '{temporary}' is denied.")
            : new FileStream(temporary, FileMode.CreateNew, FileAccess.Write);

    private async Task Save(string route, ProjectService service, ModuleDefinition module)
    {
        if (route == "exit")
        {
            // It doesn't throw: the window stays open instead.
            await MainWindowClose.ConfirmThenCloseAsync(Substitute.For<IProjectRunnerService>(), service, () => false,
                () => Task.CompletedTask, forceCloseWithoutPrompt: false, closeWindow);
            closeWindow.DidNotReceive().Invoke();
            return;
        }
        Func<Task> save = route switch
        {
            "document" => () => service.SaveModule(module, saveAs: false),
            "project" => () => service.SaveAllProjects(saveAs: false),
            "close" => service.UnloadAllProjects,
            _ => throw new ArgumentOutOfRangeException(nameof(route)),
        };
        (await save.Should().ThrowAsync<Exception>()).Which
            .Should().Match(e => e is IOException || e is UnauthorizedAccessException, "whoever asked still learns of it");
    }

    private string[] Boxes() => windows.ReceivedCalls()
        .Where(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox))
        .Select(call => (string)call.GetArguments()[0]!).ToArray();

    private async Task CheckKept(ProjectService service, ModuleDefinition module, byte[] before)
    {
        var path = FileOf(module.Name + ".bas");
        File.ReadAllBytes(path).Should().Equal(before);
        Directory.GetFiles(directory, "*.tmp").Should().BeEmpty();
        module.Code.Should().Contain("Debug.Print 1");

        // Still counted as unsaved: with the cause gone, the project's own save writes it.
        AtomicFileWriter.OpenStream.Value = null;
        heldOpen?.Dispose();
        File.SetAttributes(path, FileAttributes.Normal);
        await service.SaveAllProjects(saveAs: false);
        File.ReadAllText(path).Should().Contain("Debug.Print 1");
        Boxes().Should().ContainSingle("the save that worked says nothing");
    }

    [AvaloniaTheory(Skip = RealRefusal, SkipUnless = nameof(OnWindows))]
    [InlineData("read-only", "document")]
    [InlineData("read-only", "project")]
    [InlineData("read-only", "close")]
    [InlineData("read-only", "exit")]
    [InlineData("held open", "document")]
    [InlineData("held open", "project")]
    [InlineData("held open", "close")]
    [InlineData("held open", "exit")]
    public async Task A_file_windows_wont_replace_is_named_once_and_the_edit_stays(string why, string route)
    {
        var (service, project) = await Open();
        var module = Edit(project, "Module1");
        var path = FileOf("Module1.bas");
        var before = File.ReadAllBytes(path);
        if (why == "read-only")
            File.SetAttributes(path, FileAttributes.ReadOnly);
        else
            heldOpen = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        await Save(route, service, module);

        // The system's own words don't name the file, so the path goes above them.
        Boxes().Should().ContainSingle().Which.Should().StartWith("Not saved: " + path + "\n");
        await CheckKept(service, module, before);
    }

    [AvaloniaTheory]
    [InlineData("document")]
    [InlineData("project")]
    [InlineData("close")]
    [InlineData("exit")]
    public async Task A_folder_that_cant_be_written_in_is_said_once_without_the_temporary_name(string route)
    {
        var (service, project) = await Open();
        var module = Edit(project, "Module1");
        var path = FileOf("Module1.bas");
        var before = File.ReadAllBytes(path);
        RefuseWritesTo(path);

        await Save(route, service, module);

        Boxes().Should().ContainSingle().Which.Should().Be($"Not saved: Access to the path '{path}' is denied.");
        await CheckKept(service, module, before);
    }

    [AvaloniaFact]
    public async Task A_file_written_before_the_failure_stays_written_and_only_the_other_is_named()
    {
        var (service, project) = await Open();
        Edit(project, "Module1");
        var second = Edit(project, "Module2");
        var before = File.ReadAllBytes(FileOf("Module2.bas"));
        RefuseWritesTo(FileOf("Module2.bas"));

        await Save("project", service, second);

        File.ReadAllText(FileOf("Module1.bas")).Should().Contain("Debug.Print 1");
        Boxes().Should().ContainSingle().Which.Should().Contain("Module2.bas").And.NotContain("Module1.bas");
        await CheckKept(service, second, before);
    }

    [AvaloniaFact]
    public async Task A_full_disk_is_said_with_the_files_name()
    {
        var (service, project) = await Open();
        var module = Edit(project, "Module1");
        AtomicFileWriter.OpenStream.Value = _ => throw new IOException("There is not enough space on the disk.");

        await Save("document", service, module);

        Boxes().Should().Equal($"Not saved: {FileOf("Module1.bas")}\nThere is not enough space on the disk.");
    }

    [AvaloniaFact]
    public async Task Automation_gets_the_failure_and_no_box()
    {
        var (service, project) = await Open();
        var module = Edit(project, "Module1");
        RefuseWritesTo(FileOf("Module1.bas"));

        var save = () => service.SaveModule(module, saveAs: false, interactive: false);

        await save.Should().ThrowAsync<UnauthorizedAccessException>();
        Boxes().Should().BeEmpty();
    }

    // Saving a project file's own text reloads the project, which first offers to save the members it would lose. That save
    // runs inside the other.
    [AvaloniaFact]
    public async Task A_save_inside_another_is_said_once()
    {
        var (service, project) = await Open();
        var before = File.ReadAllBytes(FileOf("P.vbp"));
        Edit(project, "Module1");
        RefuseWritesTo(FileOf("Module1.bas"));

        var save = () => service.ApplyProjectFileText(project, File.ReadAllText(FileOf("P.vbp")) + "Title=\"Typed\"\r\n", before,
            () => Task.FromResult(true));

        await save.Should().ThrowAsync<UnauthorizedAccessException>();
        Boxes().Should().ContainSingle().Which.Should().StartWith("Not saved: ");
        File.ReadAllBytes(FileOf("P.vbp")).Should().Equal(before);
    }

    [AvaloniaFact]
    public async Task A_make_that_cant_write_says_it_in_its_own_words_only()
    {
        var (service, project) = await Open();
        service.WithMaker(directory);
        var standalone = Path.Join(directory, "standalone");
        Directory.CreateDirectory(standalone);
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "runner");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(FileOf("Made.exe"));
        AtomicFileWriter.OpenStream.Value = _ => throw new IOException("There is not enough space on the disk.");

        var make = () => service.MakeProject(project);

        await make.Should().ThrowAsync<IOException>();
        Boxes().Should().Equal("Not made: There is not enough space on the disk.");
    }
}
